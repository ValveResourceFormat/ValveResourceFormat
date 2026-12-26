#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Threading;

namespace ValveResourceFormat.App.Mcp;

/// <summary>MCP tool that wraps a method with a <see cref="ToolAttribute"/>.</summary>
internal sealed class Tool
{
    private static readonly JsonSchemaExporterOptions SchemaOptions = new()
    {
        TreatNullObliviousAsNonNullable = true,
        TransformSchemaNode = static (context, schema) =>
        {
            // The custom converter leaves a float unconstrained
            if (context.TypeInfo.Type == typeof(float))
            {
                return new JsonObject { ["type"] = "number" };
            }

            // Optional arguments are left out rather than passed as null
            if (schema is JsonObject)
            {
                if (schema["type"] is JsonArray types)
                {
                    schema["type"] = types.First(static type => (string?)type != "null")!.DeepClone();
                }

                if (schema["enum"] is JsonArray names)
                {
                    names.RemoveAll(static name => name == null);
                }
            }

            return schema;
        },
    };

    private readonly object Owner;
    private readonly MethodInfo Method;
    private readonly ParameterInfo[] Parameters;

    public string Name { get; }

    public ToolAttribute Info { get; }

    /// <summary>JSON schema of the arguments.</summary>
    public JsonObject Schema { get; }

    /// <param name="owner">Object to call the method on.</param>
    /// <param name="method">Method that does the work of the tool.</param>
    /// <param name="info">Attribute of the method.</param>
    public Tool(object owner, MethodInfo method, ToolAttribute info)
    {
        Owner = owner;
        Method = method;
        Parameters = method.GetParameters();
        Name = JsonNamingPolicy.SnakeCaseLower.ConvertName(method.Name);
        Info = info;
        Schema = CreateSchema();
    }

    /// <summary>Whether the method runs on the thread pool. A concurrent tool must answer while another call holds the UI thread.</summary>
    public bool RunsOnThreadPool => Info.Concurrent || Method.ReturnType.IsAssignableTo(typeof(System.Threading.Tasks.Task));

    /// <summary>Runs the method on the calling thread.</summary>
    /// <param name="values">A value for each parameter of the method, from <see cref="ReadArguments"/>.</param>
    public object? Run(object?[] values) => Method.Invoke(Owner, BindingFlags.DoNotWrapExceptions, null, values, null);

    private JsonObject CreateSchema()
    {
        var properties = new JsonObject();
        var required = new JsonArray();

        foreach (var parameter in Parameters)
        {
            if (parameter.ParameterType == typeof(CancellationToken))
            {
                continue;
            }

            var name = NameOf(parameter);
            var schema = (JsonObject)McpJson.Options.GetJsonSchemaAsNode(parameter.ParameterType, SchemaOptions);

            schema["description"] = parameter.GetCustomAttribute<DescriptionAttribute>()?.Description
                ?? throw new InvalidOperationException($"{Method.Name}({parameter.Name}) has no description.");

            if (parameter.GetCustomAttribute<RangeAttribute>() is { } range)
            {
                // Integer bounds would truncate the value before comparing it
                if (range.OperandType == typeof(int) && parameter.ParameterType == typeof(float))
                {
                    throw new InvalidOperationException($"{Method.Name}({parameter.Name}) needs double bounds.");
                }

                schema["minimum"] = JsonValue.Create(Convert.ToDouble(range.Minimum, CultureInfo.InvariantCulture));

                if (HasMaximum(range))
                {
                    schema["maximum"] = JsonValue.Create(Convert.ToDouble(range.Maximum, CultureInfo.InvariantCulture));
                }
            }

            properties[name] = schema;

            if (!parameter.HasDefaultValue)
            {
                required.Add(name);
                continue;
            }

            var defaultValue = parameter.DefaultValue;

            if (IsTrivialDefault(defaultValue))
            {
                continue;
            }

            if (defaultValue is float number)
            {
                // Write the default without the reply converter, which rounds floats
                schema["default"] = JsonValue.Create((decimal)number);
            }
            else
            {
                schema["default"] = JsonSerializer.SerializeToNode(defaultValue, parameter.ParameterType, McpJson.Options);
            }
        }

        var result = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
        };

        if (required.Count > 0)
        {
            result["required"] = required;
        }

        return result;
    }

    private static string NameOf(ParameterInfo parameter) => JsonNamingPolicy.SnakeCaseLower.ConvertName(parameter.Name!);

    /// <summary>Whether a default tells a caller nothing: no value, false, zero or blank text.</summary>
    private static bool IsTrivialDefault(object? value) => value is null or false or 0 or 0L or 0f or "";

    private static bool HasMaximum(RangeAttribute range) => range.Maximum is not int.MaxValue;

    /// <summary>Checks the arguments of a call and returns a value for each parameter of the method.</summary>
    public object?[] ReadArguments(JsonObject givenArguments, CancellationToken cancellationToken)
    {
        var properties = (JsonObject)Schema["properties"]!;
        var arguments = new JsonObject();

        foreach (var (key, value) in givenArguments)
        {
            // Callers often guess the camelCase spelling of an argument
            var name = JsonNamingPolicy.SnakeCaseLower.ConvertName(key);

            if (!properties.ContainsKey(name))
            {
                var takes = properties.Count == 0 ? "none" : string.Join(", ", properties.Select(static p => p.Key));
                throw new ArgumentException($"Unknown argument '{key}'. {Name} takes {takes}.");
            }

            if (arguments.ContainsKey(name))
            {
                throw new ArgumentException($"'{key}' and '{name}' are the same argument. Pass only one.");
            }

            arguments[name] = value?.DeepClone();
        }

        var values = new object?[Parameters.Length];

        for (var i = 0; i < Parameters.Length; i++)
        {
            var parameter = Parameters[i];

            if (parameter.ParameterType == typeof(CancellationToken))
            {
                values[i] = cancellationToken;
                continue;
            }

            var name = NameOf(parameter);
            var node = arguments[name];

            if (node != null)
            {
                values[i] = Deserialize(name, node, parameter.ParameterType, (JsonObject)properties[name]!);
            }
            else if (parameter.HasDefaultValue)
            {
                values[i] = parameter.DefaultValue;
            }
            else
            {
                throw new ArgumentException($"Missing '{name}'.");
            }

            var range = parameter.GetCustomAttribute<RangeAttribute>();

            if (range != null && !range.IsValid(values[i]))
            {
                var upper = HasMaximum(range) ? string.Create(CultureInfo.InvariantCulture, $" and at most {range.Maximum}") : string.Empty;
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"'{name}' must be at least {range.Minimum}{upper}, got {node?.ToJsonString()}."));
            }
        }

        return values;
    }

    private static object? Deserialize(string name, JsonNode node, Type type, JsonObject schema)
    {
        try
        {
            // The enum converter also takes numbers and comma separated lists, which the schema does not offer
            if (schema["enum"] is JsonArray names)
            {
                var isName = node.GetValueKind() == JsonValueKind.String
                    && names.Any(value => string.Equals((string?)value, (string?)node, StringComparison.OrdinalIgnoreCase));

                if (!isName)
                {
                    throw new JsonException();
                }
            }

            return node.Deserialize(type, McpJson.Options);
        }
        catch (JsonException)
        {
            throw new ArgumentException($"'{name}' must be {Expected(schema)}, got {node.ToJsonString()}.");
        }
    }

    /// <summary>Describes the values that a schema allows, for an error message.</summary>
    private static string Expected(JsonObject schema)
    {
        if (schema["enum"] is JsonArray values)
        {
            return $"one of {string.Join(", ", values)}";
        }

        return (string?)schema["type"] switch
        {
            "integer" => "an integer",
            var other => $"a {other}",
        };
    }
}
#endif

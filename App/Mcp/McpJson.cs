#if DEBUG
using System.Collections;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ValveResourceFormat.App.Mcp;

/// <summary>JSON format for the arguments and replies of the tools.</summary>
internal static class McpJson
{
    /// <summary>
    /// Snake case names, without nulls and empty collections. Positions are rounded to two decimals, and other floats to three.
    /// Text is not escaped, because only a model reads the JSON.
    /// </summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower), new Vector3Converter(), new FloatConverter() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { SkipEmpty } },
    };

    /// <summary>Converts false to null, which replies leave out.</summary>
    public static bool? Flag(bool value) => value ? true : null;

    /// <summary>Converts a number that is not positive to null, which replies leave out.</summary>
    public static int? Positive(int value) => value > 0 ? value : null;

    /// <summary>Joins two replies into one object, with the properties of the first before those of the second.</summary>
    public static JsonObject Merge(object first, object second)
    {
        var merged = (JsonObject)JsonSerializer.SerializeToNode(first, Options)!;

        foreach (var (name, value) in (JsonObject)JsonSerializer.SerializeToNode(second, Options)!)
        {
            merged[name] = value?.DeepClone();
        }

        return merged;
    }

    private static void SkipEmpty(JsonTypeInfo info)
    {
        foreach (var property in info.Properties)
        {
            if (property.PropertyType.IsAssignableTo(typeof(IEnumerable)))
            {
                property.ShouldSerialize = static (_, value) => !IsEmpty(value);
            }
        }
    }

    /// <summary>Whether a text or collection property has nothing in it.</summary>
    private static bool IsEmpty(object? value)
    {
        if (value is null or "")
        {
            return true;
        }

        if (value is string)
        {
            return false;
        }

        if (value is ICollection collection)
        {
            return collection.Count == 0;
        }

        // A set or a JSON node has no count without its item type
        foreach (var _ in (IEnumerable)value)
        {
            return false;
        }

        return true;
    }

    /// <summary>Writes a rounded float, or null for NaN and infinity.</summary>
    private static void WriteRounded(Utf8JsonWriter writer, float value, int digits)
    {
        if (float.IsFinite(value))
        {
            // Adding zero turns a rounded -0 into 0
            writer.WriteNumberValue(Math.Round(value, digits) + 0d);
        }
        else
        {
            writer.WriteNullValue();
        }
    }

    private sealed class Vector3Converter : JsonConverter<Vector3>
    {
        public override Vector3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => JsonSerializer.Deserialize<float[]>(ref reader, options) is [var x, var y, var z] ? new Vector3(x, y, z) : throw new JsonException();

        public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            WriteRounded(writer, value.X, 2);
            WriteRounded(writer, value.Y, 2);
            WriteRounded(writer, value.Z, 2);
            writer.WriteEndArray();
        }
    }

    private sealed class FloatConverter : JsonConverter<float>
    {
        public override float Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var value = reader.GetSingle();

            if (!float.IsFinite(value))
            {
                throw new JsonException();
            }

            return value;
        }

        public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options) => WriteRounded(writer, value, 3);
    }
}
#endif

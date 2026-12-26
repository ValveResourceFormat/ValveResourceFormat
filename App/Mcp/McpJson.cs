#if DEBUG
using System.Collections;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace ValveResourceFormat.App.Mcp;

/// <summary>JSON format for the arguments and replies of the tools.</summary>
internal static class McpJson
{
    /// <summary>
    /// Snake case names, without nulls and empty collections, and with floats rounded to three decimals.
    /// Text is not escaped, because only a model reads the JSON.
    /// </summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower), new FloatConverter() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { SkipEmpty } },
    };

    /// <summary>Gets an optional flag, which a reply leaves out instead of false.</summary>
    public static bool? Flag(bool value) => value ? true : null;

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

        /// <summary>Writes a float rounded, or null when it is not finite, since JSON has no number for that.</summary>
        public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options)
        {
            if (float.IsFinite(value))
            {
                // Adding zero turns a rounded -0 into 0
                writer.WriteNumberValue(Math.Round(value, 3) + 0d);
            }
            else
            {
                writer.WriteNullValue();
            }
        }
    }
}
#endif

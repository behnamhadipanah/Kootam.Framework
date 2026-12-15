using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kootam.Payments.Flonixo;

/// <summary>Amounts travel as decimal strings ("12.50"), never as JSON numbers.</summary>
internal sealed class DecimalStringConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String
            && decimal.TryParse(reader.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        throw new JsonException("Expected an amount as a decimal string.");
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
}

internal static class FlonixoJson
{
    /// <summary>API responses: camelCase.</summary>
    public static readonly JsonSerializerOptions Api = Create(JsonNamingPolicy.CamelCase);

    /// <summary>Webhook payloads: snake_case.</summary>
    public static readonly JsonSerializerOptions Webhooks = Create(JsonNamingPolicy.SnakeCaseLower);

    private static JsonSerializerOptions Create(JsonNamingPolicy naming)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = naming,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        options.Converters.Add(new DecimalStringConverter());
        return options;
    }
}

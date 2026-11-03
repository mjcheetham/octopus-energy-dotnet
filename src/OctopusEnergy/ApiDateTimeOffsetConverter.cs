using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mjcheetham.OctopusEnergy;

internal sealed class ApiDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("The API timestamp must be a string.");
        }

        if (reader.TryGetDateTimeOffset(out var value))
        {
            return value;
        }

        var text = reader.GetString();

        // Older consumption examples use compact UTC offsets such as +0100.
        if (text is { Length: >= 5 } && text[^5] is '+' or '-'
            && DateTimeOffset.TryParse(text.Insert(text.Length - 2, ":"),
                CultureInfo.InvariantCulture, DateTimeStyles.None, out value))
        {
            return value;
        }

        throw new JsonException("The API timestamp is not a valid ISO 8601 datetime.");
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}

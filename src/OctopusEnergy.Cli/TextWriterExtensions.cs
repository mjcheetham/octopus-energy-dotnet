using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Mjcheetham.OctopusEnergy.Cli;

internal static class TextWriterExtensions
{
    extension(TextWriter writer)
    {
        public Task WriteJsonAsync<T>(T obj, JsonTypeInfo<T> typeInfo)
        {
            string json = JsonSerializer.Serialize(obj, typeInfo);
            return writer.WriteLineAsync(json);
        }

        public Task WriteTsvAsync(params IEnumerable<string?> values)
        {
            IEnumerable<string> escaped = values
                .Select(x => (x ?? string.Empty).Replace("\r\n", " ")
                    .Replace('\r', ' ')
                    .Replace('\n', ' ')
                    .Replace('\t', ' ')
                );

            return writer.WriteLineAsync(string.Join('\t', escaped));
        }
    }
}

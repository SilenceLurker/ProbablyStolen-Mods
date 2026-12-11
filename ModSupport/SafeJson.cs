using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ProbablyModSupport
{
    // Linked into each mod, not shipped as another assembly. Create (not CreateDefault)
    // avoids importing another mod's JsonConvert.DefaultSettings or converters.
    internal static class SafeJson
    {
        private static JsonSerializer Create(bool strict = false) => JsonSerializer.Create(new JsonSerializerSettings
        {
            TypeNameHandling = TypeNameHandling.None,
            MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
            MissingMemberHandling = strict ? MissingMemberHandling.Error : MissingMemberHandling.Ignore,
            MaxDepth = 24,
            CheckAdditionalContent = true,
            Culture = CultureInfo.InvariantCulture
        });

        internal static T Read<T>(string text, bool strict = false)
        {
            using (var input = new StringReader(text))
            using (var reader = new JsonTextReader(input))
                return Create(strict).Deserialize<T>(reader);
        }

        internal static string Write(object value)
        {
            using (var output = new StringWriter(CultureInfo.InvariantCulture))
            using (var writer = new JsonTextWriter(output))
            {
                Create().Serialize(writer, value);
                writer.Flush();
                return output.ToString();
            }
        }

        internal static JToken Token(object value) => JToken.FromObject(value, Create());
    }
}

using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace NomaiVRLyingDown
{
    internal static class TouchBindings
    {
        internal const string LeftAction = "/actions/default/in/lyingdown_left_thumbrest";
        internal const string RightAction = "/actions/default/in/lyingdown_right_thumbrest";
        private const string LeftRest = "/user/hand/left/input/thumbrest";
        private const string RightRest = "/user/hand/right/input/thumbrest";

        internal static string CreateManifest(string original, string outputDirectory)
        {
            var manifest = ReadJson(original);
            var originalDirectory = Path.GetDirectoryName(original);
            var hasTouchBinding = false;
            Directory.CreateDirectory(outputDirectory);

            foreach (var entry in (JArray)manifest["default_bindings"])
            {
                var bindingUrl = (string)entry["binding_url"];
                var input = Path.Combine(originalDirectory, bindingUrl);
                var filename = Path.GetFileName(bindingUrl);
                var output = Path.Combine(outputDirectory, filename);
                if ((string)entry["controller_type"] == "oculus_touch")
                {
                    var binding = ReadJson(input);
                    var sets = (JObject)binding["bindings"];
                    foreach (var path in sets.Descendants().OfType<JProperty>())
                    {
                        var value = path.Value.Type == JTokenType.String ? (string)path.Value : null;
                        if (string.Equals(value, LeftRest, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(value, RightRest, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(value, LeftRest + "/touch", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(value, RightRest + "/touch", StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidDataException("NomaiVR's Oculus Touch binding already uses a thumb rest.");
                        }
                    }

                    var sources = (JArray)sets["/actions/default"]["sources"];
                    sources.Add(TouchSource(LeftRest, LeftAction));
                    sources.Add(TouchSource(RightRest, RightAction));
                    File.WriteAllText(output, binding.ToString());
                    hasTouchBinding = true;
                }
                else
                {
                    File.Copy(input, output, overwrite: true);
                }

                entry["binding_url"] = filename;
            }

            if (!hasTouchBinding)
                throw new InvalidDataException("NomaiVR's Oculus Touch binding was not found.");

            var actions = (JArray)manifest["actions"];
            actions.Add(new JObject { ["name"] = LeftAction, ["type"] = "boolean", ["requirement"] = "optional" });
            actions.Add(new JObject { ["name"] = RightAction, ["type"] = "boolean", ["requirement"] = "optional" });
            foreach (var locale in (JArray)manifest["localization"])
            {
                locale[LeftAction] = "Lying Down: Left Thumb Rest";
                locale[RightAction] = "Lying Down: Right Thumb Rest";
            }

            var manifestPath = Path.Combine(outputDirectory, "actions.json");
            File.WriteAllText(manifestPath, manifest.ToString());
            return manifestPath;
        }

        private static JObject ReadJson(string path) => JObject.Parse(File.ReadAllText(path));

        private static JObject TouchSource(string path, string action) => new JObject
        {
            ["path"] = path,
            ["mode"] = "button",
            ["inputs"] = new JObject { ["touch"] = new JObject { ["output"] = action } }
        };
    }
}

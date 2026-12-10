using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace TimingPlanet.ProjectBridge
{
    // Stable v1 extension contract. Reference TimingPlanet.ProjectBridge.Editor from an editor-only assembly.
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class BridgeToolAttribute : Attribute
    {
        public string Name { get; }
        public string Description { get; }
        public string InputSchema { get; }
        public BridgeToolAttribute(string name, string description, string inputSchema)
        { Name = name; Description = description; InputSchema = inputSchema; }
    }

    internal static class BridgeExtensions
    {
        internal sealed class Entry { internal MethodInfo Method; internal JObject Definition; }
        private const int MaxProblems = 50;
        private static readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private static readonly List<string> Problems = new List<string>();
        private static string AccessKey=>"TimingPlanet.ProjectBridge."+UnityEngine.Application.dataPath+".trusted_extensions";
        private static bool discovered;
        internal static int Generation {get;private set;}
        private static void EnsureDiscovered()
        {
            if(!discovered && EditorPrefs.GetBool(AccessKey,false) && BridgeServer.AllowWrites && BridgeServer.AllowSourceWrites){discovered=true;Discover();}
        }
        internal static bool Enabled
        {
            get => EditorPrefs.GetBool(AccessKey,false);
            set { Generation++; EditorPrefs.SetBool(AccessKey,value); Entries.Clear(); Problems.Clear(); discovered=false; if(value)EnsureDiscovered(); }
        }
        internal static bool Available { get { bool allowed=Enabled&&BridgeServer.AllowWrites&&BridgeServer.AllowSourceWrites;if(allowed)EnsureDiscovered();return allowed; } }
        internal static int Count => Available ? Entries.Count : 0;
        internal static string[] Issues => Problems.ToArray();
        internal static string[] Names => Available ? Entries.Keys.OrderBy(x => x, StringComparer.Ordinal).ToArray() : Array.Empty<string>();
        private static void Discover()
        {
            var candidates = new List<KeyValuePair<MethodInfo, BridgeToolAttribute>>();
            foreach (var method in TypeCache.GetMethodsWithAttribute<BridgeToolAttribute>())
            {
                BridgeToolAttribute attr = null;
                try { attr = method.GetCustomAttribute<BridgeToolAttribute>(); }
                catch (Exception e) { if (Problems.Count < MaxProblems) Problems.Add(Label(method, null) + ": " + e.GetBaseException().Message); continue; }
                candidates.Add(new KeyValuePair<MethodInfo, BridgeToolAttribute>(method, attr));
            }
            Register(candidates, Entries, Problems);
        }
        // Diagnostic identity: declaring type, method and requested tool name. Never includes arguments.
        internal static string Label(MethodInfo method, BridgeToolAttribute attr)
        {
            string type = method?.DeclaringType?.FullName ?? "<unknown type>";
            string name = attr?.Name;
            return type + "." + (method?.Name ?? "<unknown method>") + (string.IsNullOrEmpty(name) ? "" : " [" + (name.Length > 80 ? name.Substring(0, 80) + "..." : name) + "]");
        }
        // Pure registration policy. Every definition sharing a name is excluded and all declarations are reported.
        internal static void Register(IEnumerable<KeyValuePair<MethodInfo, BridgeToolAttribute>> candidates, Dictionary<string, Entry> entries, List<string> problems)
        {
            var valid = new List<KeyValuePair<string, Entry>>();
            foreach (var candidate in candidates)
            {
                try { var definition = Definition(candidate.Key, candidate.Value); valid.Add(new KeyValuePair<string, Entry>(candidate.Value.Name, new Entry { Method = candidate.Key, Definition = definition })); }
                catch (Exception e) { if (problems.Count < MaxProblems) problems.Add(Label(candidate.Key, candidate.Value) + ": " + e.GetBaseException().Message); }
            }
            foreach (var group in valid.GroupBy(x => x.Key, StringComparer.Ordinal))
            {
                var items = group.ToArray();
                if (items.Length == 1 && !entries.ContainsKey(group.Key)) { entries.Add(group.Key, items[0].Value); continue; }
                // Duplicate tool name: excluded entirely so no declaration wins by load order.
                entries.Remove(group.Key);
                if (problems.Count < MaxProblems) problems.Add("Duplicate tool name " + group.Key + " excluded; declared by " + string.Join(", ", items.Select(x => Label(x.Value.Method, null)).OrderBy(x => x, StringComparer.Ordinal)));
            }
        }
        // Validates one declaration and returns its MCP tool definition, or throws with the reason.
        internal static JObject Definition(MethodInfo method, BridgeToolAttribute attr)
        {
            if (method == null) throw new ArgumentException("Missing method.");
            if (attr == null || !Regex.IsMatch(attr.Name ?? "", @"^ext_[a-z0-9_]{1,60}$")) throw new ArgumentException("Name must start with ext_ and use lowercase letters, digits or underscores.");
            if (!method.IsPublic || !method.IsStatic || method.ContainsGenericParameters || method.DeclaringType == null || method.DeclaringType.ContainsGenericParameters || method.ReturnType != typeof(string) || method.GetParameters().Length != 1 || method.GetParameters()[0].ParameterType != typeof(string)) throw new ArgumentException("Expected public static string Method(string jsonArguments).");
            if (string.IsNullOrWhiteSpace(attr.Description) || attr.Description.Length > 2048 || string.IsNullOrWhiteSpace(attr.InputSchema) || attr.InputSchema.Length > 16384) throw new ArgumentException("Missing or oversized description/schema.");
            JObject schema;
            try { schema = JObject.Parse(attr.InputSchema, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error }); }
            catch (JsonException e) { throw new ArgumentException("Input schema is not a valid JSON object: " + e.Message); }
            if (schema.Value<string>("type") != "object" || !(schema["properties"] is JObject props) || schema["additionalProperties"]?.Type != JTokenType.Boolean || schema.Value<bool>("additionalProperties")) throw new ArgumentException("Schema needs object type, properties and additionalProperties=false.");
            if (schema["required"] != null && (!(schema["required"] is JArray required) || required.Any(x => x.Type != JTokenType.String || props[x.Value<string>()] == null))) throw new ArgumentException("Invalid required property list.");
            if (props.Properties().Any(x => !(x.Value is JObject))) throw new ArgumentException("Every property schema must be an object.");
            return new JObject { ["name"] = attr.Name, ["description"] = attr.Description + " (Trusted installed editor extension; not sandboxed.)", ["inputSchema"] = schema };
        }
        internal static IEnumerable<JObject> Describe() => Names.Select(name => (JObject)Entries[name].Definition.DeepClone());
        internal static bool Exists(string name) => Available && name != null && Entries.ContainsKey(name);
        // Same top-level checks as before 0.20.1; extracted for direct testing.
        internal static void ValidateArguments(JObject schema, JObject arguments)
        {
            var props = (JObject)schema["properties"];
            foreach (var required in (schema["required"] as JArray ?? new JArray()).Values<string>()) if (arguments[required] == null || arguments[required].Type == JTokenType.Null) throw new ArgumentException("Missing argument: " + required);
            foreach (var field in arguments.Properties())
            {
                if (!(props[field.Name] is JObject spec)) throw new ArgumentException("Unknown argument: " + field.Name);
                // Basic scalar/array/object schemas use the same type checks as built-in tools.
                // Complex JSON Schema keywords remain the extension author's responsibility.
                if(spec["type"]?.Type==JTokenType.String && new[]{"string","integer","number","boolean","object","array"}.Contains(spec.Value<string>("type"))) ToolCatalog.ValidateArgument(field.Value,spec,field.Name);
                else if(spec["enum"] is JArray choices && !choices.Any(x=>JToken.DeepEquals(x,field.Value))) throw new ArgumentException("Invalid option: "+field.Name);
            }
        }
        internal static JToken Call(string name, JObject arguments)
        {
            if (!Exists(name)) throw new InvalidOperationException("Extension unavailable or disabled.");
            ToolCatalog.Write(); // all extension calls require edit mode and write permission; no read-only claim
            var entry = Entries[name];
            ValidateArguments((JObject)entry.Definition["inputSchema"], arguments);
            // Extension author must validate field types, ranges and semantics; no full JSON Schema engine.
            string result = (string)entry.Method.Invoke(null, new object[] { arguments.ToString(Formatting.None) });
            if (result == null || result.Length > 262144) throw new InvalidOperationException("Extension returned no result or exceeded the result limit. Inspect any side effects before retrying.");
            return JObject.Parse(result, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        }
    }
}

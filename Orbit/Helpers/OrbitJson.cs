#if SPT5
using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Orbit.Helpers;

// SPT 5.0 port: the game's Newtonsoft.Json is an IL2CPP copy that can't be used like before, so ORBIT
// uses System.Text.Json. These options keep Newtonsoft's defaults that ORBIT relied on: public fields are
// (de)serialized, names match case-insensitively, comments and trailing commas are accepted, and enums
// are read from names or numbers.
internal static class OrbitJson
{
    internal static readonly JsonSerializerOptions Options = Make(false);
    internal static readonly JsonSerializerOptions Indented = Make(true);

    private static JsonSerializerOptions Make(bool indented)
    {
        var options = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.AllowNamedFloatingPointLiterals,
            WriteIndented = indented,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        // SPT 5.0: interop Unity structs expose properties such as `normalized` that return the same type, so the
        // default converter recurses until it throws "possible object cycle". Write and read only the fields, in
        // the lower-case shape ORBIT's 4.1 files use ({"x":..,"y":..}).
        options.Converters.Add(new UnityStructConverter<UnityEngine.Vector2>(["x", "y"], v => [v.x, v.y], f => new UnityEngine.Vector2(f[0], f[1])));
        options.Converters.Add(new UnityStructConverter<UnityEngine.Vector3>(["x", "y", "z"], v => [v.x, v.y, v.z], f => new UnityEngine.Vector3(f[0], f[1], f[2])));
        options.Converters.Add(new UnityStructConverter<UnityEngine.Quaternion>(["x", "y", "z", "w"], v => [v.x, v.y, v.z, v.w], f => new UnityEngine.Quaternion(f[0], f[1], f[2], f[3])));
        options.Converters.Add(new UnityStructConverter<UnityEngine.Color>(["r", "g", "b", "a"], v => [v.r, v.g, v.b, v.a], f => new UnityEngine.Color(f[0], f[1], f[2], f[3])));
        return options;
    }

    internal static string Serialize(object value, bool indented = false) =>
        JsonSerializer.Serialize(value, value?.GetType() ?? typeof(object), indented ? Indented : Options);

    internal static T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);

    internal static T Deserialize<T>(string json, JsonSerializerOptions options) => JsonSerializer.Deserialize<T>(json, options);

    internal static readonly System.Text.Json.JsonDocumentOptions Document = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    // ORBIT's options with another naming policy for members without an explicit name.
    internal static JsonSerializerOptions With(JsonNamingPolicy naming) => new(Options) { PropertyNamingPolicy = naming };

    // Newtonsoft's JToken.ToString(): a string value without quotes, anything else as JSON.
    internal static string Text(System.Text.Json.Nodes.JsonNode node) =>
        node is System.Text.Json.Nodes.JsonValue value && value.TryGetValue(out string text) ? text : node?.ToJsonString() ?? "";

    // Newtonsoft's (string)token / (int?)token: null for a missing or null value.
    internal static string TextOrNull(System.Text.Json.Nodes.JsonNode node) => node == null ? null : Text(node);

    internal static int? IntOrNull(System.Text.Json.Nodes.JsonNode node) =>
        node is System.Text.Json.Nodes.JsonValue v ? (v.TryGetValue(out int i) ? i : v.TryGetValue(out string t) && int.TryParse(t, out i) ? i : null) : null;

    internal static T ToObject<T>(System.Text.Json.Nodes.JsonNode node) => node == null ? default : node.Deserialize<T>(Options);

    internal static System.Text.Json.Nodes.JsonNode FromObject(object value) => JsonSerializer.SerializeToNode(value, value?.GetType() ?? typeof(object), Options);

    internal static System.Text.Json.Nodes.JsonObject ParseObject(string json) =>
        System.Text.Json.Nodes.JsonNode.Parse(json, documentOptions: Document) as System.Text.Json.Nodes.JsonObject
        ?? throw new JsonException("Expected a JSON object.");

    internal static object Deserialize(string json, Type type) => JsonSerializer.Deserialize(json, type, Options);
}

// Reads and writes a Unity struct as an object of named floats. Missing names read as 0; names match case-insensitively.
internal sealed class UnityStructConverter<T>(string[] names, Func<T, float[]> split, Func<float[], T> build) : JsonConverter<T> where T : struct
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException($"Expected an object for {typeof(T).Name}");
        var values = new float[names.Length];
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) throw new JsonException($"Bad {typeof(T).Name} member");
            var name = reader.GetString();
            reader.Read();
            int index = Array.FindIndex(names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                reader.Skip();
                continue;
            }
            values[index] = reader.TokenType == JsonTokenType.String && float.TryParse(reader.GetString(),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                ? parsed : reader.GetSingle();
        }
        return build(values);
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        var values = split(value);
        writer.WriteStartObject();
        for (int i = 0; i < names.Length; i++) writer.WriteNumber(names[i], values[i]);
        writer.WriteEndObject();
    }
}
#endif

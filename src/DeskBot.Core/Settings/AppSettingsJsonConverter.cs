using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace DeskBot.Core.Settings;

/// <summary>
/// Reads settings one key at a time: a missing or unreadable value keeps its default and unknown keys are ignored,
/// so one bad value never resets the rest. Accepts v0.1 files and the key names of the macOS version.
/// </summary>
public sealed class AppSettingsJsonConverter : JsonConverter<AppSettings>
{
    private static readonly PropertyInfo[] Properties = typeof(AppSettings)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p is { CanRead: true, CanWrite: true })
        .ToArray();

    /// <summary>macOS key → property. Every other key has the same name on both platforms.</summary>
    private static readonly Dictionary<string, string> MacNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["startAtLogin"] = nameof(AppSettings.StartWithWindows),
        ["dockScreen"] = nameof(AppSettings.MonitorDeviceName),
    };

    public override AppSettings Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (JsonNode.Parse(ref reader) is not JsonObject json) throw new JsonException("Settings must be a JSON object.");
        var settings = new AppSettings();
        foreach (var (name, node) in json)
        {
            if (node is null) continue;
            var target = MacNames.GetValueOrDefault(name, name);
            var property = Array.Find(Properties, p => p.Name.Equals(target, StringComparison.OrdinalIgnoreCase));
            if (property is null) continue;
            try
            {
                var value = node.Deserialize(property.PropertyType, options);
                if (value is null || (value is Enum e && !Enum.IsDefined(property.PropertyType, e))) continue;
                property.SetValue(settings, value);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or FormatException or InvalidOperationException)
            {
                // keep the default for this key
            }
        }
        settings.SchemaVersion = Math.Max(settings.SchemaVersion, AppSettings.CurrentSchema);
        return settings;
    }

    public override void Write(Utf8JsonWriter writer, AppSettings value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        foreach (var property in Properties)
        {
            writer.WritePropertyName(property.Name);
            JsonSerializer.Serialize(writer, property.GetValue(value), property.PropertyType, options);
        }
        writer.WriteEndObject();
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace ModuladorVoz.Core.Effects;

/// <summary>Guarda y carga los presets personalizados del usuario en un archivo JSON.</summary>
public sealed class PresetStore(string filePath)
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string FilePath { get; } = filePath;

    public IReadOnlyList<VoicePreset> Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return [];
            var json = File.ReadAllText(FilePath);
            var items = JsonSerializer.Deserialize<List<VoicePreset>>(json, JsonOptions) ?? [];
            return items
                .Where(p => !string.IsNullOrWhiteSpace(p.Name) && p.Settings is not null)
                .Select(p => p with { BuiltIn = false })
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public void Save(IEnumerable<VoicePreset> presets)
    {
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(presets.Where(p => !p.BuiltIn).ToList(), JsonOptions);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, FilePath, overwrite: true);
    }
}

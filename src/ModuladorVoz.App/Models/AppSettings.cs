namespace ModuladorVoz.App.Models;

/// <summary>Configuración que se guarda entre sesiones en %AppData%\ModuladorVoz\ajustes.json.</summary>
public sealed class AppSettings
{
    public string? InputDeviceId { get; set; }
    public string? OutputDeviceId { get; set; }
    public string? MonitorDeviceId { get; set; }
    public bool MonitorVoice { get; set; }
    public bool MonitorSounds { get; set; } = true;
    public double MonitorVolume { get; set; } = 0.8;

    public double MicVolume { get; set; } = 1.0;
    public double NoiseGateDb { get; set; } = -55;

    public string? SelectedPreset { get; set; } = "Normal";
    public ModuladorVoz.Core.Effects.EffectSettings? CustomSettings { get; set; }

    public string? SoundFolder { get; set; }
    public double SoundsVolume { get; set; } = 0.8;
    /// <summary>Atajos de cada sonido: nombre de archivo → atajo serializado.</summary>
    public Dictionary<string, string> SoundHotkeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string? StopAllHotkey { get; set; }
    public string? ToggleEffectsHotkey { get; set; }
    public string? ToggleMuteHotkey { get; set; }

    public bool StartAutomatically { get; set; }
}

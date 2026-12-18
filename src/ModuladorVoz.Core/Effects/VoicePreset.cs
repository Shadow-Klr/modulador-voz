namespace ModuladorVoz.Core.Effects;

/// <summary>Un efecto con nombre que se muestra como botón en la interfaz.</summary>
public sealed record VoicePreset(string Name, string Icon, EffectSettings Settings, bool BuiltIn = false);

/// <summary>Efectos incluidos de serie.</summary>
public static class BuiltInPresets
{
    public static IReadOnlyList<VoicePreset> All { get; } =
    [
        new("Normal", "🎙", EffectSettings.Neutral, true),
        new("Grave", "🔉", new EffectSettings { PitchSemitones = -5, BassDb = 3 }, true),
        new("Agudo", "🔊", new EffectSettings { PitchSemitones = 5, BassDb = -3 }, true),
        new("Robot", "🤖", new EffectSettings { RobotMix = 0.9, RobotFrequency = 60, PitchSemitones = -1 }, true),
        new("Eco", "🏔", new EffectSettings { EchoMix = 0.5, EchoDelayMs = 320, EchoFeedback = 0.45 }, true),
        new("Radio", "📻", new EffectSettings { RadioFilter = true, RadioLowHz = 500, RadioHighHz = 2800, DistortionDrive = 4, OutputGainDb = 2 }, true),
        new("Antiterrorista", "🪖", new EffectSettings { PitchSemitones = -2, TacticalRadio = 1 }, true),
        new("Cantante virtual", "🎤", new EffectSettings { AutoTune = true, PitchSemitones = 12, FormantSemitones = 3.5, BassDb = -5, ReverbMix = 0.12, ReverbRoomSize = 0.4 }, true),
        new("Demonio", "😈", new EffectSettings { PitchSemitones = -9, BassDb = 6, DistortionDrive = 3, ReverbMix = 0.35, ReverbRoomSize = 0.7 }, true),
        new("Ardilla", "🐿", new EffectSettings { PitchSemitones = 10, BassDb = -6 }, true),
        new("Reverb", "⛪", new EffectSettings { ReverbMix = 0.55, ReverbRoomSize = 0.85 }, true),
        new("Distorsión", "⚡", new EffectSettings { DistortionDrive = 18, OutputGainDb = -3 }, true),
    ];
}

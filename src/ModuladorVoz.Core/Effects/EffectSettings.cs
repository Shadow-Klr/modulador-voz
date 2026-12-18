namespace ModuladorVoz.Core.Effects;

/// <summary>
/// Todos los parámetros de la cadena de voz. Cada efecto (predefinido o
/// personalizado) es simplemente una combinación de estos valores, así que
/// se pueden guardar como presets en JSON. Es inmutable: para cambiar algo
/// se crea una copia con <c>with</c>, lo que permite pasarla al hilo de audio
/// sin bloqueos.
/// </summary>
public sealed record EffectSettings
{
    /// <summary>Cambio de tono en semitonos (-12..+12).</summary>
    public double PitchSemitones { get; init; }

    /// <summary>Realce (+) o recorte (-) de graves en dB, por debajo de 250 Hz.</summary>
    public double BassDb { get; init; }

    /// <summary>Cantidad de voz robótica 0..1.</summary>
    public double RobotMix { get; init; }

    /// <summary>Frecuencia del modulador robótico en Hz.</summary>
    public double RobotFrequency { get; init; } = 70;

    /// <summary>Distorsión: ganancia 1..50 (1 = sin distorsión).</summary>
    public double DistortionDrive { get; init; } = 1;

    /// <summary>Filtro de radio/teléfono: activo o no.</summary>
    public bool RadioFilter { get; init; }

    /// <summary>Corte inferior del filtro de radio en Hz.</summary>
    public double RadioLowHz { get; init; } = 400;

    /// <summary>Corte superior del filtro de radio en Hz.</summary>
    public double RadioHighHz { get; init; } = 3000;

    /// <summary>Radio táctica (clic, estática y compresión) 0..1.</summary>
    public double TacticalRadio { get; init; }

    /// <summary>Afinar la voz a notas musicales, como una cantante sintética.</summary>
    public bool AutoTune { get; init; }

    /// <summary>Timbre en semitonos cuando <see cref="AutoTune"/> está activo (-6..+8).</summary>
    public double FormantSemitones { get; init; }

    /// <summary>Cantidad de eco 0..1.</summary>
    public double EchoMix { get; init; }

    /// <summary>Retardo del eco en milisegundos.</summary>
    public double EchoDelayMs { get; init; } = 300;

    /// <summary>Realimentación del eco 0..0.95.</summary>
    public double EchoFeedback { get; init; } = 0.4;

    /// <summary>Cantidad de reverberación 0..1.</summary>
    public double ReverbMix { get; init; }

    /// <summary>Tamaño de la sala 0..1.</summary>
    public double ReverbRoomSize { get; init; } = 0.6;

    /// <summary>Volumen final en dB (-20..+12).</summary>
    public double OutputGainDb { get; init; }

    public static EffectSettings Neutral { get; } = new();

    public bool IsNeutral => this == Neutral;
}

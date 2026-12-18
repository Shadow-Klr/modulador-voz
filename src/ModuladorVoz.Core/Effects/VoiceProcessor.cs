using ModuladorVoz.Core.Dsp;

namespace ModuladorVoz.Core.Effects;

/// <summary>
/// Cadena completa de procesado de voz (mono). Orden:
/// puerta de ruido → tono (o afinación) → graves → robot → distorsión → radio → radio táctica → eco → reverb → volumen → limitador.
/// <para>
/// Es seguro cambiar <see cref="Settings"/> desde otro hilo (la interfaz)
/// mientras el hilo de audio llama a <see cref="Process"/>.
/// </para>
/// </summary>
public sealed class VoiceProcessor
{
    private readonly int _sampleRate;
    private readonly NoiseGate _gate;
    private readonly PitchShifter _pitch;
    private readonly Biquad _bass = new();
    private readonly Robot _robot;
    private readonly Distortion _distortion = new();
    private readonly Biquad _radioHigh = new();
    private readonly Biquad _radioLow = new();
    private readonly Biquad _radioHigh2 = new();
    private readonly Biquad _radioLow2 = new();
    private readonly TacticalRadio _tactical;
    private readonly SingingVoice _singing;
    private readonly Echo _echo;
    private readonly Reverb _reverb;
    private readonly Limiter _limiter;

    private volatile EffectSettings _settings = EffectSettings.Neutral;
    private EffectSettings? _applied;
    private float _gain = 1f;
    private float _currentGain = 1f;

    public VoiceProcessor(int sampleRate)
    {
        _sampleRate = sampleRate;
        _gate = new NoiseGate(sampleRate);
        _pitch = new PitchShifter(sampleRate);
        _robot = new Robot(sampleRate);
        _tactical = new TacticalRadio(sampleRate);
        _singing = new SingingVoice(sampleRate);
        _echo = new Echo(sampleRate);
        _reverb = new Reverb(sampleRate);
        _limiter = new Limiter(sampleRate);
    }

    public int SampleRate => _sampleRate;

    public EffectSettings Settings
    {
        get => _settings;
        set => _settings = value ?? EffectSettings.Neutral;
    }

    /// <summary>Si es falso, la voz pasa sin efectos (solo puerta y volumen del micro).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Umbral de la puerta de ruido en dBFS. -80 = desactivada.</summary>
    public float NoiseGateDb { get; set; } = -55f;

    /// <summary>Volumen del micrófono antes de los efectos (lineal).</summary>
    public float InputGain { get; set; } = 1f;

    public void Process(Span<float> samples)
    {
        var s = _settings;
        if (!ReferenceEquals(s, _applied))
            Apply(s);

        float inGain = InputGain;
        if (inGain != 1f)
            for (int i = 0; i < samples.Length; i++) samples[i] *= inGain;

        if (NoiseGateDb > -80f)
        {
            _gate.ThresholdDb = NoiseGateDb;
            _gate.Process(samples);
        }

        if (Enabled)
        {
            if (s.AutoTune) _singing.Process(samples);
            else if (Math.Abs(s.PitchSemitones) > 0.01) _pitch.Process(samples);
            if (Math.Abs(s.BassDb) > 0.1) _bass.Process(samples);
            if (s.RobotMix > 0.001) _robot.Process(samples);
            if (s.DistortionDrive > 1.01) _distortion.Process(samples);
            if (s.RadioFilter)
            {
                _radioHigh.Process(samples);
                _radioHigh2.Process(samples);
                _radioLow.Process(samples);
                _radioLow2.Process(samples);
            }
            if (s.TacticalRadio > 0.001) _tactical.Process(samples);
            if (s.EchoMix > 0.001) _echo.Process(samples);
            if (s.ReverbMix > 0.001) _reverb.Process(samples);
        }

        // Volumen con rampa (evita chasquidos) + limitador, que baja el volumen de
        // los picos en vez de recortarlos. SoftLimit queda como red de seguridad.
        float target = Enabled ? _gain : 1f;
        float step = (target - _currentGain) / Math.Max(1, samples.Length);
        for (int i = 0; i < samples.Length; i++)
        {
            _currentGain += step;
            samples[i] *= _currentGain;
        }
        _currentGain = target;
        _limiter.Process(samples);
        for (int i = 0; i < samples.Length; i++) samples[i] = SoftLimit(samples[i]);
    }

    /// <summary>Limitador suave: lineal hasta 0.8 y curva tanh por encima, nunca supera 1.</summary>
    internal static float SoftLimit(float x)
    {
        const float knee = 0.8f;
        float a = MathF.Abs(x);
        if (a <= knee) return x;
        float y = knee + (1 - knee) * MathF.Tanh((a - knee) / (1 - knee));
        return MathF.CopySign(y, x);
    }

    private void Apply(EffectSettings s)
    {
        var previous = _applied;
        _applied = s;

        _pitch.Ratio = PitchShifter.SemitonesToRatio(Math.Clamp(s.PitchSemitones, -24, 24));
        _bass.SetLowShelf(_sampleRate, 250, Math.Clamp(s.BassDb, -24, 24));
        _robot.Frequency = s.RobotFrequency;
        _robot.Mix = (float)Math.Clamp(s.RobotMix, 0, 1);
        _distortion.Drive = (float)Math.Clamp(s.DistortionDrive, 1, 50);

        double low = Math.Clamp(s.RadioLowHz, 50, 8000);
        double high = Math.Clamp(s.RadioHighHz, low + 100, 16000);
        _radioHigh.SetHighPass(_sampleRate, low);
        _radioHigh2.SetHighPass(_sampleRate, low);
        _radioLow.SetLowPass(_sampleRate, high);
        _radioLow2.SetLowPass(_sampleRate, high);
        if (previous is not null && previous.RadioFilter != s.RadioFilter)
        {
            _radioHigh.Reset(); _radioHigh2.Reset(); _radioLow.Reset(); _radioLow2.Reset();
        }

        _tactical.Mix = (float)Math.Clamp(s.TacticalRadio, 0, 1);
        if (s.TacticalRadio <= 0.001) _tactical.Reset();

        _singing.ShiftSemitones = Math.Clamp(s.PitchSemitones, -24, 24);
        _singing.FormantRatio = PitchShifter.SemitonesToRatio(Math.Clamp(s.FormantSemitones, -6, 8));
        if (!s.AutoTune) _singing.Reset();

        _echo.DelayMs = Math.Clamp(s.EchoDelayMs, 20, 1900);
        _echo.Feedback = (float)Math.Clamp(s.EchoFeedback, 0, 0.95);
        _echo.Mix = (float)Math.Clamp(s.EchoMix, 0, 1);
        if (s.EchoMix <= 0.001) _echo.Reset();

        _reverb.RoomSize = (float)Math.Clamp(s.ReverbRoomSize, 0, 1);
        _reverb.Mix = (float)Math.Clamp(s.ReverbMix, 0, 1);
        if (s.ReverbMix <= 0.001) _reverb.Reset();

        _gain = MathF.Pow(10, (float)Math.Clamp(s.OutputGainDb, -40, 20) / 20f);
    }
}

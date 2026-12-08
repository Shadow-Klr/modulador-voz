namespace ModuladorVoz.Core.Dsp;

/// <summary>
/// Puerta de ruido: silencia el micrófono cuando el nivel baja del umbral,
/// para que el eco o la reverb no amplifiquen el ruido de fondo.
/// </summary>
public sealed class NoiseGate
{
    private readonly float _attack;
    private readonly float _release;
    private float _env;
    private float _gain;
    private int _holdLeft;
    private readonly int _holdSamples;

    public NoiseGate(int sampleRate)
    {
        _attack = 1 - MathF.Exp(-1f / (sampleRate * 0.002f));
        _release = 1 - MathF.Exp(-1f / (sampleRate * 0.08f));
        _holdSamples = sampleRate / 10;
    }

    /// <summary>Umbral en dBFS (-80 desactiva la puerta prácticamente).</summary>
    public float ThresholdDb { get; set; } = -50f;

    public void Process(Span<float> samples)
    {
        float threshold = MathF.Pow(10, ThresholdDb / 20f);
        for (int i = 0; i < samples.Length; i++)
        {
            float a = MathF.Abs(samples[i]);
            _env += (a > _env ? 0.2f : 0.0005f) * (a - _env);
            bool open = _env > threshold;
            if (open) _holdLeft = _holdSamples;
            else if (_holdLeft > 0) { _holdLeft--; open = true; }

            float target = open ? 1f : 0f;
            _gain += (open ? _attack : _release) * (target - _gain);
            samples[i] *= _gain;
        }
    }
}

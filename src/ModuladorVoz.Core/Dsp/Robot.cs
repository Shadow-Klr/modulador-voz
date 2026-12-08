namespace ModuladorVoz.Core.Dsp;

/// <summary>
/// Voz robótica: modulador en anillo más un filtro peine corto que da el
/// timbre metálico.
/// </summary>
public sealed class Robot
{
    private readonly int _sampleRate;
    private readonly float[] _comb;
    private int _combPos;
    private double _phase;

    public Robot(int sampleRate)
    {
        _sampleRate = sampleRate;
        _comb = new float[Math.Max(1, sampleRate / 200)]; // 5 ms
    }

    /// <summary>Frecuencia del modulador en Hz (30..300).</summary>
    public double Frequency { get; set; } = 70;

    /// <summary>Cantidad de efecto 0..1.</summary>
    public float Mix { get; set; } = 1f;

    public void Reset() { Array.Clear(_comb); _phase = 0; }

    public void Process(Span<float> samples)
    {
        double inc = 2 * Math.PI * Math.Clamp(Frequency, 10, 1000) / _sampleRate;
        for (int i = 0; i < samples.Length; i++)
        {
            float x = samples[i];
            float ring = x * (float)Math.Sin(_phase);
            _phase += inc;
            if (_phase > 2 * Math.PI) _phase -= 2 * Math.PI;

            float delayed = _comb[_combPos];
            float metal = ring + delayed * 0.6f;
            _comb[_combPos] = metal;
            if (++_combPos >= _comb.Length) _combPos = 0;

            samples[i] = x * (1 - Mix) + metal * Mix * 1.4f;
        }
    }
}

namespace ModuladorVoz.Core.Dsp;

/// <summary>Eco simple con realimentación y filtro paso bajo en la repetición.</summary>
public sealed class Echo
{
    private readonly float[] _buffer;
    private readonly int _sampleRate;
    private int _pos;
    private int _delaySamples;
    private float _damp;

    public Echo(int sampleRate, double maxDelayMs = 2000)
    {
        _sampleRate = sampleRate;
        _buffer = new float[(int)(sampleRate * maxDelayMs / 1000) + 1];
        DelayMs = 300;
    }

    public double DelayMs
    {
        set => _delaySamples = Math.Clamp((int)(_sampleRate * value / 1000), 1, _buffer.Length - 1);
    }

    /// <summary>Realimentación 0..0.95.</summary>
    public float Feedback { get; set; } = 0.4f;

    /// <summary>Cantidad de señal con eco mezclada 0..1.</summary>
    public float Mix { get; set; } = 0.35f;

    public void Reset() => Array.Clear(_buffer);

    public void Process(Span<float> samples)
    {
        float fb = Math.Clamp(Feedback, 0f, 0.95f);
        for (int i = 0; i < samples.Length; i++)
        {
            int read = _pos - _delaySamples;
            if (read < 0) read += _buffer.Length;
            float delayed = _buffer[read];
            // Paso bajo de un polo: cada repetición suena un poco más apagada.
            _damp += 0.6f * (delayed - _damp);
            float x = samples[i];
            _buffer[_pos] = x + _damp * fb;
            samples[i] = x + delayed * Mix;
            if (++_pos >= _buffer.Length) _pos = 0;
        }
    }
}

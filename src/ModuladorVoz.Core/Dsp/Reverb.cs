namespace ModuladorVoz.Core.Dsp;

/// <summary>
/// Reverberación mono estilo Freeverb (8 filtros peine + 4 pasa-todo),
/// con los tamaños originales escalados a la frecuencia de muestreo.
/// </summary>
public sealed class Reverb
{
    private static readonly int[] CombTunings = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
    private static readonly int[] AllpassTunings = { 556, 441, 341, 225 };

    private readonly Comb[] _combs;
    private readonly Allpass[] _allpasses;

    public Reverb(int sampleRate)
    {
        double scale = sampleRate / 44100.0;
        _combs = CombTunings.Select(t => new Comb((int)(t * scale))).ToArray();
        _allpasses = AllpassTunings.Select(t => new Allpass((int)(t * scale))).ToArray();
        RoomSize = 0.6f;
    }

    /// <summary>Tamaño de la sala 0..1.</summary>
    public float RoomSize
    {
        set
        {
            float fb = 0.7f + Math.Clamp(value, 0f, 1f) * 0.28f;
            foreach (var c in _combs) c.Feedback = fb;
        }
    }

    /// <summary>Amortiguación de agudos 0..1.</summary>
    public float Damping
    {
        set { foreach (var c in _combs) c.Damp = Math.Clamp(value, 0f, 1f) * 0.4f; }
    }

    /// <summary>Cantidad de reverberación mezclada 0..1.</summary>
    public float Mix { get; set; } = 0.3f;

    public void Reset()
    {
        foreach (var c in _combs) c.Reset();
        foreach (var a in _allpasses) a.Reset();
    }

    public void Process(Span<float> samples)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            float input = samples[i] * 0.015f;
            float wet = 0;
            foreach (var c in _combs) wet += c.Process(input);
            foreach (var a in _allpasses) wet = a.Process(wet);
            samples[i] = samples[i] * (1 - Mix * 0.5f) + wet * Mix * 3f;
        }
    }

    private sealed class Comb(int size)
    {
        private readonly float[] _buf = new float[Math.Max(1, size)];
        private int _idx;
        private float _store;
        public float Feedback;
        public float Damp = 0.2f;

        public float Process(float input)
        {
            float output = _buf[_idx];
            _store = output * (1 - Damp) + _store * Damp;
            _buf[_idx] = input + _store * Feedback;
            if (++_idx >= _buf.Length) _idx = 0;
            return output;
        }

        public void Reset() { Array.Clear(_buf); _store = 0; }
    }

    private sealed class Allpass(int size)
    {
        private readonly float[] _buf = new float[Math.Max(1, size)];
        private int _idx;

        public float Process(float input)
        {
            float bufout = _buf[_idx];
            float output = -input + bufout;
            _buf[_idx] = input + bufout * 0.5f;
            if (++_idx >= _buf.Length) _idx = 0;
            return output;
        }

        public void Reset() => Array.Clear(_buf);
    }
}

namespace ModuladorVoz.Core.Dsp;

/// <summary>
/// Voz cantada sintética: detecta el tono de la voz, lo lleva a la nota más
/// cercana de la escala de do mayor y la resintetiza con PSOLA (granos de dos
/// periodos). Al trabajar por granos se puede mover el tono sin mover el
/// timbre, y al revés: <see cref="FormantRatio"/> cambia solo el timbre.
/// <para>Latencia: 1900 muestras ≈ 40 ms a 48 kHz.</para>
/// </summary>
public sealed class SingingVoice
{
    private const int RingSize = 1 << 13, Mask = RingSize - 1;
    private const int Latency = 1900;
    private const int Decimation = 4;
    private const int WindowDecimated = 400;
    private static readonly bool[] Scale =
        [true, false, true, false, true, true, false, true, false, true, false, true];

    private readonly int _sampleRate, _minPeriod, _maxPeriod, _unvoicedPeriod, _analysisStep;
    private readonly float[] _in = new float[RingSize];
    private readonly float[] _out = new float[RingSize];
    private readonly float[] _decimated;
    private readonly float[] _correlation;
    private readonly Biquad _detectorFilter = new();
    private readonly float[] _filtered = new float[RingSize];

    private long _n = Latency;          // muestras recibidas (con margen para no usar índices negativos)
    private double _nextGrain = Latency;
    private long _mark, _previousMark;  // marcas de periodo en la entrada
    private double _period;
    private bool _voiced;
    private int _untilAnalysis;
    private double _note = double.NaN;  // nota actual (MIDI)
    private double _glide = double.NaN;
    private double _noteAge, _vibratoPhase;

    public SingingVoice(int sampleRate)
    {
        _sampleRate = sampleRate;
        _minPeriod = sampleRate / 600;
        _maxPeriod = sampleRate / 75;
        _unvoicedPeriod = sampleRate / 200;
        _analysisStep = sampleRate / 200;
        _period = _unvoicedPeriod;
        _decimated = new float[WindowDecimated + _maxPeriod / Decimation + 2];
        _correlation = new float[_maxPeriod / Decimation + 2];
        _detectorFilter.SetLowPass(sampleRate, 1000);
        _mark = _previousMark = _n;
    }

    /// <summary>Semitonos que se sube (o baja) la voz antes de buscar la nota.</summary>
    public double ShiftSemitones { get; set; }

    /// <summary>Timbre: &gt; 1 más agudo y juvenil, &lt; 1 más grave.</summary>
    public double FormantRatio
    {
        get => _formantRatio;
        set => _formantRatio = Math.Clamp(value, 0.7, 1.6);
    }
    private double _formantRatio = 1;

    public int LatencySamples => Latency;

    /// <summary>Tono detectado en Hz, o 0 si no hay voz.</summary>
    public double DetectedFrequency => _voiced ? _sampleRate / _period : 0;

    public void Reset()
    {
        Array.Clear(_in); Array.Clear(_out); Array.Clear(_filtered);
        _detectorFilter.Reset();
        _n = Latency;
        _nextGrain = Latency;
        _mark = _previousMark = _n;
        _period = _unvoicedPeriod;
        _voiced = false;
        _untilAnalysis = 0;
        _note = _glide = double.NaN;
        _noteAge = _vibratoPhase = 0;
    }

    public void Process(Span<float> samples)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            float x = samples[i];
            _in[_n & Mask] = x;
            _filtered[_n & Mask] = _detectorFilter.Process(x);
            _n++;

            if (--_untilAnalysis <= 0)
            {
                _untilAnalysis = _analysisStep;
                DetectPitch();
            }
            AdvanceMarks();

            // "t" es la muestra que sale ahora, en tiempo de entrada.
            long t = _n - Latency;
            while (_nextGrain - _period / _formantRatio - 1 <= t) AddGrain();

            samples[i] = _out[t & Mask];
            _out[t & Mask] = 0;
        }
    }

    /// <summary>Autocorrelación normalizada sobre la voz filtrada y diezmada.</summary>
    private void DetectPitch()
    {
        long start = _n - (long)_decimated.Length * Decimation;
        for (int i = 0; i < _decimated.Length; i++)
        {
            long k = start + (long)i * Decimation;
            _decimated[i] = k < 0 ? 0 : _filtered[k & Mask];
        }

        int minLag = _minPeriod / Decimation, maxLag = _maxPeriod / Decimation;
        double e0 = 0;
        for (int i = 0; i < WindowDecimated; i++) e0 += _decimated[i] * _decimated[i];
        bool loud = e0 / WindowDecimated > 0.003 * 0.003;

        float best = 0;
        if (loud)
        {
            double e1 = 0;
            for (int i = minLag - 1; i < minLag - 1 + WindowDecimated; i++) e1 += _decimated[i] * _decimated[i];
            for (int lag = minLag - 1; lag <= maxLag + 1; lag++)
            {
                double sum = 0;
                for (int i = 0; i < WindowDecimated; i++) sum += _decimated[i] * _decimated[i + lag];
                _correlation[lag] = (float)(sum / Math.Sqrt(e0 * Math.Max(e1, 1e-12) + 1e-18));
                if (lag >= minLag && lag <= maxLag) best = Math.Max(best, _correlation[lag]);
                if (lag + WindowDecimated < _decimated.Length)
                    e1 += _decimated[lag + WindowDecimated] * _decimated[lag + WindowDecimated] - _decimated[lag] * _decimated[lag];
            }
        }

        double period = 0;
        if (best > (_voiced ? 0.45f : 0.6f))
        {
            // El primer pico alto: así no se confunde con la octava de abajo.
            for (int lag = minLag; lag <= maxLag; lag++)
            {
                float c = _correlation[lag], l = _correlation[lag - 1], r = _correlation[lag + 1];
                if (c < 0.88f * best || c < l || c < r) continue;
                double bend = l - 2 * c + r;
                double offset = Math.Abs(bend) < 1e-9 ? 0 : Math.Clamp(0.5 * (l - r) / bend, -0.5, 0.5);
                period = (lag + offset) * Decimation;
                break;
            }
        }

        if (period <= 0)
        {
            _voiced = false;
            _period = _unvoicedPeriod;
            return;
        }
        _period = Math.Clamp(period, _minPeriod, _maxPeriod);
        _voiced = true;
        UpdateNote();
    }

    private void UpdateNote()
    {
        double midi = 69 + 12 * Math.Log2(_sampleRate / _period / 440) + ShiftSemitones;
        midi = Math.Clamp(midi, 36, 81);
        // Con histéresis, para que no salte entre dos notas vecinas.
        if (double.IsNaN(_note) || Math.Abs(midi - _note) > 1.2)
        {
            double nearest = _note;
            double distance = double.MaxValue;
            for (int m = (int)midi - 2; m <= (int)midi + 3; m++)
            {
                double d = Math.Abs(m - midi);
                if (Scale[((m % 12) + 12) % 12] && d < distance) { distance = d; nearest = m; }
            }
            if (nearest != _note) { _note = nearest; _noteAge = 0; }
        }
    }

    /// <summary>Coloca una marca por periodo, siempre en el mismo punto de la onda.</summary>
    private void AdvanceMarks()
    {
        while (true)
        {
            int p = (int)Math.Round(_period);
            int half = p / 2, search = _voiced ? p / 6 : 0;
            if (_mark + p + search + half >= _n) return;
            long next = _mark + p;
            if (_voiced)
            {
                double best = double.MinValue;
                long at = next;
                for (long c = next - search; c <= next + search; c += 2)
                {
                    double sum = 0, energy = 1e-9;
                    for (int k = -half; k <= half; k += 4)
                    {
                        float v = _in[(c + k) & Mask];
                        sum += _in[(_mark + k) & Mask] * v;
                        energy += v * v;
                    }
                    double score = sum / Math.Sqrt(energy);
                    if (score > best) { best = score; at = c; }
                }
                next = at;
            }
            _previousMark = _mark;
            _mark = next;
        }
    }

    private void AddGrain()
    {
        double period = _period;
        double center = _nextGrain;
        // La marca más cercana al momento que toca sonar.
        double source = center;
        if (_voiced)
        {
            double reference = center <= (_mark + _previousMark) / 2.0 ? _previousMark : _mark;
            source = reference + Math.Round((center - reference) / period) * period;
        }

        double half = period / _formantRatio;
        double spacing = half;
        if (_voiced) spacing = _sampleRate / TargetFrequency();
        float gain = (float)(spacing / half);

        long first = (long)Math.Ceiling(center - half), last = (long)Math.Floor(center + half);
        long oldest = _n - Latency;
        for (long k = Math.Max(first, oldest); k <= last; k++)
        {
            double d = k - center;
            double window = 0.5 + 0.5 * Math.Cos(Math.PI * d / half);
            double pos = source + d * _formantRatio;
            long p0 = (long)Math.Floor(pos);
            if (p0 + 1 >= _n) continue;
            float frac = (float)(pos - p0);
            float v = _in[p0 & Mask] * (1 - frac) + _in[(p0 + 1) & Mask] * frac;
            _out[k & Mask] += (float)window * gain * v;
        }
        _nextGrain += spacing;
        _noteAge += spacing / _sampleRate;
    }

    private double TargetFrequency()
    {
        // Cambio de nota rápido pero no instantáneo, y vibrato en las notas largas.
        _glide = double.IsNaN(_glide) ? _note : _glide + 0.35 * (_note - _glide);
        double depth = 0.22 * Math.Clamp((_noteAge - 0.25) / 0.3, 0, 1);
        double note = _glide + depth * Math.Sin(_vibratoPhase);
        double f = 440 * Math.Pow(2, (note - 69) / 12);
        _vibratoPhase = (_vibratoPhase + 2 * Math.PI * 5.5 / f) % (2 * Math.PI);
        return f;
    }
}
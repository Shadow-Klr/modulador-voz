namespace ModuladorVoz.Core.Dsp;

/// <summary>
/// Cambiador de tono por "phase vocoder" (algoritmo clásico descrito por
/// Stephan M. Bernsee). Analiza el audio en ventanas solapadas con FFT,
/// desplaza las frecuencias y lo vuelve a sintetizar. Conserva bien la
/// duración y la claridad, incluso bajando una octava.
/// <para>Latencia: (tamaño FFT − salto) muestras ≈ 32 ms a 48 kHz.</para>
/// </summary>
public sealed class PitchShifter
{
    private const int Oversampling = 4;

    private readonly int _size;
    private readonly int _step;
    private readonly int _latency;
    private readonly double _sampleRate;
    private readonly double[] _window;
    private readonly float[] _inFifo;
    private readonly float[] _outFifo;
    private readonly double[] _re, _im;
    private readonly double[] _lastPhase, _sumPhase;
    private readonly double[] _anaFreq, _anaMagn, _synFreq, _synMagn;
    private readonly double[] _outAccum;
    private int _rover;
    private double _ratio = 1.0;

    public PitchShifter(int sampleRate, int fftSize = 2048)
    {
        if (fftSize < 256 || (fftSize & (fftSize - 1)) != 0)
            throw new ArgumentException("El tamaño de la FFT debe ser potencia de 2 y ≥ 256.", nameof(fftSize));
        _sampleRate = sampleRate;
        _size = fftSize;
        _step = fftSize / Oversampling;
        _latency = fftSize - _step;
        _window = new double[fftSize];
        for (int k = 0; k < fftSize; k++)
            _window[k] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * k / fftSize);
        _inFifo = new float[fftSize];
        _outFifo = new float[fftSize];
        _re = new double[fftSize];
        _im = new double[fftSize];
        int bins = fftSize / 2 + 1;
        _lastPhase = new double[bins];
        _sumPhase = new double[bins];
        _anaFreq = new double[bins];
        _anaMagn = new double[bins];
        _synFreq = new double[bins];
        _synMagn = new double[bins];
        _outAccum = new double[fftSize * 2];
        _rover = _latency;
    }

    /// <summary>Relación de tono: 1 = sin cambio, 2 = una octava arriba, 0.5 = una octava abajo.</summary>
    public double Ratio
    {
        get => _ratio;
        set => _ratio = Math.Clamp(value, 0.25, 4.0);
    }

    /// <summary>Latencia que añade el efecto, en muestras.</summary>
    public int LatencySamples => _latency;

    public static double SemitonesToRatio(double semitones) => Math.Pow(2, semitones / 12.0);

    public void Reset()
    {
        Array.Clear(_inFifo); Array.Clear(_outFifo); Array.Clear(_outAccum);
        Array.Clear(_lastPhase); Array.Clear(_sumPhase);
        _rover = _latency;
    }

    public void Process(Span<float> samples)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            _inFifo[_rover] = samples[i];
            samples[i] = _outFifo[_rover - _latency];
            if (++_rover >= _size)
            {
                _rover = _latency;
                ProcessFrame();
            }
        }
    }

    private void ProcessFrame()
    {
        int n = _size, half = n / 2;
        double freqPerBin = _sampleRate / n;
        double expected = 2 * Math.PI * _step / n;

        for (int k = 0; k < n; k++)
        {
            _re[k] = _inFifo[k] * _window[k];
            _im[k] = 0;
        }
        Fft.Transform(_re, _im, inverse: false);

        // Análisis: magnitud y frecuencia real de cada bin
        for (int k = 0; k <= half; k++)
        {
            double re = _re[k], im = _im[k];
            double magn = 2 * Math.Sqrt(re * re + im * im);
            double phase = Math.Atan2(im, re);
            double tmp = phase - _lastPhase[k];
            _lastPhase[k] = phase;
            tmp -= k * expected;
            long qpd = (long)(tmp / Math.PI);
            if (qpd >= 0) qpd += qpd & 1; else qpd -= qpd & 1;
            tmp -= Math.PI * qpd;
            tmp = Oversampling * tmp / (2 * Math.PI);
            _anaMagn[k] = magn;
            _anaFreq[k] = (k + tmp) * freqPerBin;
        }

        // Desplazamiento de tono
        Array.Clear(_synMagn);
        Array.Clear(_synFreq);
        for (int k = 0; k <= half; k++)
        {
            int index = (int)(k * _ratio);
            if (index > half) break;
            _synMagn[index] += _anaMagn[k];
            _synFreq[index] = _anaFreq[k] * _ratio;
        }

        // Síntesis
        for (int k = 0; k <= half; k++)
        {
            double tmp = (_synFreq[k] / freqPerBin) - k;
            tmp = 2 * Math.PI * tmp / Oversampling;
            tmp += k * expected;
            _sumPhase[k] += tmp;
            // Mantiene la fase acotada para no perder precisión con el tiempo.
            _sumPhase[k] = Math.IEEERemainder(_sumPhase[k], 2 * Math.PI);
            double phase = _sumPhase[k];
            _re[k] = _synMagn[k] * Math.Cos(phase);
            _im[k] = _synMagn[k] * Math.Sin(phase);
        }
        for (int k = half + 1; k < n; k++) { _re[k] = 0; _im[k] = 0; }

        Fft.Transform(_re, _im, inverse: true);

        // Hann en análisis y síntesis con solape 4: la suma de ventanas² vale 1.5,
        // así que se compensa para que el volumen no cambie.
        double norm = 2.0 / (half * Oversampling) / 1.5;
        for (int k = 0; k < n; k++)
            _outAccum[k] += _window[k] * _re[k] * norm;
        for (int k = 0; k < _step; k++)
            _outFifo[k] = (float)_outAccum[k];

        Array.Copy(_outAccum, _step, _outAccum, 0, n);
        Array.Clear(_outAccum, n, _step);
        Array.Copy(_inFifo, _step, _inFifo, 0, _latency);
    }
}

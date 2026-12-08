namespace ModuladorVoz.Core.Dsp;

/// <summary>
/// Filtro biquad (fórmulas del "Audio EQ Cookbook" de R. Bristow-Johnson).
/// Procesa un canal mono en forma directa transpuesta II.
/// </summary>
public sealed class Biquad
{
    private double _b0, _b1, _b2, _a1, _a2;
    private double _z1, _z2;

    public static Biquad LowPass(double sampleRate, double freq, double q = 0.7071)
    {
        var f = new Biquad();
        f.SetLowPass(sampleRate, freq, q);
        return f;
    }

    public static Biquad HighPass(double sampleRate, double freq, double q = 0.7071)
    {
        var f = new Biquad();
        f.SetHighPass(sampleRate, freq, q);
        return f;
    }

    public void SetLowPass(double sampleRate, double freq, double q = 0.7071)
    {
        var (cos, alpha) = Prepare(sampleRate, freq, q);
        Set(b0: (1 - cos) / 2, b1: 1 - cos, b2: (1 - cos) / 2,
            a0: 1 + alpha, a1: -2 * cos, a2: 1 - alpha);
    }

    public void SetHighPass(double sampleRate, double freq, double q = 0.7071)
    {
        var (cos, alpha) = Prepare(sampleRate, freq, q);
        Set(b0: (1 + cos) / 2, b1: -(1 + cos), b2: (1 + cos) / 2,
            a0: 1 + alpha, a1: -2 * cos, a2: 1 - alpha);
    }

    /// <summary>Estantería de graves: realza (gainDb &gt; 0) o atenúa por debajo de freq.</summary>
    public void SetLowShelf(double sampleRate, double freq, double gainDb, double slope = 1.0)
    {
        double a = Math.Pow(10, gainDb / 40);
        double w0 = 2 * Math.PI * Clamp(freq, sampleRate) / sampleRate;
        double cos = Math.Cos(w0), sin = Math.Sin(w0);
        double alpha = sin / 2 * Math.Sqrt((a + 1 / a) * (1 / slope - 1) + 2);
        double sq = 2 * Math.Sqrt(a) * alpha;
        Set(b0: a * ((a + 1) - (a - 1) * cos + sq),
            b1: 2 * a * ((a - 1) - (a + 1) * cos),
            b2: a * ((a + 1) - (a - 1) * cos - sq),
            a0: (a + 1) + (a - 1) * cos + sq,
            a1: -2 * ((a - 1) + (a + 1) * cos),
            a2: (a + 1) + (a - 1) * cos - sq);
    }

    public void Reset() => _z1 = _z2 = 0;

    public float Process(float x)
    {
        double y = _b0 * x + _z1;
        _z1 = _b1 * x - _a1 * y + _z2;
        _z2 = _b2 * x - _a2 * y;
        return (float)y;
    }

    public void Process(Span<float> buffer)
    {
        for (int i = 0; i < buffer.Length; i++)
            buffer[i] = Process(buffer[i]);
    }

    private static double Clamp(double freq, double sampleRate) =>
        Math.Clamp(freq, 10, sampleRate * 0.45);

    private static (double cos, double alpha) Prepare(double sampleRate, double freq, double q)
    {
        double w0 = 2 * Math.PI * Clamp(freq, sampleRate) / sampleRate;
        return (Math.Cos(w0), Math.Sin(w0) / (2 * q));
    }

    private void Set(double b0, double b1, double b2, double a0, double a1, double a2)
    {
        _b0 = b0 / a0; _b1 = b1 / a0; _b2 = b2 / a0;
        _a1 = a1 / a0; _a2 = a2 / a0;
    }
}

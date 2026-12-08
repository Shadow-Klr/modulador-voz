namespace ModuladorVoz.Core.Tests;

internal static class Signal
{
    public static float[] Sine(double freq, int sampleRate, int length, float amp = 0.5f) =>
        Enumerable.Range(0, length).Select(i => amp * (float)Math.Sin(2 * Math.PI * freq * i / sampleRate)).ToArray();

    /// <summary>Estima la frecuencia dominante (50..2000 Hz) con un barrido de Goertzel.</summary>
    public static double EstimateFrequency(ReadOnlySpan<float> s, int sampleRate)
    {
        double best = 0, bestFreq = 0;
        for (double f = 50; f <= 2000; f += 2)
        {
            double coeff = 2 * Math.Cos(2 * Math.PI * f / sampleRate);
            double q1 = 0, q2 = 0;
            foreach (var x in s)
            {
                double q0 = coeff * q1 - q2 + x;
                q2 = q1;
                q1 = q0;
            }
            double power = q1 * q1 + q2 * q2 - coeff * q1 * q2;
            if (power > best) { best = power; bestFreq = f; }
        }
        return bestFreq;
    }
}

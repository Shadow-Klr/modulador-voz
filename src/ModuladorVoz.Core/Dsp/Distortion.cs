namespace ModuladorVoz.Core.Dsp;

/// <summary>Saturación suave (tanh) con control de ganancia y mezcla.</summary>
public sealed class Distortion
{
    /// <summary>Ganancia de entrada 1..50.</summary>
    public float Drive { get; set; } = 8f;

    /// <summary>Mezcla 0..1.</summary>
    public float Mix { get; set; } = 1f;

    public void Process(Span<float> samples)
    {
        float drive = Math.Max(1f, Drive);
        // Compensa el aumento de volumen para que no suene mucho más fuerte.
        float makeup = 1f / MathF.Tanh(drive * 0.5f + 0.0001f) * 0.6f;
        for (int i = 0; i < samples.Length; i++)
        {
            float x = samples[i];
            float y = MathF.Tanh(x * drive) * makeup;
            samples[i] = x * (1 - Mix) + y * Mix;
        }
    }
}

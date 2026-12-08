using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace ModuladorVoz.Core.Soundboard;

/// <summary>
/// Un sonido decodificado en memoria, ya convertido a mono y a la frecuencia
/// del motor, listo para reproducirse sin latencia al pulsar el botón.
/// </summary>
public sealed class CachedSound
{
    /// <summary>Límite de duración para no llenar la memoria con canciones largas.</summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(10);

    public CachedSound(string name, float[] samples, int sampleRate)
    {
        Name = name;
        Samples = samples;
        SampleRate = sampleRate;
    }

    public string Name { get; }
    public float[] Samples { get; }
    public int SampleRate { get; }
    public TimeSpan Duration => TimeSpan.FromSeconds((double)Samples.Length / SampleRate);

    /// <summary>
    /// Lee todo el audio de <paramref name="source"/>, lo mezcla a mono y lo
    /// remuestrea a <paramref name="targetSampleRate"/>.
    /// </summary>
    public static CachedSound FromSampleProvider(string name, ISampleProvider source, int targetSampleRate)
    {
        ISampleProvider mono = source.WaveFormat.Channels switch
        {
            1 => source,
            _ => new DownmixToMonoSampleProvider(source),
        };
        if (mono.WaveFormat.SampleRate != targetSampleRate)
            mono = new WdlResamplingSampleProvider(mono, targetSampleRate);

        long max = (long)(MaxDuration.TotalSeconds * targetSampleRate);
        var data = new List<float>(targetSampleRate * 4);
        var buffer = new float[targetSampleRate / 2];
        int read;
        while ((read = mono.Read(buffer)) > 0)
        {
            data.AddRange(buffer.AsSpan(0, read));
            if (data.Count >= max) break;
        }
        return new CachedSound(name, data.ToArray(), targetSampleRate);
    }
}

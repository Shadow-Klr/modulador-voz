using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace ModuladorVoz.Core;

/// <summary>
/// Adapta una fuente mono de 48 kHz al formato nativo de un dispositivo de
/// salida (su frecuencia y número de canales), para que Windows no tenga que
/// convertir nada y el modo compartido de WASAPI siempre lo acepte.
/// </summary>
public static class OutputAdapter
{
    public static ISampleProvider ToDeviceFormat(ISampleProvider monoSource, int sampleRate, int channels)
    {
        if (monoSource.WaveFormat.Channels != 1)
            throw new ArgumentException("Se esperaba una fuente mono.", nameof(monoSource));
        ISampleProvider s = monoSource;
        if (s.WaveFormat.SampleRate != sampleRate)
            s = new WdlResamplingSampleProvider(s, sampleRate);
        if (channels > 1)
            s = new MonoToMultiChannelSampleProvider(s, channels);
        return s;
    }
}

/// <summary>Copia una señal mono en todos los canales.</summary>
public sealed class MonoToMultiChannelSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _channels;
    private float[] _mono = [];

    public MonoToMultiChannelSampleProvider(ISampleProvider source, int channels)
    {
        if (source.WaveFormat.Channels != 1) throw new ArgumentException("La fuente debe ser mono.", nameof(source));
        _source = source;
        _channels = Math.Max(1, channels);
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, _channels);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        int frames = buffer.Length / _channels;
        if (_mono.Length < frames) _mono = new float[frames];
        int read = _source.Read(_mono.AsSpan(0, frames));
        for (int f = 0; f < read; f++)
        {
            float v = _mono[f];
            int b = f * _channels;
            for (int c = 0; c < _channels; c++) buffer[b + c] = v;
        }
        return read * _channels;
    }
}

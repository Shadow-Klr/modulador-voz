using NAudio.Wave;

namespace ModuladorVoz.Core;

/// <summary>Convierte audio de N canales a mono promediando los canales.</summary>
public sealed class DownmixToMonoSampleProvider : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly int _channels;
    private float[] _buffer = [];

    public DownmixToMonoSampleProvider(ISampleProvider source)
    {
        _source = source;
        _channels = source.WaveFormat.Channels;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, 1);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(Span<float> buffer)
    {
        int needed = buffer.Length * _channels;
        if (_buffer.Length < needed) _buffer = new float[needed];
        int read = _source.Read(_buffer.AsSpan(0, needed));
        int frames = read / _channels;
        float scale = 1f / _channels;
        for (int f = 0; f < frames; f++)
        {
            float sum = 0;
            int baseIdx = f * _channels;
            for (int c = 0; c < _channels; c++) sum += _buffer[baseIdx + c];
            buffer[f] = sum * scale;
        }
        return frames;
    }
}

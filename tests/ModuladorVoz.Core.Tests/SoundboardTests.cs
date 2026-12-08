using ModuladorVoz.Core.Soundboard;

namespace ModuladorVoz.Core.Tests;

public class SoundboardTests
{
    private static CachedSound Sound(int length, float value = 0.5f) =>
        new("test", Enumerable.Repeat(value, length).ToArray(), AudioPipeline.EngineSampleRate);

    [Fact]
    public void Mezcla_y_termina_el_sonido()
    {
        var mixer = new SoundMixer(AudioPipeline.EngineSampleRate);
        var s = Sound(100);
        CachedSound? finished = null;
        mixer.SoundFinished += x => finished = x;
        mixer.Play(s);
        mixer.Play(s, 0.5f);

        var buf = new float[60];
        Assert.Equal(60, mixer.Read(buf));
        Assert.All(buf, v => Assert.Equal(0.75f, v, 3));
        Assert.Null(finished);

        mixer.Read(buf);
        Assert.Equal(0.75f, buf[39], 3);
        Assert.Equal(0f, buf[40]);
        Assert.Same(s, finished);
        Assert.Equal(0, mixer.ActiveCount);
    }

    [Fact]
    public void Toggle_detiene_si_ya_suena()
    {
        var mixer = new SoundMixer(AudioPipeline.EngineSampleRate);
        var s = Sound(1000);
        Assert.True(mixer.Toggle(s));
        Assert.True(mixer.IsPlaying(s));
        Assert.False(mixer.Toggle(s));
        Assert.False(mixer.IsPlaying(s));
    }

    [Fact]
    public void Respeta_el_maximo_de_sonidos()
    {
        var mixer = new SoundMixer(AudioPipeline.EngineSampleRate) { MaxVoices = 2 };
        for (int i = 0; i < 5; i++) mixer.Play(Sound(1000));
        Assert.Equal(2, mixer.ActiveCount);
        mixer.StopAll();
        Assert.Equal(0, mixer.ActiveCount);
    }

    [Fact]
    public void CachedSound_convierte_a_mono_y_48k()
    {
        // 1 segundo estéreo a 44.1 kHz
        var stereo = new float[44100 * 2];
        for (int i = 0; i < stereo.Length; i++) stereo[i] = 0.25f;
        var provider = new FakeProvider(stereo, NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(44100, 2));
        var cached = CachedSound.FromSampleProvider("x", provider, 48000);
        Assert.Equal(48000, cached.SampleRate);
        Assert.InRange(cached.Samples.Length, 47500, 48500);
        Assert.InRange(cached.Samples[24000], 0.24f, 0.26f);
    }
}

internal sealed class FakeProvider(float[] data, NAudio.Wave.WaveFormat format) : NAudio.Wave.ISampleProvider
{
    private int _pos;
    public NAudio.Wave.WaveFormat WaveFormat { get; } = format;

    public int Read(Span<float> buffer)
    {
        int n = Math.Min(buffer.Length, data.Length - _pos);
        data.AsSpan(_pos, n).CopyTo(buffer);
        _pos += n;
        return n;
    }
}

using System.Runtime.InteropServices;
using ModuladorVoz.Core.Effects;
using ModuladorVoz.Core.Soundboard;
using NAudio.Wave;

namespace ModuladorVoz.Core.Tests;

public class PipelineTests
{
    [Fact]
    public void Lleva_la_voz_a_la_salida_y_al_monitor()
    {
        var input = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
        var pipe = new AudioPipeline(input) { MonitorActive = true, MonitorVoice = true };
        pipe.Processor.NoiseGateDb = -80;

        // 60 ms de un tono estéreo (el colchón guarda 20 ms antes de empezar a sonar)
        var frames = Signal.Sine(300, 44100, 2646, 0.5f);
        var interleaved = frames.SelectMany(x => new[] { x, x }).ToArray();
        pipe.AddInput(MemoryMarshal.AsBytes(interleaved.AsSpan()));

        var outBuf = new float[480];
        Assert.Equal(480, pipe.Read(outBuf));
        Assert.True(outBuf.Max(Math.Abs) > 0.3f);

        var mon = new float[480];
        pipe.Monitor.Read(mon);
        Assert.True(mon.Max(Math.Abs) > 0.3f);
    }

    [Fact]
    public void Silenciar_micro_deja_pasar_los_sonidos()
    {
        var pipe = new AudioPipeline(WaveFormat.CreateIeeeFloatWaveFormat(48000, 1)) { MicMuted = true };
        var loud = Signal.Sine(300, 48000, 4800, 0.5f);
        pipe.AddInput(MemoryMarshal.AsBytes(loud.AsSpan()));
        pipe.Sounds.Play(new CachedSound("s", Enumerable.Repeat(0.2f, 4800).ToArray(), 48000));

        var outBuf = new float[480];
        pipe.Read(outBuf);
        Assert.All(outBuf, v => Assert.Equal(0.2f, v, 3));
    }

    [Fact]
    public void Funciona_sin_microfono()
    {
        var pipe = new AudioPipeline(null);
        var outBuf = new float[256];
        Assert.Equal(256, pipe.Read(outBuf));
        Assert.All(outBuf, v => Assert.Equal(0f, v));
    }

    [Fact]
    public void Presets_se_guardan_y_cargan()
    {
        var path = Path.Combine(Path.GetTempPath(), $"presets-{Guid.NewGuid():N}.json");
        try
        {
            var store = new PresetStore(path);
            var mine = new VoicePreset("Mi voz", "⭐", new EffectSettings { PitchSemitones = 3.5, EchoMix = 0.2 });
            store.Save([BuiltInPresets.All[1], mine]);
            var loaded = store.Load();
            Assert.Single(loaded);
            Assert.Equal(mine, loaded[0]);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class OutputAdapterTests
{
    [Theory]
    [InlineData(48000, 2)]
    [InlineData(44100, 2)]
    [InlineData(48000, 6)]
    public void Adapta_al_formato_del_dispositivo(int rate, int channels)
    {
        var mono = new FakeProvider(Enumerable.Repeat(0.3f, 48000).ToArray(), WaveFormat.CreateIeeeFloatWaveFormat(48000, 1));
        var adapted = OutputAdapter.ToDeviceFormat(mono, rate, channels);
        Assert.Equal(rate, adapted.WaveFormat.SampleRate);
        Assert.Equal(channels, adapted.WaveFormat.Channels);
        var buf = new float[channels * 1000];
        int read = adapted.Read(buf);
        Assert.Equal(0, read % channels);
        Assert.True(read > 0);
        Assert.InRange(buf[read - 1], 0.28f, 0.32f);
    }
}

using ModuladorVoz.Core.Dsp;
using ModuladorVoz.Core.Effects;

namespace ModuladorVoz.Core.Tests;

public class DspTests
{
    private const int Rate = 48000;

    [Theory]
    [InlineData(0, 440)]
    [InlineData(12, 880)]
    [InlineData(-12, 220)]
    [InlineData(7, 659.3)]
    public void PitchShifter_cambia_la_frecuencia(double semitones, double expected)
    {
        var shifter = new PitchShifter(Rate) { Ratio = PitchShifter.SemitonesToRatio(semitones) };
        var signal = Signal.Sine(440, Rate, Rate * 2);
        shifter.Process(signal);
        // Ignora el primer medio segundo (llenado del búfer).
        double f = Signal.EstimateFrequency(signal.AsSpan(Rate / 2), Rate);
        Assert.InRange(f, expected * 0.95, expected * 1.05);
        // El volumen debe conservarse aproximadamente.
        Assert.InRange(signal.Skip(Rate / 2).Max(Math.Abs), 0.25f, 0.7f);
    }

    [Fact]
    public void Biquad_pasa_bajo_atenua_agudos()
    {
        var lp = Biquad.LowPass(Rate, 500);
        var high = Signal.Sine(5000, Rate, Rate);
        lp.Process(high);
        Assert.True(high.Skip(1000).Max(Math.Abs) < 0.05f);

        var lp2 = Biquad.LowPass(Rate, 500);
        var low = Signal.Sine(100, Rate, Rate);
        lp2.Process(low);
        Assert.True(low.Skip(1000).Max(Math.Abs) > 0.45f);
    }

    [Fact]
    public void Eco_repite_un_impulso_tras_el_retardo()
    {
        var echo = new Echo(Rate) { DelayMs = 100, Mix = 1f, Feedback = 0f };
        var buf = new float[Rate];
        buf[0] = 1f;
        echo.Process(buf);
        int delay = Rate / 10;
        Assert.True(buf[delay] > 0.9f);
        Assert.Equal(0f, buf[delay / 2]);
    }

    [Fact]
    public void Limitador_nunca_supera_1()
    {
        foreach (var x in new[] { -100f, -1.5f, -0.5f, 0f, 0.79f, 1f, 3f, 1000f })
            Assert.InRange(VoiceProcessor.SoftLimit(x), -1f, 1f);
        Assert.Equal(0.5f, VoiceProcessor.SoftLimit(0.5f));
    }

    public static TheoryData<string> PresetNames()
    {
        var d = new TheoryData<string>();
        foreach (var p in BuiltInPresets.All) d.Add(p.Name);
        return d;
    }

    [Theory]
    [MemberData(nameof(PresetNames))]
    public void Todos_los_presets_producen_audio_valido(string name)
    {
        var preset = BuiltInPresets.All.Single(p => p.Name == name);
        var proc = new VoiceProcessor(Rate) { Settings = preset.Settings, NoiseGateDb = -80 };
        var rnd = new Random(42);
        var signal = Signal.Sine(220, Rate, Rate * 2, 0.9f);
        for (int i = 0; i < signal.Length; i++) signal[i] += (float)(rnd.NextDouble() - 0.5) * 0.2f;

        // En bloques de 480 (10 ms), como en tiempo real.
        for (int off = 0; off < signal.Length; off += 480)
            proc.Process(signal.AsSpan(off, Math.Min(480, signal.Length - off)));

        Assert.All(signal, s => Assert.True(float.IsFinite(s) && Math.Abs(s) <= 1f));
        Assert.True(signal.Skip(Rate).Max(Math.Abs) > 0.05f, "el efecto no debe silenciar la voz");
    }

    [Fact]
    public void Puerta_de_ruido_silencia_ruido_bajo()
    {
        var gate = new NoiseGate(Rate) { ThresholdDb = -30 };
        var quiet = Signal.Sine(200, Rate, Rate, 0.001f);
        gate.Process(quiet);
        Assert.True(quiet.Skip(Rate / 2).Max(Math.Abs) < 0.0001f);
    }
}

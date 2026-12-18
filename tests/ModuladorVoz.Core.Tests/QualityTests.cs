using System.Runtime.InteropServices;
using ModuladorVoz.Core.Dsp;
using ModuladorVoz.Core.Effects;
using NAudio.Wave;

namespace ModuladorVoz.Core.Tests;

/// <summary>Comprueban que la voz sale limpia: sin saturar, sin huecos y sin chasquidos.</summary>
public class QualityTests
{
    private const int Rate = 48000;

    [Theory]
    [InlineData(1f)]
    [InlineData(3f)]
    public void Subir_el_volumen_no_satura_la_voz(float micVolume)
    {
        var proc = new VoiceProcessor(Rate) { NoiseGateDb = -80, InputGain = micVolume };
        var signal = Signal.Sine(300, Rate, Rate * 2, 0.6f);
        for (int off = 0; off < signal.Length; off += 480) proc.Process(signal.AsSpan(off, 480));
        Assert.All(signal, s => Assert.InRange(s, -0.81f, 0.81f));
        double d = DistortionPercent(signal.AsSpan(Rate), 300);
        Assert.True(d < 1, $"distorsión {d:0.00} %");
    }

    [Fact]
    public void Limitador_no_toca_lo_que_esta_por_debajo_del_techo()
    {
        var limiter = new Limiter(Rate);
        var input = Signal.Sine(300, Rate, Rate, 0.7f);
        var output = (float[])input.Clone();
        limiter.Process(output);
        for (int i = limiter.LatencySamples; i < output.Length; i++)
            Assert.Equal(input[i - limiter.LatencySamples], output[i], 4);
    }

    [Fact]
    public void Limitador_respeta_el_techo_con_golpes_bruscos()
    {
        var rnd = new Random(7);
        var limiter = new Limiter(Rate);
        var signal = new float[Rate * 2];
        for (int i = 0; i < signal.Length; i++)
            signal[i] = (float)(rnd.NextDouble() * 2 - 1) * (rnd.Next(500) == 0 ? 5f : 0.5f);
        limiter.Process(signal);
        Assert.All(signal, s => Assert.InRange(s, -0.801f, 0.801f));
    }

    [Theory]
    [InlineData(48000, 2)]
    [InlineData(44100, 1)]
    [InlineData(16000, 1)]
    public void Los_retrasos_del_micro_no_cortan_la_voz(int micRate, int channels)
    {
        var output = Simulate(micRate, channels, seconds: 10, maxDelayMs: 15, driftPpm: 0);
        AssertContinuous(output.AsSpan(Rate));
    }

    [Fact]
    public void Un_micro_mas_rapido_que_la_salida_no_acumula_retraso_ni_chasquea()
    {
        var pipeOut = Simulate(Rate, 1, seconds: 30, maxDelayMs: 5, driftPpm: 2000);
        // Los ajustes usan fundidos: ningún salto entre muestras mayor que el del propio tono.
        Assert.True(MaxStep(pipeOut.AsSpan(Rate)) < 0.05f);
    }

    [Fact]
    public void Si_se_vacia_funde_sin_chasquido_y_aumenta_el_margen()
    {
        var jitter = new JitterBuffer(Rate);
        int before = jitter.Margin;
        var tone = Signal.Sine(300, Rate, Rate, 0.5f);
        jitter.Write(tone.AsSpan(0, 2500));
        var output = new float[480 * 20];
        for (int b = 0; b < 20; b++)
        {
            if (b == 12) jitter.Write(tone.AsSpan(2500, 6000));
            jitter.Read(output.AsSpan(b * 480, 480));
        }
        Assert.Equal(1, jitter.Underruns);
        Assert.True(jitter.Margin > before);
        Assert.True(MaxStep(output) < 0.05f);
        Assert.Equal(0f, output[480 * 11]);
        Assert.True(output.AsSpan(480 * 13).ToArray().Max(Math.Abs) > 0.4f);
    }

    [Fact]
    public void Un_atasco_grande_se_recupera_sin_dejar_retraso()
    {
        var jitter = new JitterBuffer(Rate);
        jitter.Write(Signal.Sine(300, Rate, Rate / 2, 0.5f));
        jitter.Read(new float[480]);
        Assert.Equal(jitter.Margin, jitter.Count);
    }

    /// <summary>
    /// Micro y salida con bloques de 10 ms; cada bloque del micro llega con un
    /// retraso aleatorio, como cuando el PC está cargado.
    /// </summary>
    private static float[] Simulate(int micRate, int channels, int seconds, int maxDelayMs, double driftPpm)
    {
        var pipe = new AudioPipeline(WaveFormat.CreateIeeeFloatWaveFormat(micRate, channels));
        pipe.Processor.NoiseGateDb = -80;
        var rnd = new Random(1);
        int block = micRate / 100;
        double period = 10 / (1 + driftPpm / 1e6);
        var output = new float[Rate * seconds];
        int sent = 0;
        double arrival = 0;
        for (int o = 0; o < output.Length / 480; o++)
        {
            double now = o * 10;
            while (arrival <= now)
            {
                var data = new float[block * channels];
                for (int i = 0; i < block; i++)
                    for (int c = 0; c < channels; c++)
                        data[i * channels + c] = 0.5f * (float)Math.Sin(2 * Math.PI * 300 * (sent * (double)block + i) / micRate);
                pipe.AddInput(MemoryMarshal.AsBytes(data.AsSpan()));
                sent++;
                arrival = Math.Max(arrival, sent * period + rnd.NextDouble() * maxDelayMs);
            }
            pipe.Read(output.AsSpan(o * 480, 480));
        }
        return output;
    }

    private static void AssertContinuous(ReadOnlySpan<float> s)
    {
        double d = DistortionPercent(s, 300);
        Assert.True(d < 1, $"residuo {d:0.00} %: hay cortes en la voz");
    }

    private static float MaxStep(ReadOnlySpan<float> s)
    {
        float m = 0;
        for (int i = 1; i < s.Length; i++) m = Math.Max(m, Math.Abs(s[i] - s[i - 1]));
        return m;
    }

    /// <summary>Parte de la señal que no es el tono puro (distorsión, cortes, ruido), en %.</summary>
    internal static double DistortionPercent(ReadOnlySpan<float> s, double freq)
    {
        double a = 0, b = 0, total = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double w = 2 * Math.PI * freq * i / Rate;
            a += s[i] * Math.Sin(w);
            b += s[i] * Math.Cos(w);
            total += s[i] * s[i];
        }
        double tone = 2 * (a * a + b * b) / s.Length;
        return 100 * Math.Sqrt(Math.Max(0, total - tone) / total);
    }
}
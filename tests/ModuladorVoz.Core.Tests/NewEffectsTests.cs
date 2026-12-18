using ModuladorVoz.Core.Dsp;
using ModuladorVoz.Core.Effects;

namespace ModuladorVoz.Core.Tests;

public class SingingVoiceTests
{
    private const int Rate = 48000;

    [Theory]
    [InlineData(110, 0)]
    [InlineData(127, 0)]
    [InlineData(127, 12)]
    [InlineData(205, 12)]
    [InlineData(90, 12)]
    public void Afina_la_voz_a_una_nota_de_la_escala(double f0, double shift)
    {
        var voice = new SingingVoice(Rate) { ShiftSemitones = shift, FormantRatio = 1.2 };
        var s = Vowel(f0, Rate * 2);
        Run(voice, s);

        // Al principio de la nota aún no hay vibrato; se mide la media de varias ventanas.
        var notes = new List<double>();
        for (int at = Rate / 2; at + 4800 < s.Length; at += 2400)
            notes.Add(69 + 12 * Math.Log2(Pitch(s.AsSpan(at, 4800)) / 440));
        double note = notes.Average();
        double wanted = 69 + 12 * Math.Log2(f0 / 440) + shift;
        Assert.True(Math.Abs(note - wanted) <= 1.25, $"nota {note:0.00}, esperada cerca de {wanted:0.00}");
        Assert.True(Math.Abs(note - Math.Round(note)) < 0.12, $"nota {note:0.00} desafinada");
        Assert.Contains(((int)Math.Round(note)) % 12, new[] { 0, 2, 4, 5, 7, 9, 11 });
        Assert.True(notes.Max() - notes.Min() < 0.7, $"inestable: {notes.Min():0.00}..{notes.Max():0.00}");
    }

    [Fact]
    public void Conserva_el_volumen_y_no_deja_huecos()
    {
        var voice = new SingingVoice(Rate) { ShiftSemitones = 12, FormantRatio = 1.2 };
        var s = Vowel(130, Rate * 2);
        double before = Rms(s);
        Run(voice, s);
        double after = Rms(s.AsSpan(Rate / 2));
        Assert.True(after / before is > 0.4 and < 2.2, $"volumen x{after / before:0.00}");
        for (int at = Rate / 2; at + 960 < s.Length; at += 960)
            Assert.True(Rms(s.AsSpan(at, 960)) > after * 0.5, $"hueco en {at}");
    }

    [Fact]
    public void Sin_cambios_de_timbre_deja_pasar_las_consonantes()
    {
        var rnd = new Random(3);
        var s = Enumerable.Range(0, Rate).Select(_ => (float)(rnd.NextDouble() - 0.5) * 0.4f).ToArray();
        double before = Rms(s);
        Run(new SingingVoice(Rate), s);
        double after = Rms(s.AsSpan(Rate / 2));
        Assert.True(after / before is > 0.5 and < 1.5, $"volumen x{after / before:0.00}");
    }

    [Fact]
    public void Aguanta_cambios_bruscos_y_silencios()
    {
        var voice = new SingingVoice(Rate) { ShiftSemitones = 12, FormantRatio = 1.25 };
        var all = new List<float>();
        foreach (var f in new[] { 80.0, 300, 95, 500, 140 })
        {
            all.AddRange(Vowel(f, 7000));
            all.AddRange(new float[3000]);
        }
        var s = all.ToArray();
        Run(voice, s);
        Assert.All(s, v => Assert.True(float.IsFinite(v) && Math.Abs(v) < 3));
    }

    private static void Run(SingingVoice v, float[] s)
    {
        for (int i = 0; i < s.Length; i += 480) v.Process(s.AsSpan(i, Math.Min(480, s.Length - i)));
    }

    /// <summary>Vocal sencilla: armónicos con dos formantes.</summary>
    internal static float[] Vowel(double f0, int length)
    {
        var s = new float[length];
        for (int h = 1; h * f0 < 5000; h++)
        {
            double f = h * f0;
            double a = 0.15 / h + 0.5 * Math.Exp(-Math.Pow((f - 700) / 200, 2)) + 0.25 * Math.Exp(-Math.Pow((f - 1200) / 200, 2));
            for (int i = 0; i < length; i++) s[i] += (float)(a * Math.Sin(2 * Math.PI * f * i / Rate + h));
        }
        float peak = s.Max(Math.Abs);
        for (int i = 0; i < length; i++) s[i] *= 0.5f / peak;
        return s;
    }

    private static double Pitch(ReadOnlySpan<float> s)
    {
        double Corr(ReadOnlySpan<float> x, int lag)
        {
            double a = 0, b = 0, c = 0;
            for (int i = 0; i + 800 < x.Length; i++) { a += x[i] * x[i + lag]; b += x[i] * x[i]; c += x[i + lag] * x[i + lag]; }
            return a / Math.Sqrt(b * c + 1e-12);
        }
        var r = new double[800];
        double best = 0;
        for (int lag = 60; lag < 800; lag++) { r[lag] = Corr(s, lag); best = Math.Max(best, r[lag]); }
        for (int lag = 61; lag < 799; lag++)
            if (r[lag] > 0.9 * best && r[lag] >= r[lag - 1] && r[lag] >= r[lag + 1])
                return Rate / (lag + 0.5 * (r[lag - 1] - r[lag + 1]) / (r[lag - 1] - 2 * r[lag] + r[lag + 1]));
        return 0;
    }

    internal static double Rms(ReadOnlySpan<float> s)
    {
        double e = 0;
        foreach (var x in s) e += x * x;
        return Math.Sqrt(e / s.Length);
    }
}

public class TacticalRadioTests
{
    private const int Rate = 48000;

    [Fact]
    public void Clic_al_hablar_cola_al_terminar_y_silencio_despues()
    {
        var radio = new TacticalRadio(Rate) { Mix = 1 };
        var s = new float[Rate * 3];
        SingingVoiceTests.Vowel(130, Rate).CopyTo(s, Rate);
        for (int i = 0; i < s.Length; i += 480) radio.Process(s.AsSpan(i, 480));

        double Level(double from, double to) => SingingVoiceTests.Rms(s.AsSpan((int)(from * Rate), (int)((to - from) * Rate)));
        Assert.True(Level(0.5, 0.95) < 0.001, "en silencio no debe sonar nada");
        Assert.True(Level(1.2, 1.9) > 0.1, $"voz {Level(1.2, 1.9):0.000}");
        Assert.True(Level(2.36, 2.75) > 0.01, $"cola {Level(2.36, 2.75):0.000}");
        Assert.True(Level(2.85, 3) < 0.002, $"final {Level(2.85, 3):0.0000}");
    }

    [Fact]
    public void Iguala_voz_baja_y_voz_alta()
    {
        double Out(float level)
        {
            var radio = new TacticalRadio(Rate) { Mix = 1 };
            var s = SingingVoiceTests.Vowel(130, Rate).Select(x => x * level).ToArray();
            radio.Process(s);
            return SingingVoiceTests.Rms(s.AsSpan(Rate / 2));
        }
        double quiet = Out(0.25f), loud = Out(1.5f);
        Assert.True(loud / quiet < 2, $"x{loud / quiet:0.00}");
    }

    [Fact]
    public void El_ruido_de_fondo_no_mantiene_abierta_la_radio()
    {
        var rnd = new Random(5);
        var radio = new TacticalRadio(Rate) { Mix = 1 };
        var s = Enumerable.Range(0, Rate * 6).Select(_ => (float)(rnd.NextDouble() - 0.5) * 0.08f).ToArray();
        radio.Process(s);
        Assert.True(SingingVoiceTests.Rms(s.AsSpan(Rate * 5)) < 0.002);
    }
}
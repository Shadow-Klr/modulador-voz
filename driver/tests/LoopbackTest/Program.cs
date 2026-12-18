// Prueba de extremo a extremo con el driver instalado: reproduce un tono en el
// altavoz virtual y comprueba que llega limpio al micrófono virtual.

using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

const double ToneHz = 1000;
const string Marker = "ModuladorVoz";
var failures = new List<string>();
var summary = new List<string>();

using var enumerator = new MMDeviceEnumerator();
MMDevice? speaker = null, mic = null;
for (var i = 0; i < 60 && (speaker is null || mic is null); i++)
{
    if (i > 0) Thread.Sleep(500); // Windows tarda un poco en publicar los dispositivos
    speaker = Find(DataFlow.Render);
    mic = Find(DataFlow.Capture);
}

foreach (var d in enumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.All))
    Console.WriteLine($"{d.DataFlow,-8} {d.State,-10} {SafeName(d)}");

if (speaker is null || mic is null)
{
    Console.WriteLine($"::error title=Prueba de audio::No aparecen los dispositivos (altavoz={speaker is not null}, micrófono={mic is not null})");
    return 1;
}

summary.Add($"Altavoz: {speaker.FriendlyName}");
summary.Add($"Micrófono: {mic.FriendlyName} ({mic.AudioClient.MixFormat})");

Run("Silencio sin reproducir", () =>
{
    var s = Record(1.5, play: false);
    Check(s.Length > 0, "el micrófono no entrega datos");
    Check(Peak(s) < 0.001, $"hay sonido sin reproducir nada (pico {Peak(s):F4})");
});

Run("Tono de 1 kHz durante 10 s", () =>
{
    var s = Record(10, play: true);
    var start = Array.FindIndex(s, v => Math.Abs(v) > 0.05);
    Check(start >= 0, "el tono no llega al micrófono");
    if (start < 0) return;

    // Se descarta el arranque y el final; en medio no debe haber cortes.
    var body = s.AsSpan(start + 24000, Math.Max(0, s.Length - start - 48000)).ToArray();
    Check(body.Length > 48000 * 6, $"muy poco audio útil ({body.Length / 48000.0:F1} s)");
    var (amplitude, purity, jumps) = Analyze(body);
    summary.Add($"Tono: amplitud {amplitude:F3}, pureza {purity:P2}, cortes {jumps} en {body.Length / 48000.0:F1} s");
    Check(amplitude is > 0.4 and < 0.6, $"amplitud {amplitude:F3}, se esperaba 0,5");
    Check(purity > 0.99, $"el tono llega deformado (pureza {purity:P2})");
    Check(jumps == 0, $"{jumps} cortes de audio");
});

Run("Silenciar el micrófono en Windows", () =>
{
    mic.AudioEndpointVolume.Mute = true;
    try { Check(Peak(Record(2, play: true)) < 0.001, "con el micrófono silenciado se sigue oyendo"); }
    finally { mic.AudioEndpointVolume.Mute = false; }
});

Run("20 inicios y paradas", () =>
{
    var heard = 0;
    for (var i = 0; i < 20; i++)
        if (Peak(Record(0.6, play: true)) > 0.3) heard++;
    summary.Add($"Inicios con sonido: {heard}/20");
    Check(heard == 20, $"solo hubo sonido en {heard} de 20 inicios");
});

Console.WriteLine($"::notice title=Prueba de audio::{string.Join("%0A", summary)}");
if (failures.Count == 0) return 0;
Console.WriteLine($"::error title=Prueba de audio::{string.Join("%0A", failures)}");
return 1;

MMDevice? Find(DataFlow flow) => enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active)
    .FirstOrDefault(d => d.FriendlyName.Contains(Marker, StringComparison.OrdinalIgnoreCase));

static string SafeName(MMDevice d)
{
    try { return d.FriendlyName; } catch (Exception e) { return $"(sin nombre: {e.Message})"; }
}

void Run(string name, Action test)
{
    var before = failures.Count;
    try { test(); }
    catch (Exception e) { failures.Add($"{name}: {e.GetType().Name}: {e.Message}"); }
    var line = $"{(failures.Count == before ? "OK" : "FALLO")}: {name}";
    Console.WriteLine(line);
    summary.Add(line);
}

void Check(bool ok, string message)
{
    if (!ok) failures.Add(message);
}

// Graba el primer canal del micrófono, con o sin el tono sonando.
float[] Record(double seconds, bool play)
{
    var samples = new List<float>();
    Exception? error = null;
    using var capture = new WasapiCapture(mic, true, 50);
    var channels = capture.WaveFormat.Channels;
    if (capture.WaveFormat.BitsPerSample != 32 || capture.WaveFormat.SampleRate != 48000)
        throw new InvalidOperationException($"formato inesperado: {capture.WaveFormat}");

    using var stopped = new ManualResetEventSlim();
    capture.DataAvailable += (_, e) =>
    {
        for (var i = 0; i + 4 <= e.BytesRecorded; i += 4 * channels)
            samples.Add(BitConverter.ToSingle(e.Buffer, i));
    };
    capture.RecordingStopped += (_, e) => { error = e.Exception; stopped.Set(); };

    using var output = play ? new WasapiOut(speaker, AudioClientShareMode.Shared, true, 50) : null;
    output?.Init(new SignalGenerator(48000, 2) { Frequency = ToneHz, Gain = 0.5, Type = SignalGeneratorType.Sin });

    capture.StartRecording();
    output?.Play();
    Thread.Sleep(TimeSpan.FromSeconds(seconds));
    capture.StopRecording();
    if (!stopped.Wait(5000)) throw new TimeoutException("la grabación no se detiene");
    output?.Stop();
    if (error is not null) throw error;
    return samples.ToArray();
}

static double Peak(float[] s) => s.Length == 0 ? 0 : s.Max(v => Math.Abs((double)v));

// Correlación con el tono en bloques de 10 ms: un corte cambia fase o amplitud.
static (double amplitude, double purity, int jumps) Analyze(float[] s)
{
    const int block = 480;
    double toneEnergy = 0, totalEnergy = 0, amplitudeSum = 0;
    double? lastPhase = null;
    int jumps = 0, blocks = s.Length / block;
    for (var b = 0; b < blocks; b++)
    {
        double re = 0, im = 0, energy = 0;
        for (var i = 0; i < block; i++)
        {
            var v = s[b * block + i];
            var w = 2 * Math.PI * ToneHz * i / 48000; // 10 ciclos exactos por bloque
            re += v * Math.Cos(w);
            im += v * Math.Sin(w);
            energy += v * v;
        }
        var amp = 2 * Math.Sqrt(re * re + im * im) / block;
        var phase = Math.Atan2(im, re);
        if (lastPhase is { } last && (Math.Abs(Math.IEEERemainder(phase - last, 2 * Math.PI)) > 0.05 || amp < 0.4)) jumps++;
        lastPhase = phase;
        amplitudeSum += amp;
        toneEnergy += amp * amp / 2 * block;
        totalEnergy += energy;
    }
    return blocks == 0 ? (0, 0, 0) : (amplitudeSum / blocks, totalEnergy == 0 ? 0 : toneEnergy / totalEnergy, jumps);
}

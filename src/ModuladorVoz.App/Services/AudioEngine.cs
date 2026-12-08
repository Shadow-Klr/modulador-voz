using ModuladorVoz.Core;
using ModuladorVoz.Core.Effects;
using ModuladorVoz.Core.Soundboard;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace ModuladorVoz.App.Services;

/// <summary>
/// Conecta la <see cref="AudioPipeline"/> con los dispositivos reales:
/// captura del micrófono (WASAPI), salida al micrófono virtual y salida
/// opcional de monitor.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private WasapiRecorder? _capture;
    private WasapiPlayer? _output;
    private WasapiPlayer? _monitor;
    private AudioPipeline? _pipeline;
    private readonly List<MMDevice> _devices = [];

    public AudioEngine()
    {
        Processor = new VoiceProcessor(AudioPipeline.EngineSampleRate);
        Sounds = new SoundMixer(AudioPipeline.EngineSampleRate);
    }

    /// <summary>El procesador de voz vive más que cada sesión, así los ajustes se conservan.</summary>
    public VoiceProcessor Processor { get; }

    public SoundMixer Sounds { get; }

    public bool IsRunning => _output is not null;

    public AudioPipeline? Pipeline => _pipeline;

    /// <summary>Error de un dispositivo (desconectado, en uso exclusivo…). Se lanza en otro hilo.</summary>
    public event Action<string>? DeviceError;

    public void Start(string? inputId, string outputId, string? monitorId)
    {
        Stop();
        try
        {
            // Los MMDevice deben vivir mientras se usan: se liberan en Stop().
            var outDevice = Keep(DeviceService.Open(outputId))
                ?? throw new InvalidOperationException("No se encuentra el dispositivo de salida seleccionado.");

            var inDevice = Keep(DeviceService.Open(inputId));
            WaveFormat? inputFormat = null;
            if (inDevice is not null)
            {
                _capture = new WasapiRecorderBuilder()
                    .WithDevice(inDevice)
                    .WithSharedMode()
                    .WithEventSync()
                    .WithBufferLength(20)
                    .WithLowLatency(required: false)
                    .WithMmcssThreadPriority("Pro Audio")
                    .Build();
                inputFormat = _capture.WaveFormat;
            }

            _pipeline = new AudioPipeline(inputFormat, Processor, Sounds);

            if (_capture is not null)
            {
                var pipeline = _pipeline;
                byte[] silence = [];
                _capture.DataAvailable += (buffer, flags, _, _) =>
                {
                    if ((flags & AudioClientBufferFlags.Silent) != 0)
                    {
                        // Windows indica que el paquete es silencio: el contenido no es válido.
                        if (silence.Length < buffer.Length) silence = new byte[buffer.Length];
                        pipeline.AddInput(silence.AsSpan(0, buffer.Length));
                    }
                    else
                    {
                        pipeline.AddInput(buffer);
                    }
                };
                _capture.RecordingStopped += (_, e) =>
                {
                    if (e.Exception is not null) DeviceError?.Invoke("El micrófono se ha detenido: " + e.Exception.Message);
                };
            }

            _output = CreateOutput(outDevice, _pipeline, latencyMs: 30);

            var monDevice = Keep(DeviceService.Open(monitorId));
            if (monDevice is not null && monDevice.ID != outDevice.ID)
            {
                _pipeline.MonitorActive = true;
                _monitor = CreateOutput(monDevice, _pipeline.Monitor, latencyMs: 40);
            }

            _capture?.StartRecording();
            _output.Play();
            _monitor?.Play();
        }
        catch
        {
            Stop();
            throw;
        }
    }

    public void Stop()
    {
        SafeDispose(ref _capture, c => c.StopRecording());
        SafeDispose(ref _output, o => o.Stop());
        SafeDispose(ref _monitor, o => o.Stop());
        _pipeline = null;
        foreach (var d in _devices)
        {
            try { d.Dispose(); } catch { /* ignorar */ }
        }
        _devices.Clear();
    }

    private MMDevice? Keep(MMDevice? device)
    {
        if (device is not null) _devices.Add(device);
        return device;
    }

    public void Dispose() => Stop();

    private WasapiPlayer CreateOutput(MMDevice device, ISampleProvider monoSource, int latencyMs)
    {
        // Se adapta al formato nativo del dispositivo para evitar conversiones de Windows.
        WaveFormat mix;
        using (var client = device.CreateAudioClient()) mix = client.MixFormat;
        var adapted = OutputAdapter.ToDeviceFormat(monoSource, mix.SampleRate, mix.Channels);
        var output = new WasapiPlayerBuilder()
            .WithDevice(device)
            .WithSharedMode()
            .WithEventSync()
            .WithLatency(latencyMs)
            .WithLowLatency(required: false)
            .WithMmcssThreadPriority("Pro Audio")
            .Build();
        output.PlaybackStopped += (_, e) =>
        {
            if (e.Exception is not null) DeviceError?.Invoke($"La salida «{SafeName(device)}» se ha detenido: {e.Exception.Message}");
        };
        output.Init(adapted.ToWaveProvider());
        return output;
    }

    private static string SafeName(MMDevice d)
    {
        try { return d.FriendlyName; } catch { return "?"; }
    }

    private static void SafeDispose<T>(ref T? item, Action<T> stop) where T : class, IDisposable
    {
        var x = item;
        item = null;
        if (x is null) return;
        try { stop(x); } catch { /* ya detenido */ }
        try { x.Dispose(); } catch { /* ignorar */ }
    }
}

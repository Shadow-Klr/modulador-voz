using System.Runtime.InteropServices;
using ModuladorVoz.Core.Effects;
using ModuladorVoz.Core.Soundboard;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace ModuladorVoz.Core;

/// <summary>
/// Une todo el flujo de audio, sin depender de ninguna API de Windows:
/// <code>
/// micrófono ─► mono ─► remuestreo ─► efectos ─┬─► + sonidos ─► salida principal (micrófono virtual)
///                                             └─► monitor (tus auriculares, opcional)
/// </code>
/// La salida principal es la que "tira" del audio (<see cref="Read"/>); el
/// monitor recibe una copia en un búfer aparte.
/// </summary>
public sealed class AudioPipeline : ISampleProvider
{
    /// <summary>Frecuencia de trabajo interna.</summary>
    public const int EngineSampleRate = 48000;

    /// <summary>Latencia máxima que se permite acumular en el búfer del micro antes de descartar audio.</summary>
    private static readonly TimeSpan MaxInputBacklog = TimeSpan.FromMilliseconds(80);

    private readonly BufferedWaveProvider? _input;
    private readonly ISampleProvider? _voiceSource;
    private readonly BufferedWaveProvider _monitorBuffer;
    private float[] _voice = [];
    private float[] _sounds = [];
    private float[] _monitor = [];

    /// <param name="inputFormat">Formato del micrófono, o null si no hay micrófono (solo soundboard).</param>
    public AudioPipeline(WaveFormat? inputFormat, VoiceProcessor? processor = null, SoundMixer? mixer = null)
    {
        Processor = processor ?? new VoiceProcessor(EngineSampleRate);
        Sounds = mixer ?? new SoundMixer(EngineSampleRate);
        if (Processor.SampleRate != EngineSampleRate || Sounds.WaveFormat.SampleRate != EngineSampleRate)
            throw new ArgumentException("El procesador y el mezclador deben trabajar a 48 kHz.");

        if (inputFormat is not null)
        {
            InputFormat = Normalize(inputFormat);
            _input = new BufferedWaveProvider(InputFormat, TimeSpan.FromSeconds(1))
            {
                DiscardOnBufferOverflow = true,
                ReadFully = true,
            };
            ISampleProvider s = _input.ToSampleProvider();
            if (s.WaveFormat.Channels > 1) s = new DownmixToMonoSampleProvider(s);
            if (s.WaveFormat.SampleRate != EngineSampleRate) s = new WdlResamplingSampleProvider(s, EngineSampleRate);
            _voiceSource = s;
        }

        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(EngineSampleRate, 1);
        _monitorBuffer = new BufferedWaveProvider(WaveFormat, TimeSpan.FromMilliseconds(500))
        {
            DiscardOnBufferOverflow = true,
            ReadFully = true,
        };
        Monitor = new MonitorSource(this);
    }

    public WaveFormat WaveFormat { get; }
    public WaveFormat? InputFormat { get; }
    public VoiceProcessor Processor { get; }
    public SoundMixer Sounds { get; }

    /// <summary>Fuente para los auriculares de monitorización (mono, 48 kHz).</summary>
    public ISampleProvider Monitor { get; }

    /// <summary>Silencia el micrófono (los sonidos siguen saliendo).</summary>
    public bool MicMuted { get; set; }

    /// <summary>Enviar tu propia voz (con efectos) a los auriculares.</summary>
    public bool MonitorVoice { get; set; }

    /// <summary>Enviar los sonidos del soundboard a los auriculares.</summary>
    public bool MonitorSounds { get; set; } = true;

    /// <summary>Si es falso, no se copia nada al monitor (no hay auriculares configurados).</summary>
    public bool MonitorActive { get; set; }

    /// <summary>Volumen del monitor (lineal).</summary>
    public float MonitorVolume { get; set; } = 1f;

    /// <summary>Pico de la voz procesada en el último bloque (0..1), para el medidor.</summary>
    public float VoicePeak { get; private set; }

    /// <summary>Pico de la salida final en el último bloque (0..1).</summary>
    public float OutputPeak { get; private set; }

    /// <summary>Llamar desde el evento DataAvailable de la captura.</summary>
    public void AddInput(ReadOnlySpan<byte> data)
    {
        _input?.AddSamples(data);
    }

    public int Read(Span<float> buffer)
    {
        int n = buffer.Length;
        EnsureCapacity(ref _voice, n);
        EnsureCapacity(ref _sounds, n);
        var voice = _voice.AsSpan(0, n);
        var sounds = _sounds.AsSpan(0, n);

        // Voz
        if (_voiceSource is not null && _input is not null)
        {
            TrimInputBacklog();
            int got = _voiceSource.Read(voice);
            if (got < n) voice[got..].Clear();
            Processor.Process(voice);
            if (MicMuted) voice.Clear();
        }
        else
        {
            voice.Clear();
        }
        VoicePeak = Peak(voice);

        // Sonidos
        Sounds.Read(sounds);

        // Salida principal
        for (int i = 0; i < n; i++)
            buffer[i] = VoiceProcessor.SoftLimit(voice[i] + sounds[i]);
        OutputPeak = Peak(buffer);

        // Copia para el monitor
        if (MonitorActive)
        {
            EnsureCapacity(ref _monitor, n);
            var mon = _monitor.AsSpan(0, n);
            float gv = MonitorVoice ? MonitorVolume : 0f;
            float gs = MonitorSounds ? MonitorVolume : 0f;
            for (int i = 0; i < n; i++)
                mon[i] = VoiceProcessor.SoftLimit(voice[i] * gv + sounds[i] * gs);
            if (_monitorBuffer.BufferedDuration > TimeSpan.FromMilliseconds(150))
                _monitorBuffer.ClearBuffer();
            _monitorBuffer.AddSamples(MemoryMarshal.AsBytes((ReadOnlySpan<float>)mon));
        }
        return n;
    }

    private void TrimInputBacklog()
    {
        // Si la salida va algo más lenta que el micro, el búfer crece y con él
        // la latencia. Descartamos lo antiguo para mantener la voz "en directo".
        var input = _input!;
        if (input.BufferedDuration <= MaxInputBacklog) return;
        int keep = input.WaveFormat.ConvertLatencyToByteSize(30);
        int discard = input.BufferedBytes - keep;
        discard -= discard % input.WaveFormat.BlockAlign;
        if (discard <= 0) return;
        var tmp = System.Buffers.ArrayPool<byte>.Shared.Rent(discard);
        input.Read(tmp.AsSpan(0, discard));
        System.Buffers.ArrayPool<byte>.Shared.Return(tmp);
    }

    private static WaveFormat Normalize(WaveFormat f)
    {
        // WASAPI suele entregar WAVE_FORMAT_EXTENSIBLE; lo tratamos como float o PCM simple.
        if (f.Encoding == WaveFormatEncoding.Extensible)
        {
            return f.BitsPerSample == 32
                ? WaveFormat.CreateIeeeFloatWaveFormat(f.SampleRate, f.Channels)
                : new WaveFormat(f.SampleRate, f.BitsPerSample, f.Channels);
        }
        return f;
    }

    private static void EnsureCapacity(ref float[] arr, int n)
    {
        if (arr.Length < n) arr = new float[n];
    }

    private static float Peak(ReadOnlySpan<float> s)
    {
        float p = 0;
        foreach (var x in s) p = MathF.Max(p, MathF.Abs(x));
        return MathF.Min(p, 1f);
    }

    private sealed class MonitorSource(AudioPipeline owner) : ISampleProvider
    {
        private readonly ISampleProvider _src = owner._monitorBuffer.ToSampleProvider();
        public WaveFormat WaveFormat => owner.WaveFormat;
        public int Read(Span<float> buffer) => _src.Read(buffer);
    }
}

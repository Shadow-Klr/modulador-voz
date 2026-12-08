using NAudio.Wave;

namespace ModuladorVoz.Core.Soundboard;

/// <summary>
/// Mezcla en tiempo real los sonidos del soundboard que se están reproduciendo.
/// Siempre devuelve el número de muestras pedido (silencio si no suena nada),
/// para poder sumarlo directamente a la voz.
/// </summary>
public sealed class SoundMixer : ISampleProvider
{
    private readonly object _lock = new();
    private readonly List<Voice> _voices = [];

    public SoundMixer(int sampleRate)
    {
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
    }

    public WaveFormat WaveFormat { get; }

    /// <summary>Volumen general de los sonidos (lineal, 0..2).</summary>
    public float Volume { get; set; } = 1f;

    /// <summary>Cuántos sonidos pueden sonar a la vez como máximo.</summary>
    public int MaxVoices { get; set; } = 16;

    /// <summary>Se lanza (desde el hilo de audio) cuando un sonido termina o se detiene.</summary>
    public event Action<CachedSound>? SoundFinished;

    public bool IsPlaying(CachedSound sound)
    {
        lock (_lock) return _voices.Exists(v => v.Sound == sound);
    }

    public int ActiveCount
    {
        get { lock (_lock) return _voices.Count; }
    }

    public void Play(CachedSound sound, float volume = 1f)
    {
        if (sound.SampleRate != WaveFormat.SampleRate)
            throw new ArgumentException("El sonido no está a la frecuencia del mezclador.", nameof(sound));
        CachedSound? dropped = null;
        lock (_lock)
        {
            if (_voices.Count >= MaxVoices)
            {
                dropped = _voices[0].Sound;
                _voices.RemoveAt(0);
            }
            _voices.Add(new Voice(sound, volume));
        }
        if (dropped is not null) SoundFinished?.Invoke(dropped);
    }

    /// <summary>Si el sonido está sonando lo detiene; si no, lo reproduce.</summary>
    public bool Toggle(CachedSound sound, float volume = 1f)
    {
        if (Stop(sound)) return false;
        Play(sound, volume);
        return true;
    }

    public bool Stop(CachedSound sound)
    {
        int removed;
        lock (_lock) removed = _voices.RemoveAll(v => v.Sound == sound);
        if (removed > 0) SoundFinished?.Invoke(sound);
        return removed > 0;
    }

    public void StopAll()
    {
        List<Voice> old;
        lock (_lock)
        {
            old = [.. _voices];
            _voices.Clear();
        }
        foreach (var v in old) SoundFinished?.Invoke(v.Sound);
    }

    public int Read(Span<float> buffer)
    {
        buffer.Clear();
        List<CachedSound>? finished = null;
        float master = Volume;
        lock (_lock)
        {
            for (int v = _voices.Count - 1; v >= 0; v--)
            {
                var voice = _voices[v];
                var src = voice.Sound.Samples;
                int n = Math.Min(buffer.Length, src.Length - voice.Position);
                float g = voice.Volume * master;
                for (int i = 0; i < n; i++)
                    buffer[i] += src[voice.Position + i] * g;
                voice.Position += n;
                if (voice.Position >= src.Length)
                {
                    _voices.RemoveAt(v);
                    (finished ??= []).Add(voice.Sound);
                }
            }
        }
        if (finished is not null)
            foreach (var s in finished) SoundFinished?.Invoke(s);
        return buffer.Length;
    }

    private sealed class Voice(CachedSound sound, float volume)
    {
        public CachedSound Sound { get; } = sound;
        public float Volume { get; } = volume;
        public int Position;
    }
}

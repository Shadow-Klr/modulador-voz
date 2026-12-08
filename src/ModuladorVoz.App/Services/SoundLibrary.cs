using System.Collections.Concurrent;
using ModuladorVoz.Core;
using ModuladorVoz.Core.Soundboard;
using NAudio.Vorbis;
using NAudio.Wave;

namespace ModuladorVoz.App.Services;

/// <summary>Carga y guarda en caché los sonidos de la carpeta del soundboard.</summary>
public sealed class SoundLibrary
{
    public static readonly string[] Extensions = [".mp3", ".wav", ".ogg"];

    private readonly ConcurrentDictionary<string, Task<CachedSound>> _cache = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<string> ListFiles(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return [];
        try
        {
            return Directory.EnumerateFiles(folder)
                .Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                .OrderBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            AppPaths.Log("No se pudo leer la carpeta de sonidos: " + ex.Message);
            return [];
        }
    }

    /// <summary>Devuelve el sonido decodificado (lo decodifica la primera vez, en segundo plano).</summary>
    public Task<CachedSound> GetAsync(string path) =>
        _cache.GetOrAdd(path, p => Task.Run(() => Decode(p)));

    public void Clear() => _cache.Clear();

    /// <summary>Precarga varios sonidos para que suenen al instante.</summary>
    public async Task PreloadAsync(IEnumerable<string> paths, CancellationToken ct)
    {
        foreach (var p in paths)
        {
            if (ct.IsCancellationRequested) return;
            try { await GetAsync(p).ConfigureAwait(false); }
            catch (Exception ex) { AppPaths.Log($"No se pudo cargar «{p}»: {ex.Message}"); _cache.TryRemove(p, out _); }
        }
    }

    private static CachedSound Decode(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
        {
            using var vorbis = new VorbisWaveReader(path);
            return CachedSound.FromSampleProvider(name, vorbis, AudioPipeline.EngineSampleRate);
        }
        using var reader = new AudioFileReader(path);
        return CachedSound.FromSampleProvider(name, reader, AudioPipeline.EngineSampleRate);
    }
}

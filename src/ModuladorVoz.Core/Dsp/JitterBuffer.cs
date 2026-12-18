namespace ModuladorVoz.Core.Dsp;

/// <summary>
/// Colchón entre el micrófono y la salida. Los dos dispositivos entregan y
/// piden audio a su ritmo, y con el PC ocupado (un juego, por ejemplo) los
/// bloques llegan tarde. Sin margen, cada retraso deja un hueco en la voz.
/// <list type="bullet">
/// <item>No empieza a sonar hasta tener un pequeño margen guardado.</item>
/// <item>Si aun así se vacía, funde a silencio sin chasquido y aumenta el margen.</item>
/// <item>Si se acumula retraso de más, lo quita con un fundido cruzado.</item>
/// </list>
/// Solo debe usarse desde un hilo (el de salida).
/// </summary>
public sealed class JitterBuffer
{
    private readonly int _fade, _marginStep, _maxMargin, _tolerance, _hardLimit, _checkInterval;
    private float[] _data;
    private int _start, _count;
    private bool _playing;
    private float _last;
    private int _fadeInLeft;
    private int _minCount = int.MaxValue;
    private int _sinceCheck;

    public JitterBuffer(int sampleRate)
    {
        int ms = sampleRate / 1000;
        _fade = 5 * ms;
        Margin = 20 * ms;
        _marginStep = 10 * ms;
        _maxMargin = 60 * ms;
        _tolerance = 10 * ms;
        _hardLimit = 200 * ms;
        _checkInterval = sampleRate;
        _data = new float[sampleRate];
    }

    /// <summary>Margen actual, en muestras.</summary>
    public int Margin { get; private set; }

    /// <summary>Muestras guardadas.</summary>
    public int Count => _count;

    /// <summary>Veces que se ha vaciado mientras sonaba.</summary>
    public int Underruns { get; private set; }

    public void Write(ReadOnlySpan<float> samples)
    {
        if (_start + _count + samples.Length > _data.Length)
        {
            var target = _count + samples.Length > _data.Length
                ? new float[Math.Max(_data.Length * 2, _count + samples.Length)]
                : _data;
            Array.Copy(_data, _start, target, 0, _count);
            _data = target;
            _start = 0;
        }
        samples.CopyTo(_data.AsSpan(_start + _count));
        _count += samples.Length;
    }

    /// <summary>Rellena siempre todo <paramref name="output"/>.</summary>
    public void Read(Span<float> output)
    {
        int n = output.Length;
        if (n == 0) return;

        if (!_playing)
        {
            if (_count < n + Margin)
            {
                FadeToSilence(output);
                return;
            }
            _playing = true;
            _fadeInLeft = _fade;
            _minCount = int.MaxValue;
            _sinceCheck = 0;
        }

        if (_count < n)
        {
            int got = _count;
            Take(output[..got]);
            FadeToSilence(output[got..]);
            _playing = false;
            Underruns++;
            Margin = Math.Min(Margin + _marginStep, _maxMargin);
            return;
        }

        int excess = ExcessToDrop(n);
        if (excess > 0) TakeSkipping(output, excess);
        else Take(output);

        _minCount = Math.Min(_minCount, _count);
        _sinceCheck += n;
    }

    /// <summary>Cuánto sobra: lo que no ha hecho falta en ningún momento del último segundo.</summary>
    private int ExcessToDrop(int n)
    {
        int excess = 0;
        if (_count - n > _hardLimit + Margin)
            excess = _count - n - Margin;
        else if (_sinceCheck >= _checkInterval && _minCount > Margin + _tolerance)
            excess = Math.Min(_minCount - Margin, _count - n);

        if (_sinceCheck >= _checkInterval || excess > 0)
        {
            _sinceCheck = 0;
            _minCount = int.MaxValue;
        }
        return excess;
    }

    private void TakeSkipping(Span<float> output, int skip)
    {
        int n = output.Length;
        int fade = Math.Min(_fade, n);
        var old = _data.AsSpan(_start, fade);
        var fresh = _data.AsSpan(_start + skip, n);
        for (int i = 0; i < n; i++)
        {
            float t = i < fade ? (i + 1f) / fade : 1f;
            output[i] = t < 1f ? old[i] * (1 - t) + fresh[i] * t : fresh[i];
        }
        Advance(skip + n);
        _last = output[n - 1];
    }

    private void Take(Span<float> output)
    {
        if (output.Length == 0) return;
        _data.AsSpan(_start, output.Length).CopyTo(output);
        Advance(output.Length);
        for (int i = 0; i < output.Length && _fadeInLeft > 0; i++, _fadeInLeft--)
            output[i] *= 1f - (float)_fadeInLeft / _fade;
        _last = output[^1];
    }

    private void FadeToSilence(Span<float> output)
    {
        float step = 1f / _fade;
        for (int i = 0; i < output.Length; i++)
        {
            _last = MathF.Abs(_last) <= step ? 0f : _last - MathF.CopySign(step, _last);
            output[i] = _last;
        }
    }

    private void Advance(int n)
    {
        _start += n;
        _count -= n;
        if (_count == 0) _start = 0;
    }
}
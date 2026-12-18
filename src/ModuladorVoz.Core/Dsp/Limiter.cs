namespace ModuladorVoz.Core.Dsp;

/// <summary>
/// Limitador con anticipación: cuando la señal va a superar el techo baja el
/// volumen poco a poco, en lugar de recortar la onda (que es lo que suena a
/// "saturado"). Por debajo del techo no modifica nada.
/// <para>Latencia: 3 ms.</para>
/// </summary>
public sealed class Limiter
{
    private readonly float _ceiling;
    private readonly float _release;
    private readonly float[] _delay;
    private readonly float[] _targets;
    private int _pos;
    private float _held = 1f;
    private float _sum;

    public Limiter(int sampleRate, float ceiling = 0.8f)
    {
        _ceiling = ceiling;
        LatencySamples = Math.Max(1, sampleRate * 3 / 1000);
        _release = 1 - MathF.Exp(-1f / (sampleRate * 0.2f));
        _delay = new float[LatencySamples];
        _targets = new float[LatencySamples];
        Array.Fill(_targets, 1f);
        _minQueue = new (float, long)[LatencySamples + 1];
        _sum = LatencySamples;
    }

    /// <summary>Latencia que añade, en muestras.</summary>
    public int LatencySamples { get; }

    // Cola monótona: mínimo de la ganancia necesaria en la ventana de anticipación.
    private readonly (float Gain, long Index)[] _minQueue;
    private int _head, _count;
    private long _index;

    public void Process(Span<float> samples)
    {
        int window = LatencySamples;
        for (int i = 0; i < samples.Length; i++)
        {
            float x = samples[i];
            float a = MathF.Abs(x);
            float needed = a > _ceiling ? _ceiling / a : 1f;

            // Ganancia mínima que hace falta en las últimas window + 1 muestras.
            if (_count > 0 && _minQueue[_head].Index < _index - window)
            {
                _head = (_head + 1) % _minQueue.Length;
                _count--;
            }
            while (_count > 0 && _minQueue[(_head + _count - 1) % _minQueue.Length].Gain >= needed) _count--;
            _minQueue[(_head + _count) % _minQueue.Length] = (needed, _index++);
            _count++;
            float min = _minQueue[_head].Gain;

            // Baja al momento, se recupera despacio…
            _held = min < _held ? min : _held + _release * (min - _held);
            // …y la media móvil convierte la bajada en una rampa que termina
            // justo cuando el pico sale de la línea de retardo.
            _sum += _held - _targets[_pos];
            _targets[_pos] = _held;
            float gain = _sum / window;

            samples[i] = _delay[_pos] * gain;
            _delay[_pos] = x;
            if (++_pos == window)
            {
                _pos = 0;
                // Se recalcula la suma para no acumular error de redondeo.
                _sum = 0;
                foreach (var t in _targets) _sum += t;
            }
        }
    }
}
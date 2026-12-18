namespace ModuladorVoz.Core.Dsp;

/// <summary>
/// Radio táctica: la voz suena como por un intercomunicador de pulsar para
/// hablar. Banda estrecha, compresión fuerte, algo de saturación y estática,
/// con un clic al empezar a hablar y una cola de ruido al terminar.
/// Todo se genera aquí; no usa grabaciones.
/// </summary>
public sealed class TacticalRadio
{
    private readonly Biquad _high = new(), _high2 = new(), _low = new(), _low2 = new();
    private readonly Biquad _noiseHigh = new(), _noiseLow = new();
    private readonly float _envAttack, _envRelease, _levelAttack, _levelRelease, _fade;
    private readonly int _hold, _clickLength, _tailLength, _floorWindow;
    private float _env, _level, _gate;
    private float _floor, _windowMin = float.MaxValue;
    private int _windowPos, _holdLeft, _clickLeft, _tailLeft;
    private bool _open;
    private uint _seed = 0x9E3779B9;

    public TacticalRadio(int sampleRate)
    {
        _high.SetHighPass(sampleRate, 380); _high2.SetHighPass(sampleRate, 380);
        _low.SetLowPass(sampleRate, 3200); _low2.SetLowPass(sampleRate, 3200);
        _noiseHigh.SetHighPass(sampleRate, 900); _noiseLow.SetLowPass(sampleRate, 4000);
        _envAttack = Coefficient(sampleRate, 0.003f);
        _envRelease = Coefficient(sampleRate, 0.06f);
        _levelAttack = Coefficient(sampleRate, 0.004f);
        _levelRelease = Coefficient(sampleRate, 0.12f);
        _fade = Coefficient(sampleRate, 0.002f);
        _hold = sampleRate * 35 / 100;
        _clickLength = sampleRate * 30 / 1000;
        _tailLength = sampleRate * 110 / 1000;
        _floorWindow = sampleRate * 2;
    }

    /// <summary>Cantidad de efecto 0..1.</summary>
    public float Mix { get; set; }

    public void Reset()
    {
        _high.Reset(); _high2.Reset(); _low.Reset(); _low2.Reset();
        _noiseHigh.Reset(); _noiseLow.Reset();
        _env = _level = _gate = _floor = 0;
        _windowMin = float.MaxValue;
        _windowPos = _holdLeft = _clickLeft = _tailLeft = 0;
        _open = false;
    }

    public void Process(Span<float> samples)
    {
        float mix = Mix;
        for (int i = 0; i < samples.Length; i++)
        {
            float dry = samples[i];
            UpdateKey(MathF.Abs(dry));

            float voice = _low2.Process(_low.Process(_high2.Process(_high.Process(dry))));
            float a = MathF.Abs(voice);
            _level += (a > _level ? _levelAttack : _levelRelease) * (a - _level);
            // Compresión: susurros y gritos acaban casi al mismo volumen.
            float gain = Math.Min(8f, 0.3f / MathF.Max(_level, 0.01f));
            voice = 0.55f * MathF.Tanh(2.2f * voice * gain);

            _gate += _fade * ((_open ? 1f : 0f) - _gate);
            float noise = _noiseLow.Process(_noiseHigh.Process(NextNoise()));
            float noiseLevel = 0.03f * _gate;
            if (_clickLeft > 0) noiseLevel += 0.45f * Squared((float)_clickLeft-- / _clickLength);
            if (_tailLeft > 0) noiseLevel += 0.28f * MathF.Min(1f, 4f * _tailLeft-- / _tailLength);

            samples[i] = dry * (1 - mix) + (voice * _gate + noise * noiseLevel) * mix;
        }
    }

    /// <summary>Decide si "se está pulsando el botón", adaptándose al ruido de fondo.</summary>
    private void UpdateKey(float a)
    {
        _env += (a > _env ? _envAttack : _envRelease) * (a - _env);

        // El ruido de fondo es el nivel más bajo de los últimos segundos.
        _windowMin = MathF.Min(_windowMin, _env);
        if (++_windowPos >= _floorWindow)
        {
            _floor = _windowMin;
            _windowMin = float.MaxValue;
            _windowPos = 0;
        }
        float threshold = Math.Clamp(_floor * 2.5f, 0.015f, 0.08f);

        if (_env > threshold)
        {
            _holdLeft = _hold;
            if (!_open)
            {
                _open = true;
                _clickLeft = _clickLength;
                _tailLeft = 0;
            }
        }
        else if (_open && --_holdLeft <= 0)
        {
            _open = false;
            _tailLeft = _tailLength;
        }
    }

    private float NextNoise()
    {
        _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5;
        return _seed / (float)uint.MaxValue * 2 - 1;
    }

    private static float Squared(float x) => x * x;

    private static float Coefficient(int sampleRate, float seconds) => 1 - MathF.Exp(-1 / (sampleRate * seconds));
}
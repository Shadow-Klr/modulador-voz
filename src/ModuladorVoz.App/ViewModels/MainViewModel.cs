using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ModuladorVoz.App.Models;
using ModuladorVoz.App.Services;
using ModuladorVoz.Core.Effects;
using ModuladorVoz.Core.Soundboard;

namespace ModuladorVoz.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    public static readonly AudioDevice NoDevice = new("", "(ninguno)", false);

    private readonly AudioEngine _engine = new();
    private readonly SoundLibrary _library = new();
    private readonly PresetStore _presetStore = new(AppPaths.PresetsFile);
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _meterTimer;
    private readonly DispatcherTimer? _saveTimer;
    private bool _refreshingDevices;
    private GlobalHotkeyService? _hotkeys;
    private CancellationTokenSource? _preloadCts;
    private bool _loadingSliders;

    /// <summary>Función que abre el diálogo para capturar un atajo (la pone la ventana).</summary>
    public Func<string, HotkeyDialogResult>? CaptureHotkey { get; set; }

    public MainViewModel()
    {
        _settings = SettingsStore.Load();

        foreach (var p in BuiltInPresets.All) Presets.Add(new PresetViewModel(p));
        foreach (var p in _presetStore.Load()) Presets.Add(new PresetViewModel(p));

        GeneralHotkeys.Add(new HotkeyBindingViewModel(nameof(AppSettings.StopAllHotkey), "Detener todos los sonidos", () => StopAllSounds()));
        GeneralHotkeys.Add(new HotkeyBindingViewModel(nameof(AppSettings.ToggleEffectsHotkey), "Activar/desactivar efectos", () => EffectsEnabled = !EffectsEnabled));
        GeneralHotkeys.Add(new HotkeyBindingViewModel(nameof(AppSettings.ToggleMuteHotkey), "Silenciar/activar micrófono", () => MicMuted = !MicMuted));
        GeneralHotkeys[0].Hotkey = Hotkey.Deserialize(_settings.StopAllHotkey);
        GeneralHotkeys[1].Hotkey = Hotkey.Deserialize(_settings.ToggleEffectsHotkey);
        GeneralHotkeys[2].Hotkey = Hotkey.Deserialize(_settings.ToggleMuteHotkey);

        MicVolume = _settings.MicVolume;
        NoiseGateDb = _settings.NoiseGateDb;
        MonitorVoice = _settings.MonitorVoice;
        MonitorSounds = _settings.MonitorSounds;
        MonitorVolume = _settings.MonitorVolume;
        SoundsVolume = _settings.SoundsVolume;
        SoundFolder = _settings.SoundFolder;
        StartAutomatically = _settings.StartAutomatically;
        ApplyMixerSettings();

        var selected = Presets.FirstOrDefault(p => p.Name == _settings.SelectedPreset);
        if (selected is not null) SelectPreset(selected);
        else LoadSliders(_settings.CustomSettings ?? EffectSettings.Neutral);

        _engine.Sounds.SoundFinished += OnSoundFinished;
        _engine.DeviceError += msg => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            AppPaths.Log(msg);
            StopEngine();
            StatusText = msg;
        });

        _meterTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
        _meterTimer.Tick += (_, _) => UpdateMeters();
        _saveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveSettings(); };

        RefreshDevices();
        LoadSounds();
    }

    // ───────────── Dispositivos ─────────────

    public ObservableCollection<AudioDevice> InputDevices { get; } = [];
    public ObservableCollection<AudioDevice> OutputDevices { get; } = [];
    public ObservableCollection<AudioDevice> MonitorDevices { get; } = [];

    [ObservableProperty] private AudioDevice? _selectedInput;
    [ObservableProperty] private AudioDevice? _selectedOutput;
    [ObservableProperty] private AudioDevice? _selectedMonitor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartStopText))]
    private bool _isRunning;

    [ObservableProperty] private string _statusText = "Detenido. Elige los dispositivos y pulsa «Activar».";

    [ObservableProperty] private bool _virtualMicMissing;

    public string StartStopText => IsRunning ? "⏹  Detener" : "▶  Activar";

    [RelayCommand]
    private void RefreshDevices()
    {
        var inputs = DeviceService.GetInputs();
        var outputs = DeviceService.GetOutputs();
        bool wasRunning = IsRunning;
        if (wasRunning) StopEngine();
        _refreshingDevices = true;

        Replace(InputDevices, [NoDevice, .. inputs]);
        Replace(OutputDevices, outputs);
        Replace(MonitorDevices, [NoDevice, .. outputs]);

        SelectedInput = InputDevices.FirstOrDefault(d => d.Id == _settings.InputDeviceId)
            ?? InputDevices.FirstOrDefault(d => d.Id == DeviceService.GetDefaultId(NAudio.CoreAudioApi.DataFlow.Capture) && !d.IsVirtualMic)
            ?? InputDevices.FirstOrDefault(d => d != NoDevice && !d.IsVirtualMic)
            ?? NoDevice;
        SelectedOutput = OutputDevices.FirstOrDefault(d => d.Id == _settings.OutputDeviceId)
            ?? OutputDevices.FirstOrDefault(d => d.IsVirtualMic)
            ?? OutputDevices.FirstOrDefault();
        SelectedMonitor = MonitorDevices.FirstOrDefault(d => d.Id == _settings.MonitorDeviceId) ?? NoDevice;

        VirtualMicMissing = !outputs.Any(d => d.IsVirtualMic);
        _refreshingDevices = false;
        if (wasRunning) StartEngine();
    }

    [RelayCommand]
    private void StartStop()
    {
        if (IsRunning) StopEngine();
        else StartEngine();
    }

    private void StartEngine()
    {
        if (SelectedOutput is null)
        {
            StatusText = "Elige un dispositivo de salida.";
            return;
        }
        try
        {
            _engine.Start(
                SelectedInput is { Id.Length: > 0 } i ? i.Id : null,
                SelectedOutput.Id,
                SelectedMonitor is { Id.Length: > 0 } m ? m.Id : null);
            ApplyMixerSettings();
            IsRunning = true;
            _meterTimer.Start();
            StatusText = SelectedOutput.IsVirtualMic
                ? "Activo. Elige «Micrófono ModuladorVoz» como micrófono en Discord o en tu juego."
                : $"Activo. Enviando el audio a «{SelectedOutput.Name}».";
        }
        catch (Exception ex)
        {
            AppPaths.Log("Error al iniciar el audio: " + ex);
            StatusText = "No se pudo iniciar el audio: " + ex.Message;
            IsRunning = false;
        }
    }

    private void StopEngine()
    {
        _engine.Sounds.StopAll();
        _engine.Stop();
        IsRunning = false;
        _meterTimer.Stop();
        InputLevel = OutputLevel = 0;
        StatusText = "Detenido.";
    }

    partial void OnSelectedInputChanged(AudioDevice? value) => DeviceSelectionChanged();
    partial void OnSelectedOutputChanged(AudioDevice? value) => DeviceSelectionChanged();
    partial void OnSelectedMonitorChanged(AudioDevice? value) => DeviceSelectionChanged();

    private void DeviceSelectionChanged()
    {
        if (_refreshingDevices) return;
        ScheduleSave();
        if (IsRunning)
        {
            // Reinicia con los nuevos dispositivos.
            StopEngine();
            StartEngine();
        }
    }

    // ───────────── Micrófono y monitor ─────────────

    [ObservableProperty] private double _micVolume;
    [ObservableProperty] private double _noiseGateDb;
    [ObservableProperty] private bool _micMuted;
    [ObservableProperty] private bool _monitorVoice;
    [ObservableProperty] private bool _monitorSounds;
    [ObservableProperty] private double _monitorVolume;
    [ObservableProperty] private double _inputLevel;
    [ObservableProperty] private double _outputLevel;
    [ObservableProperty] private bool _startAutomatically;

    partial void OnStartAutomaticallyChanged(bool value) => ScheduleSave();

    partial void OnMicVolumeChanged(double value) => ApplyMixerSettings();
    partial void OnNoiseGateDbChanged(double value) => ApplyMixerSettings();
    partial void OnMicMutedChanged(bool value) => ApplyMixerSettings();
    partial void OnMonitorVoiceChanged(bool value) => ApplyMixerSettings();
    partial void OnMonitorSoundsChanged(bool value) => ApplyMixerSettings();
    partial void OnMonitorVolumeChanged(double value) => ApplyMixerSettings();

    private void ApplyMixerSettings()
    {
        _engine.Processor.InputGain = (float)MicVolume;
        _engine.Processor.NoiseGateDb = (float)NoiseGateDb;
        _engine.Processor.Enabled = EffectsEnabled;
        _engine.Sounds.Volume = (float)SoundsVolume;
        if (_engine.Pipeline is { } p)
        {
            p.MicMuted = MicMuted;
            p.MonitorVoice = MonitorVoice;
            p.MonitorSounds = MonitorSounds;
            p.MonitorVolume = (float)MonitorVolume;
        }
        ScheduleSave();
    }

    private void UpdateMeters()
    {
        if (_engine.Pipeline is not { } p) return;
        // Caída suave para que el medidor no parpadee.
        InputLevel = Math.Max(p.VoicePeak, InputLevel * 0.85);
        OutputLevel = Math.Max(p.OutputPeak, OutputLevel * 0.85);
    }

    // ───────────── Efectos ─────────────

    public ObservableCollection<PresetViewModel> Presets { get; } = [];

    [ObservableProperty] private bool _effectsEnabled = true;
    [ObservableProperty] private string _currentEffectName = "Normal";
    [ObservableProperty] private string _newPresetName = "";

    partial void OnEffectsEnabledChanged(bool value)
    {
        ApplyMixerSettings();
        StatusText = value ? "Efectos activados." : "Efectos desactivados (voz normal).";
    }

    [RelayCommand]
    private void SelectPreset(PresetViewModel preset)
    {
        // Se fuerza la notificación aunque ya estuviera seleccionado: al pulsar
        // un botón marcado, el ToggleButton se desmarca visualmente.
        preset.IsSelected = false;
        foreach (var p in Presets) p.IsSelected = p == preset;
        CurrentEffectName = preset.Name;
        LoadSliders(preset.Preset.Settings);
        EffectsEnabled = true;
        ScheduleSave();
    }

    [RelayCommand]
    private void SavePreset()
    {
        var name = NewPresetName.Trim();
        if (name.Length == 0)
        {
            StatusText = "Escribe un nombre para el preset.";
            return;
        }
        var existing = Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
        if (existing is { IsBuiltIn: true })
        {
            StatusText = $"«{name}» es un efecto incluido; usa otro nombre.";
            return;
        }
        var vm = new PresetViewModel(new VoicePreset(name, "⭐", CurrentSettings()));
        if (existing is not null) Presets[Presets.IndexOf(existing)] = vm;
        else Presets.Add(vm);
        SavePresets();
        SelectPreset(vm);
        NewPresetName = "";
        StatusText = $"Preset «{name}» guardado.";
    }

    [RelayCommand]
    private void DeletePreset(PresetViewModel preset)
    {
        if (preset.IsBuiltIn) return;
        Presets.Remove(preset);
        SavePresets();
        if (preset.IsSelected) SelectPreset(Presets[0]);
        StatusText = $"Preset «{preset.Name}» eliminado.";
    }

    private void SavePresets()
    {
        try { _presetStore.Save(Presets.Select(p => p.Preset)); }
        catch (Exception ex) { StatusText = "No se pudieron guardar los presets: " + ex.Message; }
    }

    // Deslizadores del efecto personalizado
    [ObservableProperty] private double _pitch;
    [ObservableProperty] private double _bass;
    [ObservableProperty] private double _robotMix;
    [ObservableProperty] private double _robotFrequency = 70;
    [ObservableProperty] private double _distortion = 1;
    [ObservableProperty] private bool _radioFilter;
    [ObservableProperty] private double _tacticalRadio;
    [ObservableProperty] private bool _autoTune;
    [ObservableProperty] private double _formant;
    [ObservableProperty] private double _echoMix;
    [ObservableProperty] private double _echoDelay = 300;
    [ObservableProperty] private double _echoFeedback = 0.4;
    [ObservableProperty] private double _reverbMix;
    [ObservableProperty] private double _reverbRoom = 0.6;
    [ObservableProperty] private double _outputGain;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loadingSliders || !SliderProperties.Contains(e.PropertyName)) return;
        // Al mover un deslizador el efecto pasa a ser "Personalizado".
        foreach (var p in Presets) p.IsSelected = false;
        CurrentEffectName = "Personalizado";
        _engine.Processor.Settings = CurrentSettings();
        ScheduleSave();
    }

    private static readonly HashSet<string?> SliderProperties =
    [
        nameof(Pitch), nameof(Bass), nameof(RobotMix), nameof(RobotFrequency), nameof(Distortion),
        nameof(RadioFilter), nameof(TacticalRadio), nameof(AutoTune), nameof(Formant), nameof(EchoMix), nameof(EchoDelay), nameof(EchoFeedback),
        nameof(ReverbMix), nameof(ReverbRoom), nameof(OutputGain),
    ];

    private EffectSettings CurrentSettings() => new()
    {
        PitchSemitones = Math.Round(Pitch, 1),
        BassDb = Math.Round(Bass, 1),
        RobotMix = RobotMix,
        RobotFrequency = RobotFrequency,
        DistortionDrive = Distortion,
        RadioFilter = RadioFilter,
        RadioLowHz = 500,
        RadioHighHz = 2800,
        TacticalRadio = TacticalRadio,
        AutoTune = AutoTune,
        FormantSemitones = Math.Round(Formant, 1),
        EchoMix = EchoMix,
        EchoDelayMs = EchoDelay,
        EchoFeedback = EchoFeedback,
        ReverbMix = ReverbMix,
        ReverbRoomSize = ReverbRoom,
        OutputGainDb = Math.Round(OutputGain, 1),
    };

    private void LoadSliders(EffectSettings s)
    {
        _loadingSliders = true;
        try
        {
            Pitch = s.PitchSemitones;
            Bass = s.BassDb;
            RobotMix = s.RobotMix;
            RobotFrequency = s.RobotFrequency;
            Distortion = s.DistortionDrive;
            RadioFilter = s.RadioFilter;
            TacticalRadio = s.TacticalRadio;
            AutoTune = s.AutoTune;
            Formant = s.FormantSemitones;
            EchoMix = s.EchoMix;
            EchoDelay = s.EchoDelayMs;
            EchoFeedback = s.EchoFeedback;
            ReverbMix = s.ReverbMix;
            ReverbRoom = s.ReverbRoomSize;
            OutputGain = s.OutputGainDb;
        }
        finally
        {
            _loadingSliders = false;
        }
        // Se usa el preset tal cual (incluidos sus filtros de radio exactos).
        _engine.Processor.Settings = s;
    }

    // ───────────── Soundboard ─────────────

    public ObservableCollection<SoundItemViewModel> Sounds { get; } = [];

    [ObservableProperty] private string? _soundFolder;
    [ObservableProperty] private double _soundsVolume;

    partial void OnSoundsVolumeChanged(double value) => ApplyMixerSettings();

    public bool HasSounds => Sounds.Count > 0;

    [RelayCommand]
    private void ChooseFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Elige la carpeta con tus sonidos (mp3, wav, ogg)",
            InitialDirectory = SoundFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
        };
        if (dlg.ShowDialog() == true)
        {
            SoundFolder = dlg.FolderName;
            _library.Clear();
            LoadSounds();
            ScheduleSave();
        }
    }

    [RelayCommand]
    private void LoadSounds()
    {
        _preloadCts?.Cancel();
        _preloadCts = new CancellationTokenSource();
        Sounds.Clear();
        foreach (var path in SoundLibrary.ListFiles(SoundFolder))
        {
            var item = new SoundItemViewModel(path);
            if (_settings.SoundHotkeys.TryGetValue(item.FileName, out var hk))
                item.Hotkey = Hotkey.Deserialize(hk);
            Sounds.Add(item);
        }
        OnPropertyChanged(nameof(HasSounds));
        RegisterAllHotkeys();
        _ = _library.PreloadAsync(Sounds.Select(s => s.Path).ToList(), _preloadCts.Token);
        if (SoundFolder is not null && Sounds.Count == 0)
            StatusText = "La carpeta elegida no tiene archivos mp3, wav u ogg.";
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task PlaySound(SoundItemViewModel item)
    {
        if (!IsRunning)
        {
            StatusText = "Pulsa «Activar» para poder reproducir sonidos.";
            return;
        }
        try
        {
            var sound = item.Sound ??= await _library.GetAsync(item.Path);
            item.IsPlaying = _engine.Sounds.Toggle(sound);
        }
        catch (Exception ex)
        {
            StatusText = $"No se pudo reproducir «{item.Name}»: {ex.Message}";
            AppPaths.Log(StatusText);
        }
    }

    [RelayCommand]
    private void StopAllSounds()
    {
        _engine.Sounds.StopAll();
        foreach (var s in Sounds) s.IsPlaying = false;
    }

    private void OnSoundFinished(CachedSound sound)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            foreach (var s in Sounds.Where(s => ReferenceEquals(s.Sound, sound)))
                s.IsPlaying = _engine.Sounds.IsPlaying(sound);
        });
    }

    // ───────────── Atajos ─────────────

    public ObservableCollection<HotkeyBindingViewModel> GeneralHotkeys { get; } = [];

    /// <summary>La ventana lo llama cuando ya tiene identificador (HWND).</summary>
    public void AttachWindow(IntPtr hwnd)
    {
        _hotkeys = new GlobalHotkeyService(hwnd);
        RegisterAllHotkeys();
        if (_settings.StartAutomatically) StartEngine();
    }

    [RelayCommand]
    private void AssignSoundHotkey(SoundItemViewModel item)
    {
        var result = AskHotkey($"Atajo para «{item.Name}»");
        if (result.Cancelled) return;
        item.Hotkey = result.Hotkey;
        if (result.Hotkey is null) _settings.SoundHotkeys.Remove(item.FileName);
        else _settings.SoundHotkeys[item.FileName] = result.Hotkey.Serialize();
        RegisterAllHotkeys();
        ScheduleSave();
    }

    [RelayCommand]
    private void AssignGeneralHotkey(HotkeyBindingViewModel binding)
    {
        var result = AskHotkey(binding.Label);
        if (result.Cancelled) return;
        binding.Hotkey = result.Hotkey;
        RegisterAllHotkeys();
        ScheduleSave();
    }

    private HotkeyDialogResult AskHotkey(string title)
    {
        if (CaptureHotkey is null) return HotkeyDialogResult.Cancel;
        _hotkeys?.Suspend();
        try { return CaptureHotkey(title); }
        finally { _hotkeys?.Resume(); }
    }

    private void RegisterAllHotkeys()
    {
        if (_hotkeys is null) return;
        _hotkeys.Suspend();
        var names = new List<(string name, Action<bool> setFailed)>();
        foreach (var g in GeneralHotkeys)
        {
            _hotkeys.Set("general:" + g.Id, g.Hotkey, g.Action);
            names.Add(("general:" + g.Id, f => g.Failed = f));
        }
        foreach (var s in Sounds)
        {
            var item = s;
            _hotkeys.Set("sonido:" + s.Path, s.Hotkey, () => PlaySoundCommand.Execute(item));
            names.Add(("sonido:" + s.Path, f => item.HotkeyFailed = f));
        }
        _hotkeys.Resume();
        var failed = _hotkeys.Failed.ToHashSet();
        foreach (var (name, setFailed) in names) setFailed(failed.Contains(name));
        if (failed.Count > 0)
            StatusText = $"{failed.Count} atajo(s) no se pudieron registrar: ya los usa otro programa o están repetidos.";
    }

    // ───────────── Guardado ─────────────

    private void ScheduleSave()
    {
        if (_saveTimer is null) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveSettings()
    {
        _settings.InputDeviceId = SelectedInput?.Id is { Length: > 0 } i ? i : null;
        _settings.OutputDeviceId = SelectedOutput?.Id;
        _settings.MonitorDeviceId = SelectedMonitor?.Id is { Length: > 0 } m ? m : null;
        _settings.MonitorVoice = MonitorVoice;
        _settings.MonitorSounds = MonitorSounds;
        _settings.MonitorVolume = MonitorVolume;
        _settings.MicVolume = MicVolume;
        _settings.NoiseGateDb = NoiseGateDb;
        _settings.SelectedPreset = Presets.FirstOrDefault(p => p.IsSelected)?.Name;
        _settings.CustomSettings = CurrentSettings();
        _settings.SoundFolder = SoundFolder;
        _settings.SoundsVolume = SoundsVolume;
        _settings.StartAutomatically = StartAutomatically;
        _settings.StopAllHotkey = GeneralHotkeys[0].Hotkey?.Serialize();
        _settings.ToggleEffectsHotkey = GeneralHotkeys[1].Hotkey?.Serialize();
        _settings.ToggleMuteHotkey = GeneralHotkeys[2].Hotkey?.Serialize();
        SettingsStore.Save(_settings);
    }

    public void Dispose()
    {
        _preloadCts?.Cancel();
        _meterTimer.Stop();
        _saveTimer?.Stop();
        SaveSettings();
        _hotkeys?.Dispose();
        _engine.Dispose();
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var i in items) target.Add(i);
    }
}

/// <summary>Resultado del diálogo de captura de atajo.</summary>
public sealed record HotkeyDialogResult(bool Cancelled, Hotkey? Hotkey)
{
    public static HotkeyDialogResult Cancel { get; } = new(true, null);
}

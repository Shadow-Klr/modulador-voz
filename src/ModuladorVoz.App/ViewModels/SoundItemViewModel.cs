using CommunityToolkit.Mvvm.ComponentModel;
using ModuladorVoz.App.Models;

namespace ModuladorVoz.App.ViewModels;

public sealed partial class SoundItemViewModel(string path) : ObservableObject
{
    public string Path { get; } = path;
    public string FileName => System.IO.Path.GetFileName(Path);
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HotkeyText))]
    private Hotkey? _hotkey;

    [ObservableProperty]
    private bool _isPlaying;

    [ObservableProperty]
    private bool _hotkeyFailed;

    /// <summary>El sonido ya decodificado (null hasta la primera vez que se usa).</summary>
    public ModuladorVoz.Core.Soundboard.CachedSound? Sound { get; set; }

    public string HotkeyText => Hotkey?.ToString() ?? "";
}

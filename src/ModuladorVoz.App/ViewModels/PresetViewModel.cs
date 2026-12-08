using CommunityToolkit.Mvvm.ComponentModel;
using ModuladorVoz.Core.Effects;

namespace ModuladorVoz.App.ViewModels;

public sealed partial class PresetViewModel(VoicePreset preset) : ObservableObject
{
    public VoicePreset Preset { get; } = preset;
    public string Name => Preset.Name;
    public string Icon => Preset.Icon;
    public bool IsBuiltIn => Preset.BuiltIn;

    [ObservableProperty]
    private bool _isSelected;
}

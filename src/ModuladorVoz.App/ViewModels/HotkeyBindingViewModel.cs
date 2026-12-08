using CommunityToolkit.Mvvm.ComponentModel;
using ModuladorVoz.App.Models;

namespace ModuladorVoz.App.ViewModels;

/// <summary>Un atajo general (detener sonidos, silenciar…) mostrado en la interfaz.</summary>
public sealed partial class HotkeyBindingViewModel(string id, string label, Action action) : ObservableObject
{
    public string Id { get; } = id;
    public string Label { get; } = label;
    public Action Action { get; } = action;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HotkeyText))]
    private Hotkey? _hotkey;

    [ObservableProperty]
    private bool _failed;

    public string HotkeyText => Hotkey?.ToString() ?? "Sin asignar";
}

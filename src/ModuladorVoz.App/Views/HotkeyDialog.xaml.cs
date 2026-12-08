using System.Windows;
using System.Windows.Input;
using ModuladorVoz.App.Models;
using ModuladorVoz.App.ViewModels;

namespace ModuladorVoz.App.Views;

/// <summary>Ventana que espera a que el usuario pulse una combinación de teclas.</summary>
public partial class HotkeyDialog : Window
{
    public HotkeyDialogResult Result { get; private set; } = HotkeyDialogResult.Cancel;

    public HotkeyDialog(string title)
    {
        InitializeComponent();
        TitleText.Text = title;
        PreviewKeyDown += OnKeyDown;
    }

    public static HotkeyDialogResult Ask(Window owner, string title)
    {
        var dlg = new HotkeyDialog(title) { Owner = owner };
        dlg.ShowDialog();
        return dlg.Result;
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;

        if (key == Key.Escape && mods == ModifierKeys.None) { Close(); return; }
        if (key == Key.Delete && mods == ModifierKeys.None) { OnClear(this, e); return; }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            KeysText.Text = Hotkey.FormatModifiers(mods) + "+…";
            return;
        }

        // Una letra o número sin modificadores bloquearía esa tecla en todo Windows.
        bool isTypingKey = key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or Key.Space;
        if (isTypingKey && (mods & ~ModifierKeys.Shift) == ModifierKeys.None)
        {
            KeysText.Text = "Añade Ctrl o Alt a esa tecla";
            return;
        }

        Result = new HotkeyDialogResult(false, new Hotkey(mods, key));
        Close();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        Result = new HotkeyDialogResult(false, null);
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}

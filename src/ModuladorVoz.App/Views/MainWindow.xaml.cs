using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using ModuladorVoz.App.ViewModels;

namespace ModuladorVoz.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel { CaptureHotkey = title => HotkeyDialog.Ask(this, title) };
        DataContext = _vm;
        SourceInitialized += (_, _) => _vm.AttachWindow(new WindowInteropHelper(this).Handle);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _vm.Dispose();
        base.OnClosing(e);
    }
}

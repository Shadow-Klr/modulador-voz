using System.Windows;
using System.Windows.Threading;
using ModuladorVoz.App.Services;

namespace ModuladorVoz.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Tema oscuro moderno (Fluent) incluido en WPF desde .NET 9. Se aplica
        // antes de crear la ventana principal (StartupUri) para que sus estilos
        // estén disponibles.
        ThemeMode = ThemeMode.Dark;
        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppPaths.Log("Error no controlado: " + e.Exception);
        MessageBox.Show(
            "Ha ocurrido un error inesperado:\n\n" + e.Exception.Message +
            $"\n\nSe ha guardado el detalle en:\n{AppPaths.LogFile}",
            "Modulador de Voz", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}

namespace ModuladorVoz.App.Services;

public static class AppPaths
{
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ModuladorVoz");

    public static string SettingsFile => Path.Combine(DataFolder, "ajustes.json");
    public static string PresetsFile => Path.Combine(DataFolder, "presets.json");
    public static string LogFile => Path.Combine(DataFolder, "registro.txt");

    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.AppendAllText(LogFile, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch
        {
            // El registro nunca debe tumbar la aplicación.
        }
    }
}

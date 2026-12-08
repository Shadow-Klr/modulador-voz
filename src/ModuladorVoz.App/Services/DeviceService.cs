using NAudio.CoreAudioApi;

namespace ModuladorVoz.App.Services;

public sealed record AudioDevice(string Id, string Name, bool IsVirtualMic)
{
    public override string ToString() => Name;
}

/// <summary>Enumera los dispositivos de audio de Windows (WASAPI).</summary>
public static class DeviceService
{
    /// <summary>Nombre con el que el driver propio registra su altavoz virtual.</summary>
    public const string VirtualDeviceMarker = "ModuladorVoz";

    public static IReadOnlyList<AudioDevice> GetInputs() => List(DataFlow.Capture);

    public static IReadOnlyList<AudioDevice> GetOutputs() => List(DataFlow.Render);

    public static string? GetDefaultId(DataFlow flow)
    {
        try
        {
            using var e = new MMDeviceEnumerator();
            return e.GetDefaultAudioEndpoint(flow, Role.Communications).ID;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static MMDevice? Open(string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        try
        {
            using var e = new MMDeviceEnumerator();
            var d = e.GetDevice(id);
            return d.State == DeviceState.Active ? d : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static List<AudioDevice> List(DataFlow flow)
    {
        var result = new List<AudioDevice>();
        try
        {
            using var e = new MMDeviceEnumerator();
            foreach (var d in e.EnumerateAudioEndPoints(flow, DeviceState.Active))
            {
                using (d)
                {
                    var name = d.FriendlyName;
                    result.Add(new AudioDevice(d.ID, name,
                        name.Contains(VirtualDeviceMarker, StringComparison.OrdinalIgnoreCase)));
                }
            }
        }
        catch (Exception ex)
        {
            AppPaths.Log("Error al listar dispositivos: " + ex.Message);
        }
        return result.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}

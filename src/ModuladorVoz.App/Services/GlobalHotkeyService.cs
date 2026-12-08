using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using ModuladorVoz.App.Models;

namespace ModuladorVoz.App.Services;

/// <summary>
/// Atajos de teclado globales (funcionan aunque la ventana no tenga el foco,
/// por ejemplo jugando) mediante RegisterHotKey de Win32.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModWin = 0x8, ModNoRepeat = 0x4000;

    private readonly HwndSource _source;
    private readonly Dictionary<int, (Hotkey Key, Action Action)> _registered = [];
    private readonly Dictionary<string, (Hotkey Key, Action Action)> _wanted = [];
    private int _nextId = 1;
    private bool _suspended;

    public GlobalHotkeyService(IntPtr windowHandle)
    {
        _source = HwndSource.FromHwnd(windowHandle) ?? throw new InvalidOperationException("Ventana no válida.");
        _source.AddHook(WndProc);
    }

    /// <summary>
    /// Asigna (o quita, si <paramref name="hotkey"/> es null) el atajo con nombre <paramref name="name"/>.
    /// Devuelve false si Windows no lo permite (otro programa ya lo usa).
    /// </summary>
    public bool Set(string name, Hotkey? hotkey, Action action)
    {
        _wanted.Remove(name);
        if (hotkey is not null) _wanted[name] = (hotkey, action);
        return Reapply(name);
    }

    /// <summary>Desactiva todos los atajos temporalmente (p. ej. mientras se graba uno nuevo).</summary>
    public void Suspend()
    {
        _suspended = true;
        UnregisterAll();
    }

    public void Resume()
    {
        _suspended = false;
        Reapply(null);
    }

    /// <summary>Atajos que no se pudieron registrar.</summary>
    public IReadOnlyList<string> Failed { get; private set; } = [];

    private bool Reapply(string? checkName)
    {
        UnregisterAll();
        if (_suspended) return true;
        var failed = new List<string>();
        var seen = new HashSet<Hotkey>();
        foreach (var (name, (key, action)) in _wanted)
        {
            int id = _nextId++;
            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key.Key);
            if (!seen.Add(key) || !RegisterHotKey(_source.Handle, id, ToNative(key.Modifiers) | ModNoRepeat, vk))
            {
                failed.Add(name);
                continue;
            }
            _registered[id] = (key, action);
        }
        Failed = failed;
        return checkName is null || !failed.Contains(checkName);
    }

    private void UnregisterAll()
    {
        foreach (var id in _registered.Keys) UnregisterHotKey(_source.Handle, id);
        _registered.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _registered.TryGetValue(wParam.ToInt32(), out var entry))
        {
            handled = true;
            try { entry.Action(); }
            catch (Exception ex) { AppPaths.Log("Error en atajo: " + ex); }
        }
        return IntPtr.Zero;
    }

    private static uint ToNative(ModifierKeys m) =>
        (m.HasFlag(ModifierKeys.Alt) ? ModAlt : 0) |
        (m.HasFlag(ModifierKeys.Control) ? ModControl : 0) |
        (m.HasFlag(ModifierKeys.Shift) ? ModShift : 0) |
        (m.HasFlag(ModifierKeys.Windows) ? ModWin : 0);

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(WndProc);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

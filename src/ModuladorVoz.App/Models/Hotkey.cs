using System.Windows.Input;

namespace ModuladorVoz.App.Models;

/// <summary>Combinación de teclas global, p. ej. "Ctrl+Alt+F1".</summary>
public sealed record Hotkey(ModifierKeys Modifiers, Key Key)
{
    public override string ToString()
    {
        var mods = FormatModifiers(Modifiers);
        return mods.Length == 0 ? KeyName(Key) : mods + "+" + KeyName(Key);
    }

    public static string FormatModifiers(ModifierKeys modifiers)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Mayús");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        return string.Join("+", parts);
    }

    /// <summary>Formato estable para guardar en JSON (independiente del idioma).</summary>
    public string Serialize() => $"{(int)Modifiers}:{Key}";

    public static Hotkey? Deserialize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var mods) || !Enum.TryParse<Key>(parts[1], out var key))
            return null;
        return new Hotkey((ModifierKeys)mods, key);
    }

    private static string KeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((int)(key - Key.D0)).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (int)(key - Key.NumPad0),
        Key.Add => "Num +",
        Key.Subtract => "Num -",
        Key.Multiply => "Num *",
        Key.Divide => "Num /",
        Key.Space => "Espacio",
        Key.Return => "Intro",
        Key.Back => "Retroceso",
        Key.Delete => "Supr",
        Key.Insert => "Insert",
        Key.PageUp => "RePág",
        Key.PageDown => "AvPág",
        Key.Home => "Inicio",
        Key.End => "Fin",
        Key.Up => "↑",
        Key.Down => "↓",
        Key.Left => "←",
        Key.Right => "→",
        Key.Pause => "Pausa",
        _ => key.ToString(),
    };
}

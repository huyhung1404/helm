namespace Helm.Tools.Spaces;

/// <summary>
/// The keys held with a space's number. Win+number and Win+Alt+number are Windows' own (the taskbar), so they are not
/// offered.
/// </summary>
public static class HotkeyStyles
{
    public const string Default = "CtrlAlt";

    public static IReadOnlyList<string> All { get; } = ["CtrlAlt", "AltShift", "CtrlAltShift"];

    public static string Prefix(string style) => style switch
    {
        "AltShift" => "Alt+Shift+",
        "CtrlAltShift" => "Ctrl+Alt+Shift+",
        _ => "Ctrl+Alt+",
    };

    /// <summary>RegisterHotKey's modifiers (MOD_ALT 1, MOD_CONTROL 2, MOD_SHIFT 4).</summary>
    public static uint Modifiers(string style) => style switch
    {
        "AltShift" => 1 | 4,
        "CtrlAltShift" => 1 | 2 | 4,
        _ => 1 | 2,
    };
}

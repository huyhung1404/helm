using System.Text.Json.Serialization;

namespace Helm.Typing;

/// <summary>Which keys go round English → Vietnamese → Chinese.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SwitchShortcut>))]
public enum SwitchShortcut
{
    /// <summary>Left Ctrl and left Shift, pressed together and let go (as EVKey).</summary>
    LeftCtrlShift,
    /// <summary>Right Ctrl, pressed alone and let go.</summary>
    RightCtrl,
}

/// <summary>
/// Helm Keyboard's settings on this PC: the tool's "settings" store, which starts from the file the built-in tool kept
/// (settings/keyboard.json; a "hotkey" shortcut of its own, no longer offered, reads as left Ctrl+Shift).
/// </summary>
public sealed class KeyboardSettings
{
    [JsonConverter(typeof(ShortcutConverter))]
    public SwitchShortcut Shortcut { get; set; } = SwitchShortcut.LeftCtrlShift;

    /// <summary>Chinese is in the round (when a Chinese keyboard is installed).</summary>
    public bool IncludeChinese { get; set; } = true;

    /// <summary>EN / VI / 中 shows on screen for a moment after the shortcut.</summary>
    public bool ShowIndicator { get; set; } = true;

    public bool PlaySound { get; set; } = true;

    /// <summary>
    /// In a window that controls another computer (Chrome Remote Desktop, Remote Desktop…), the shortcut is the other
    /// computer's: it goes there, and this computer stays on English.
    /// </summary>
    public bool RemoteGetsShortcut { get; set; } = true;

    /// <summary>The tone mark on the second vowel of oa, oe, uy (hoà, thuý), as Vietnamese is written today.</summary>
    public bool ModernToneStyle { get; set; } = true;

    /// <summary>Words that cannot be Vietnamese stay as typed (windows, class).</summary>
    public bool SpellCheck { get; set; } = true;

    /// <summary>
    /// The input method writes down the last few thousand keys in memory (<see cref="TypingTrace"/>), so a typing
    /// problem can be reported after it happened. Nothing reaches the disk until a report is made.
    /// </summary>
    public bool TraceTyping { get; set; } = true;

    /// <summary>How many typed keys a typing report goes back over (<see cref="ReportKeyChoices"/>).</summary>
    public int ReportKeys { get; set; } = 100;

    /// <summary>The lengths offered; the trace holds a little more than the longest.</summary>
    public static IReadOnlyList<int> ReportKeyChoices { get; } = [100, 500, 1000, 2000, 5000];

    /// <summary>Apps Helm never switches: their keyboard stays as the user leaves it.</summary>
    public List<string> ExcludedApps { get; set; } = [];

    /// <summary>Reads any shortcut it does not know (the old "hotkey") as left Ctrl+Shift.</summary>
    private sealed class ShortcutConverter : JsonConverter<SwitchShortcut>
    {
        public override SwitchShortcut Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options) =>
            reader.TokenType == System.Text.Json.JsonTokenType.String && Enum.TryParse<SwitchShortcut>(reader.GetString(), ignoreCase: true, out var value)
                ? value
                : SwitchShortcut.LeftCtrlShift;

        public override void Write(System.Text.Json.Utf8JsonWriter writer, SwitchShortcut value, System.Text.Json.JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }
}

namespace Helm.Typing;

/// <summary>A key as Helm Keyboard sorts it.</summary>
public enum TypedKey
{
    /// <summary>Shift, Ctrl, Alt, Caps Lock, Windows: never the word's business.</summary>
    Modifier,
    /// <summary>A to Z without Ctrl or Alt.</summary>
    Letter,
    Backspace,
    /// <summary>Another key that types a character (space, comma, digit…).</summary>
    Character,
    /// <summary>A key that types nothing: Enter, Tab, Escape, arrows, F-keys, shortcuts.</summary>
    Command,
}

/// <summary>What Helm Keyboard does with a key going down.</summary>
public enum KeyStep
{
    /// <summary>The app gets the key; the word is left as it is.</summary>
    Pass,
    /// <summary>The letter goes into the word (the app does not get the key).</summary>
    Type,
    /// <summary>The word loses its last letter (the app does not get the key).</summary>
    Backspace,
    /// <summary>The word is handed over, then the app gets the key.</summary>
    Commit,
    /// <summary>The word and the key's character are handed over together (the app does not get the key).</summary>
    CommitWithCharacter,
    /// <summary>
    /// The key is held back, the word handed over, then the key sent again: an IMM32 app drops a word handed over in
    /// the same keystroke as a key that types nothing (Enter lost the word in a rename box, 30/11).
    /// </summary>
    CommitThenReplay,
}

/// <summary>
/// The decision Helm Keyboard's input method makes for a key going down, kept apart from TSF so tests run it.
/// </summary>
public static class KeyRoute
{
    /// <param name="key">The key.</param>
    /// <param name="vietnamese">V is on.</param>
    /// <param name="wordEmpty">No word is being typed.</param>
    /// <param name="transitory">The focused text is an IMM32 control (Avalonia, older Win32): it gets the word as a
    /// composition and drops what follows it in the same keystroke.</param>
    /// <param name="composing">The word is a composition (an address bar, VS Code and other Chromium apps, every IMM32
    /// app): an app that gets a key while the composition is still open takes it as the input method's own and drops
    /// it (Enter had to be pressed twice to send a message in VS Code, 7/12).</param>
    public static KeyStep Decide(TypedKey key, bool vietnamese, bool wordEmpty, bool transitory, bool composing = false) => key switch
    {
        TypedKey.Modifier => KeyStep.Pass,
        TypedKey.Letter => vietnamese ? KeyStep.Type : KeyStep.Pass,
        TypedKey.Backspace => wordEmpty ? KeyStep.Pass : KeyStep.Backspace,
        TypedKey.Character when transitory && !wordEmpty => KeyStep.CommitWithCharacter,
        TypedKey.Command when (transitory || composing) && !wordEmpty => KeyStep.CommitThenReplay,
        _ => KeyStep.Commit,
    };

    /// <summary>Whether the app does not get the key (its key-up is kept from the app too).</summary>
    public static bool Eats(KeyStep step) => step is not (KeyStep.Pass or KeyStep.Commit);
}

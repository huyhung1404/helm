namespace Helm.Typing;

/// <summary>A key as Helm Keyboard sorts it.</summary>
public enum TypedKey
{
    /// <summary>Shift, Ctrl, Alt, Caps Lock, Windows: never the word's business.</summary>
    Modifier,
    /// <summary>A to Z without Ctrl or Alt.</summary>
    Letter,
    Backspace,
    /// <summary>Any other key: space, punctuation, digits, Enter, Tab, Escape, arrows, F-keys, shortcuts.</summary>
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
    /// <summary>The word is finished (handed over if it is a composition), then the app gets the key.</summary>
    Commit,
    /// <summary>
    /// The key is held back, the composition handed over, then the key sent again: an app that gets a key while a
    /// composition is open takes it as the input method's and drops it (Enter had to be pressed twice in VS Code, 7/12).
    /// </summary>
    CommitThenReplay,
}

/// <summary>
/// The decision Helm Keyboard's input method makes for a key going down, kept apart from TSF so tests run it.
/// </summary>
/// <remarks>
/// Apps whose text TSF cannot edit and that keep only finished compositions (IMM32 apps: Avalonia, so Helm itself, and
/// older Win32 controls) get every letter as typed keys instead of a composition (TypedWord), so their text is always
/// complete: a click on a Send button can no longer send the text without the word being typed (9/12), and nothing is
/// handed over with a key in one keystroke any more, which lost words on Enter (30/11) and doubled spaces.
/// </remarks>
public static class KeyRoute
{
    /// <param name="key">The key.</param>
    /// <param name="vietnamese">V is on.</param>
    /// <param name="wordEmpty">No word is being typed.</param>
    /// <param name="composing">The word is an open composition (an address bar, VS Code and other apps whose text TSF
    /// cannot edit).</param>
    public static KeyStep Decide(TypedKey key, bool vietnamese, bool wordEmpty, bool composing = false) => key switch
    {
        TypedKey.Modifier => KeyStep.Pass,
        TypedKey.Letter => vietnamese ? KeyStep.Type : KeyStep.Pass,
        TypedKey.Backspace => wordEmpty ? KeyStep.Pass : KeyStep.Backspace,
        TypedKey.Command when composing && !wordEmpty => KeyStep.CommitThenReplay,
        _ => KeyStep.Commit,
    };

    /// <summary>Whether the app does not get the key (its key-up is kept from the app too).</summary>
    public static bool Eats(KeyStep step) => step is not (KeyStep.Pass or KeyStep.Commit);
}

/// <summary>
/// How a word typed as keys changes in the app, touching as little as it can so the word does not flicker: step left
/// over the end that stays (<see cref="Keep"/>), delete the characters that changed, type the new ones, step right
/// again. "lam" + f → "làm" is ←, Backspace, "à", →: the "m" never disappears.
/// </summary>
public readonly record struct KeyEdit(int Keep, int Backspaces, string Text)
{
    /// <param name="before">The word as the app has it.</param>
    /// <param name="after">The word as it should be.</param>
    /// <param name="stepOver">Arrows may be used (not while Shift is held: Shift+← would select).</param>
    public static KeyEdit Between(string before, string after, bool stepOver = true)
    {
        var same = 0;
        while (same < before.Length && same < after.Length && before[same] == after[same]) same++;
        var keep = 0;
        if (stepOver)
        {
            while (keep < before.Length - same && keep < after.Length - same
                   && before[before.Length - 1 - keep] == after[after.Length - 1 - keep]) keep++;
        }
        return new KeyEdit(keep, before.Length - same - keep, after[same..(after.Length - keep)]);
    }

    public bool IsEmpty => Backspaces == 0 && Text.Length == 0;
}

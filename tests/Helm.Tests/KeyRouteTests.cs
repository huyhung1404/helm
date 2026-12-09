using Helm.Typing;

namespace Helm.Tests;

public sealed class KeyRouteTests
{
    // 7/12: in VS Code (a composition) Enter after a word had to be pressed twice to send the message: the first reached
    // the app while the composition was still open and was taken as the input method's.
    [Fact]
    public void Enter_after_a_composed_word_reaches_the_app_after_the_composition_ends()
    {
        Assert.Equal(KeyStep.CommitThenReplay, KeyRoute.Decide(TypedKey.Command, vietnamese: true, wordEmpty: false, composing: true));
        // Typed straight into the app (as text or as keys), there is no composition: the key just passes.
        Assert.Equal(KeyStep.Commit, KeyRoute.Decide(TypedKey.Command, vietnamese: true, wordEmpty: false, composing: false));
    }

    [Theory]
    [InlineData(TypedKey.Command, true, false, true, KeyStep.CommitThenReplay)]
    [InlineData(TypedKey.Command, false, false, true, KeyStep.CommitThenReplay)]
    [InlineData(TypedKey.Command, true, true, true, KeyStep.Commit)]
    [InlineData(TypedKey.Command, true, false, false, KeyStep.Commit)]
    [InlineData(TypedKey.Letter, true, false, false, KeyStep.Type)]
    [InlineData(TypedKey.Letter, false, true, false, KeyStep.Pass)]
    [InlineData(TypedKey.Backspace, true, false, false, KeyStep.Backspace)]
    [InlineData(TypedKey.Backspace, true, true, false, KeyStep.Pass)]
    [InlineData(TypedKey.Modifier, true, false, true, KeyStep.Pass)]
    public void Decides_each_key(TypedKey key, bool vietnamese, bool wordEmpty, bool composing, KeyStep expected) =>
        Assert.Equal(expected, KeyRoute.Decide(key, vietnamese, wordEmpty, composing));

    [Theory]
    [InlineData(KeyStep.Pass, false)]
    [InlineData(KeyStep.Commit, false)]
    [InlineData(KeyStep.Type, true)]
    [InlineData(KeyStep.Backspace, true)]
    [InlineData(KeyStep.CommitThenReplay, true)]
    public void The_app_gets_the_key_only_when_it_is_passed(KeyStep step, bool eaten) => Assert.Equal(eaten, KeyRoute.Eats(step));

    // 9/12: in an IMM32 app (Helm's own text boxes) a word is typed as keys, so the app always has the whole text; only
    // the characters that change are replaced, so the rest of the word does not flicker.
    [Theory]
    [InlineData("", "v", 0, 0, "v")]
    [InlineData("vie", "viê", 0, 1, "ê")]
    [InlineData("lam", "làm", 1, 1, "à")]
    [InlineData("viêt", "việt", 1, 1, "ệ")]
    [InlineData("duong", "đuong", 4, 1, "đ")]
    [InlineData("việt", "viêt", 1, 1, "ê")]
    [InlineData("tôi", "tôi", 0, 0, "")]
    [InlineData("viêt", "viê", 0, 1, "")]
    [InlineData("aa", "â", 0, 2, "â")]
    public void A_word_typed_as_keys_replaces_only_what_changed(string before, string after, int keep, int backspaces, string text)
    {
        var edit = KeyEdit.Between(before, after);
        Assert.Equal(keep, edit.Keep);
        Assert.Equal(backspaces, edit.Backspaces);
        Assert.Equal(text, edit.Text);
    }

    // With Shift held an arrow would select: the end is typed again instead.
    [Fact]
    public void Without_arrows_the_end_is_typed_again() =>
        Assert.Equal(new KeyEdit(0, 2, "àm"), KeyEdit.Between("lam", "làm", stepOver: false));
}

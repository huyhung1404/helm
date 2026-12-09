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

    // 9/12: a space or a comma after a word is held back like Enter (handing it over with the word doubled spaces).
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
}

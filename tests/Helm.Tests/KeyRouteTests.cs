using Helm.Typing;

namespace Helm.Tests;

public sealed class KeyRouteTests
{
    // The 30/11 bug: in an IMM32 app (Helm's own vocabulary card, Explorer's rename box) a word typed and ended with
    // Enter was lost; ended with a space it was kept. The app must get the word before the key.
    [Fact]
    public void Enter_after_a_word_in_an_imm32_app_hands_the_word_over_before_the_app_gets_the_key()
    {
        var step = KeyRoute.Decide(TypedKey.Command, vietnamese: true, wordEmpty: false, transitory: true);

        Assert.Equal(KeyStep.CommitThenReplay, step);
        Assert.True(KeyRoute.Eats(step));
    }

    [Theory]
    [InlineData(TypedKey.Command, true, false, true, KeyStep.CommitThenReplay)]
    [InlineData(TypedKey.Command, false, false, true, KeyStep.CommitThenReplay)]
    [InlineData(TypedKey.Command, true, true, true, KeyStep.Commit)]
    [InlineData(TypedKey.Command, true, false, false, KeyStep.Commit)]
    [InlineData(TypedKey.Character, true, false, true, KeyStep.CommitWithCharacter)]
    [InlineData(TypedKey.Character, true, false, false, KeyStep.Commit)]
    [InlineData(TypedKey.Letter, true, false, true, KeyStep.Type)]
    [InlineData(TypedKey.Letter, false, true, false, KeyStep.Pass)]
    [InlineData(TypedKey.Backspace, true, false, true, KeyStep.Backspace)]
    [InlineData(TypedKey.Backspace, true, true, true, KeyStep.Pass)]
    [InlineData(TypedKey.Modifier, true, false, true, KeyStep.Pass)]
    public void Decides_each_key(TypedKey key, bool vietnamese, bool wordEmpty, bool transitory, KeyStep expected) =>
        Assert.Equal(expected, KeyRoute.Decide(key, vietnamese, wordEmpty, transitory));

    [Theory]
    [InlineData(KeyStep.Pass, false)]
    [InlineData(KeyStep.Commit, false)]
    [InlineData(KeyStep.Type, true)]
    [InlineData(KeyStep.Backspace, true)]
    [InlineData(KeyStep.CommitWithCharacter, true)]
    [InlineData(KeyStep.CommitThenReplay, true)]
    public void The_app_gets_the_key_only_when_it_is_passed(KeyStep step, bool eaten) => Assert.Equal(eaten, KeyRoute.Eats(step));
}

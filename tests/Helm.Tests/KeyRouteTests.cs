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

        // Kept from the app while the word is handed over (it is sent again after), never handed over after it.
        Assert.True(KeyRoute.Eats(step));
        Assert.NotEqual(KeyStep.Commit, step);
    }
}

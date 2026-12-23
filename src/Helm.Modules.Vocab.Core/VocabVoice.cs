using Helm.Core.Services;

namespace Helm.Modules.Vocab;

/// <summary>
/// Hearing a word: from real people in YouTube videos on YouGlish. Words were also said by Novel Reader's voices until
/// Novel Reader became a tool package (2026-12-23, Hùng: Vocabulary keeps YouGlish only), so <see cref="CanSay"/> is
/// false and the Listen buttons and card stay hidden.
/// </summary>
public sealed class VocabVoice(IProcessLauncher? launcher)
{
    /// <summary>Why a word could not be said (shown by the page).</summary>
    public event EventHandler<string>? Problem
    {
        add { }
        remove { }
    }

    public bool CanSay => false;

    /// <summary>Nothing says words now (see the class).</summary>
    public Task SayAsync(string text, VocabLanguage language) => Task.CompletedTask;

    /// <summary>YouGlish's page for the word: real speakers saying it (British English for English words).</summary>
    public static string YouGlishUrl(string text, VocabLanguage language) =>
        $"https://youglish.com/pronounce/{Uri.EscapeDataString(text.Trim())}/{(language == VocabLanguage.Chinese ? "chinese" : "english/uk")}";

    public void OpenYouGlish(string text, VocabLanguage language) => launcher?.OpenUrl(YouGlishUrl(text, language));
}

using System.Text.Json;
using Helm.Core.Mcp;

namespace Helm.Modules.Vocab;

/// <summary>
/// The user's mistakes on the cards, for an AI agent (Fairy) to explain right after them: <c>vocab_mistakes</c> lists the
/// words with mistakes it has not looked at yet, each with all its mistakes (what was typed, how the card asked, where);
/// <c>vocab_save_mistake_note</c> keeps what the user gets wrong and how to remember it, shown with the answer next time.
/// </summary>
public sealed class VocabMistakeTools(VocabStore store) : IMcpToolProvider
{
    private const int DefaultLimit = 12;
    private const int MaxLimit = 50;

    public string? ModuleId => VocabIds.ModuleId;

    public IEnumerable<McpTool> Tools =>
    [
        new("vocab_mistakes",
            "Words the user typed wrong on the cards since the last mistake note, the latest first (Forgot with nothing typed is " +
            "a word not learned yet, never listed). Each has all its mistakes, " +
            "oldest first (new: how many came after the last note): asked (word-to-meaning, meaning-to-word, listen, fill-gap, " +
            "type, pinyin), typed (what they typed), verdict (close or wrong), " +
            "pinyin_slip (meaning known, pinyin wrong), device (pc or phone) and at. Find the pattern across all of them (letters " +
            "swapped, a confusable word, the wrong tone, a component mixed up, the meaning taken for another) and write one " +
            "short note in Vietnamese with vocab_save_mistake_note: what goes wrong and a concrete way to remember it next time.",
            McpArgs.Schema(("limit", McpArgs.Number($"How many words at most (default {DefaultLimit})."), false)),
            (args, _) => Task.FromResult<object?>(Mistakes(args))) { ReadOnly = true },
        new("vocab_save_mistake_note",
            "Save the note on a word's mistakes (Vietnamese, two or three short sentences: what goes wrong, how to remember it). " +
            "It replaces the old note, shows with the answer on the cards, and the word leaves vocab_mistakes until the next mistake.",
            McpArgs.Schema(
                ("id", McpArgs.Text("The word's id or the word itself."), true),
                ("note", McpArgs.Text("The note, in Vietnamese."), true)),
            (args, _) => Task.FromResult<object?>(SaveNote(args))),
    ];

    private object Mistakes(JsonElement args)
    {
        var limit = Math.Clamp(McpArgs.Int(args, "limit") ?? DefaultLimit, 1, MaxLimit);
        var waiting = store.MistakesWaiting();
        return new
        {
            total = waiting.Count,
            words = waiting.Take(limit).Select(x => new
            {
                id = x.Word.Id,
                word = x.Word.Value.Text,
                language = x.Word.Value.Language == VocabLanguage.Chinese ? "chinese" : "english",
                phonetic = x.Word.Value.Phonetic,
                meaning = x.Word.Value.Meaning,
                mnemonic = NullIfEmpty(x.Word.Value.Mnemonic),
                confusables = x.Word.Value.Confusables.Count > 0 ? x.Word.Value.Confusables.Select(c => c.Word).ToList() : null,
                mistake_note = NullIfEmpty(x.Word.Value.MistakeNote),
                @new = x.New,
                mistakes = x.Mistakes.Select(r => new
                {
                    at = r.At,
                    asked = r.Asked,
                    typed = r.Typed,
                    verdict = r.Verdict,
                    pinyin_slip = r.PinyinSlip,
                    device = r.Device,
                }).ToList(),
            }).ToList(),
        };
    }

    private object SaveNote(JsonElement args)
    {
        var key = McpArgs.String(args, "id") ?? "";
        var note = (McpArgs.String(args, "note") ?? "").Trim();
        if (note.Length == 0) throw new McpToolException("note is empty.");
        var id = store.GetWord(key) is not null ? key : store.FindWord(key)?.Id ?? throw new McpToolException($"The user has no word {key}.");
        store.SaveMistakeNote(id, note);
        return new { saved = store.GetWord(id)!.Text, mistakes_left = store.MistakesWaiting().Count };
    }

    private static string? NullIfEmpty(string text) => text.Length > 0 ? text : null;
}

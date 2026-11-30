using Helm.Core.Sync;

namespace Helm.Modules.Vocab;

/// <summary>How well the user knows a word, from their quiz answers.</summary>
/// <param name="Level">0 (new, or forgotten last time) up to <see cref="VocabQuiz.TopLevel"/>: each "remembered" on or after the
/// due time moves it up one, a "forgot" drops it back to 0.</param>
/// <param name="Due">When to see it again (null for a new word: due now).</param>
/// <param name="ForgotAt">When each "forgot" was, oldest first.</param>
/// <param name="SlipAt">When each pinyin slip was (meaning known, pinyin typed wrong), oldest first.</param>
public sealed record VocabWordStats(int Level, int Remembered, int Forgot, DateTimeOffset? LastAnswer, DateTimeOffset? Due, IReadOnlyList<DateTimeOffset> ForgotAt,
    IReadOnlyList<DateTimeOffset> SlipAt)
{
    public static VocabWordStats New { get; } = new(0, 0, 0, null, null, [], []);

    /// <summary>"Forgot" answers after a moment (an agent's help): the ones that count towards a word being hard.</summary>
    public int ForgotSince(DateTimeOffset? since) => since is { } at ? ForgotAt.Count(f => f > at) : Forgot;

    /// <summary>Pinyin slips after a moment (an agent's pinyin help): the ones that ask for a way to remember the reading.</summary>
    public int SlipsSince(DateTimeOffset? since) => since is { } at ? SlipAt.Count(f => f > at) : SlipAt.Count;

    public bool IsNew => Remembered + Forgot == 0;

    public bool IsDue(DateTimeOffset now) => !IsNew && Due is { } due && due <= now;

    /// <summary>Known well enough to wait a week or more.</summary>
    public bool IsLearned => Level >= VocabQuiz.LearnedLevel;
}

/// <summary>What the Learn tab has for today.</summary>
public sealed record VocabDay(int Due, int New, int Learned, int Total);

/// <summary>
/// Spaced repetition: each word comes back when it is about to be forgotten. Remembering a word that is due doubles its
/// gap (1, 2, 4 … 128 days); forgetting it brings it back in 10 minutes and starts over, at most
/// <see cref="RelearnsPerDay"/> times a day, then tomorrow. The next word is the most overdue one, else a new one
/// (English or Chinese at random, then the most overdue or oldest of that language), else (all done for now) extra
/// practice, picked at random with the weaker words more often. While new words wait, every <see cref="NewEvery"/>th
/// card is one, even with words due, so a few words forgotten again and again never keep the rest of the words out
/// (Master 30/11). Only analyzed words take part (a pending one has no meaning to check yet), and none the user hid.
/// </summary>
public sealed class VocabQuiz(VocabStore store, Random? random = null)
{
    public const int TopLevel = 8;

    public const int LearnedLevel = 4;

    /// <summary>"I know this" puts a word here: back in a month.</summary>
    public const int KnownLevel = 6;

    /// <summary>A word forgotten this many times (since an agent last helped with it) is often forgotten.</summary>
    public const int HardForgets = 4;

    /// <summary>A Chinese word whose pinyin slipped this many times (since an agent last helped with it) gets a pinyin mnemonic.</summary>
    public const int PinyinSlips = 3;

    /// <summary>A pinyin slip brings the word back this soon (its level stays).</summary>
    public static readonly TimeSpan SlipAgain = TimeSpan.FromDays(1);

    /// <summary>A forgotten word comes back this soon.</summary>
    public static readonly TimeSpan Relearn = TimeSpan.FromMinutes(10);

    /// <summary>How many times a day a forgotten word comes back in <see cref="Relearn"/>; forgotten once more, it waits for tomorrow.</summary>
    public const int RelearnsPerDay = 3;

    /// <summary>While new words wait, one card in this many is a new word.</summary>
    public const int NewEvery = 3;

    /// <summary>A word answered within this time waits during extra practice.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromMinutes(10);

    private readonly Random _random = random ?? Random.Shared;

    /// <summary>The gap after reaching a level: 1 day at level 1, doubling up to 128 days.</summary>
    public static TimeSpan Interval(int level) => level <= 0 ? Relearn : TimeSpan.FromDays(Math.Pow(2, Math.Min(level, TopLevel) - 1));

    /// <summary>Relative chance during extra practice: a forgotten or new word is 8 times as likely as one known well.</summary>
    internal static double Weight(VocabWordStats stats) => stats.Level switch
    {
        0 => stats.IsNew ? 6 : 8,
        1 => 5,
        2 => 3,
        3 => 2,
        4 => 1,
        _ => 0.5,
    };

    public IReadOnlyDictionary<string, VocabWordStats> Stats()
    {
        var stats = new Dictionary<string, VocabWordStats>(StringComparer.Ordinal);
        foreach (var r in store.Reviews())
        {
            var s = stats.GetValueOrDefault(r.WordId) ?? VocabWordStats.New;
            if (!r.Remembered)
            {
                var day = store.Day(r.At);
                var today = s.ForgotAt.Count(f => store.Day(f) == day) + 1;
                var again = today > RelearnsPerDay ? store.NextDay(r.At) : r.At + Relearn;
                stats[r.WordId] = s with { Level = 0, Forgot = s.Forgot + 1, LastAnswer = r.At, Due = again, ForgotAt = [.. s.ForgotAt, r.At] };
                continue;
            }
            if (r.PinyinSlip)
            {
                // The meaning was there, the reading was not: no forget, no step up, back tomorrow.
                stats[r.WordId] = s with { Remembered = s.Remembered + 1, LastAnswer = r.At, Due = r.At + SlipAgain, SlipAt = [.. s.SlipAt, r.At] };
                continue;
            }
            if (r.Known)
            {
                var known = Math.Max(KnownLevel, s.Level);
                stats[r.WordId] = s with { Level = known, Remembered = s.Remembered + 1, LastAnswer = r.At, Due = r.At + Interval(known) };
                continue;
            }
            // Remembered before it was due (extra practice): it counts, but the gap does not grow.
            var onTime = s.Due is not { } due || r.At >= due;
            var level = onTime ? Math.Min(TopLevel, s.Level + 1) : Math.Max(1, s.Level);
            stats[r.WordId] = s with { Level = level, Remembered = s.Remembered + 1, LastAnswer = r.At, Due = r.At + Interval(level) };
        }
        return stats;
    }

    public VocabWordStats StatsOf(string wordId) => Stats().GetValueOrDefault(wordId) ?? VocabWordStats.New;

    /// <summary>Forgotten <see cref="HardForgets"/> times or more since an agent last helped with it.</summary>
    public static bool IsHard(VocabWord word, VocabWordStats stats) => word.IsAnalyzed && stats.ForgotSince(word.HelpedAt) >= HardForgets;

    /// <summary>A Chinese word whose pinyin slipped <see cref="PinyinSlips"/> times or more since an agent last helped with its reading.</summary>
    public static bool IsSlipping(VocabWord word, VocabWordStats stats) =>
        word.IsAnalyzed && word.Language == VocabLanguage.Chinese && stats.SlipsSince(word.PinyinHelpedAt) >= PinyinSlips;

    /// <summary>The Chinese words whose pinyin keeps slipping (hidden ones aside), the most slipped first.</summary>
    public IReadOnlyList<SyncedItem<VocabWord>> SlippingWords()
    {
        var stats = Stats();
        return store.Words()
            .Where(w => !w.Value.Hidden && stats.GetValueOrDefault(w.Id) is { } s && IsSlipping(w.Value, s))
            .OrderByDescending(w => stats[w.Id].SlipsSince(w.Value.PinyinHelpedAt)).ToList();
    }

    /// <summary>The words the user keeps forgetting (hidden ones aside), the most forgotten first.</summary>
    public IReadOnlyList<SyncedItem<VocabWord>> HardWords()
    {
        var stats = Stats();
        return store.Words()
            .Where(w => !w.Value.Hidden && stats.GetValueOrDefault(w.Id) is { } s && IsHard(w.Value, s))
            .OrderByDescending(w => stats[w.Id].ForgotSince(w.Value.HelpedAt)).ToList();
    }

    /// <summary>The words on the cards: analyzed and not hidden.</summary>
    private List<SyncedItem<VocabWord>> Learnable() => store.Words().Where(w => w.Value.IsAnalyzed && !w.Value.Hidden).ToList();

    /// <summary>How many words are due, new and learned now (hidden ones aside).</summary>
    public VocabDay Today()
    {
        var words = Learnable();
        var stats = Stats();
        var now = store.Now;
        var all = words.Select(w => stats.GetValueOrDefault(w.Id) ?? VocabWordStats.New).ToList();
        return new VocabDay(all.Count(s => s.IsDue(now)), all.Count(s => s.IsNew), all.Count(s => s.IsLearned), all.Count);
    }

    /// <summary>The words of one language, picked at random among the languages these words have.</summary>
    private List<SyncedItem<VocabWord>> OneLanguage(List<SyncedItem<VocabWord>> words)
    {
        var languages = words.Select(w => w.Value.Language).Distinct().ToList();
        if (languages.Count < 2) return words;
        var language = languages[_random.Next(languages.Count)];
        return words.Where(w => w.Value.Language == language).ToList();
    }

    /// <summary>The answers given since the last first answer to a word (a new word's card); all of them when none was.</summary>
    private int AnswersSinceNewWord()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var since = 0;
        foreach (var r in store.Reviews()) since = seen.Add(r.WordId) ? 0 : since + 1;
        return since;
    }

    /// <summary>The next word, never <paramref name="except"/> unless it is the only one; null when no word is analyzed yet.</summary>
    public SyncedItem<VocabWord>? Next(string? except = null)
    {
        var words = Learnable();
        if (words.Count == 0) return null;
        if (words.Count > 1) words.RemoveAll(w => w.Id == except);
        var stats = Stats();
        var now = store.Now;
        VocabWordStats Of(SyncedItem<VocabWord> w) => stats.GetValueOrDefault(w.Id) ?? VocabWordStats.New;

        // 1. The most overdue word, 2. else a word never answered, the oldest first (the order they were added); a new word
        // also takes every NewEvery-th card while words are due. In both, English and Chinese are picked at random
        // first, so a run of words added in one language does not hide the other.
        var due = OneLanguage(words.Where(w => Of(w).IsDue(now)).ToList()).MinBy(w => Of(w).Due);
        var fresh = OneLanguage(words.Where(w => Of(w).IsNew).ToList())
            .OrderBy(w => w.Value.CreatedAt).ThenBy(w => w.Id, StringComparer.Ordinal).FirstOrDefault();
        if (due is not null && (fresh is null || AnswersSinceNewWord() < NewEvery - 1)) return due;
        if (fresh is not null) return fresh;
        // 3. All done for now: extra practice, weaker words more often.
        var weights = words.Select(w =>
        {
            var s = Of(w);
            var weight = Weight(s);
            return s.LastAnswer is { } at && now - at < Rest ? weight * 0.1 : weight;
        }).ToList();
        var roll = _random.NextDouble() * weights.Sum();
        for (var i = 0; i < words.Count; i++)
        {
            roll -= weights[i];
            if (roll < 0) return words[i];
        }
        return words[^1];
    }
}

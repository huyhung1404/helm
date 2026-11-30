using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Helm.Modules.Vocab;

/// <summary>What the front of a card asks for.</summary>
public enum VocabCardMode
{
    /// <summary>The word: say its meaning.</summary>
    WordToMeaning,
    /// <summary>The meaning: say the word (harder, and what writing and speaking need).</summary>
    MeaningToWord,
    /// <summary>Only its sound: say the word and its meaning.</summary>
    Listen,
    /// <summary>An example sentence with the word hidden, and its translation: say the missing word.</summary>
    FillGap,
    /// <summary>Each card one of the others, at random (Listen and FillGap only where they can be).</summary>
    Mixed,
    /// <summary>The meaning: type the word (spelling; Chinese: the characters or the pinyin), Helm checks it.</summary>
    Type,
}

/// <summary>How the Learn tab's cards are asked.</summary>
/// <param name="Mode">The kind of card.</param>
/// <param name="AutoSay">Say the word when its meaning is shown.</param>
/// <param name="TypePinyin">A Chinese word's card asks for its pinyin before the answer (tones optional).</param>
public sealed record VocabCardOptions(VocabCardMode Mode, bool AutoSay, bool TypePinyin = false)
{
    public static VocabCardOptions Default { get; } = new(VocabCardMode.WordToMeaning, false);
}

/// <summary>
/// The guessing card: the front asks (the word, its meaning, its sound or a sentence with a gap); a tap shows everything
/// with "Remembered" and "Forgot", and the answer picks the next word. Used on the Learn tab and by the PC pop-up. UI
/// thread only.
/// </summary>
/// <param name="explain">Builds the word's tree, shown with the meaning (the Learn tab); null shows none (the pop-up).</param>
/// <param name="voice">Says the word (the speaker button); null hides it.</param>
/// <param name="options">The Learn tab's settings, read for each card; null asks word → meaning.</param>
public sealed partial class VocabCardViewModel(VocabStore store, VocabQuiz quiz, Func<string, VocabWord, VocabWordDetailViewModel>? explain = null,
    VocabVoice? voice = null, Func<VocabCardOptions>? options = null, Random? random = null) : ObservableObject
{
    private readonly Random _random = random ?? Random.Shared;
    private string? _wordId;
    private VocabWord? _word;
    private VocabWordStats _stats = VocabWordStats.New;

    [ObservableProperty] private bool _hasWord;
    [ObservableProperty] private bool _isRevealed;
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private string _phonetic = "";
    [ObservableProperty] private string _hanViet = "";
    [ObservableProperty] private string _traditional = "";
    [ObservableProperty] private string _meaning = "";
    [ObservableProperty] private string _explanation = "";
    [ObservableProperty] private string _partsText = "";
    [ObservableProperty] private string _levelText = "";
    [ObservableProperty] private VocabWordInfo? _info;

    // The front, as this card asks it.
    [ObservableProperty] private VocabCardMode _mode;
    [ObservableProperty] private string _frontText = "";
    [ObservableProperty] private string _frontHint = "";
    [ObservableProperty] private string _frontNote = "";

    // Typing the word (Type cards): what was typed, and how it compares once checked.
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(CheckCommand))] private string _typed = "";
    [ObservableProperty] private VocabAnswerResult? _typedResult;

    /// <summary>The user keeps forgetting this word (an agent is asked for a new way to remember it).</summary>
    [ObservableProperty] private bool _isHard;

    /// <summary>An agent wrote a new way to remember it in the last week.</summary>
    [ObservableProperty] private bool _isNewlyHelped;

    /// <summary>A Chinese word whose pinyin keeps slipping (an agent is asked for a way to remember the reading).</summary>
    [ObservableProperty] private bool _isSlipping;

    /// <summary>Chinese: how to remember the reading (an agent's), shown with the answer.</summary>
    [ObservableProperty] private string _pinyinMnemonic = "";

    /// <summary>An agent's note on what the user gets wrong with this word and how to remember it (shown with the answer).</summary>
    [ObservableProperty] private string _mistakeNote = "";

    /// <summary>Cards answered since the page opened, and how many of them were remembered.</summary>
    [ObservableProperty] private int _answeredCount;
    [ObservableProperty] private int _rememberedCount;

    /// <summary>Each part with its meaning and pieces ("补 · vá, bù ← 衤 áo + 卜 (âm)"), shown with the meaning.</summary>
    [ObservableProperty] private IReadOnlyList<string> _partLines = [];

    /// <summary>Show the YouGlish button (a setting).</summary>
    [ObservableProperty] private bool _showYouGlish = true;

    public bool CanSay => voice?.CanSay == true;

    /// <summary>How the word is built (its tree and the tapped part), once the meaning is shown.</summary>
    [ObservableProperty] private VocabWordDetailViewModel? _explanationTree;

    public bool HasExplanationTree => ExplanationTree is not null;

    public bool HasParts => PartLines.Count > 0;

    public bool IsChinese => _word?.Language == VocabLanguage.Chinese;

    /// <summary>The front is the word itself (shown large); the other modes show it once revealed.</summary>
    public bool FrontIsWord => Mode == VocabCardMode.WordToMeaning;

    public bool FrontIsListen => Mode == VocabCardMode.Listen;

    /// <summary>The front is a meaning or a sentence: written smaller than a word.</summary>
    public bool FrontIsText => Mode is VocabCardMode.MeaningToWord or VocabCardMode.FillGap or VocabCardMode.Type;

    /// <summary>The front has a box to type the word in.</summary>
    public bool FrontIsType => Mode == VocabCardMode.Type;

    /// <summary>This card asks for the Chinese word's pinyin (the setting is on), whatever its kind.</summary>
    public bool AsksPinyin { get; private set; }

    /// <summary>The box to type in is open: a Type card, or a Chinese card asking its pinyin, before its answer.</summary>
    public bool IsTyping => (FrontIsType || AsksPinyin) && !IsRevealed;

    /// <summary>What the box asks for.</summary>
    public string TypePrompt => AsksPinyin ? "Type its pinyin (tones optional)" : "Type the word";

    public bool HasAnswer => TypedResult is not null;

    public IReadOnlyList<VocabAnswerPiece> AnswerPieces => TypedResult?.Pieces ?? [];

    public string AnswerMessage => TypedResult?.Message ?? "";

    public bool AnswerIsCorrect => TypedResult?.Verdict == VocabAnswerVerdict.Correct;

    public bool AnswerIsClose => TypedResult?.Verdict == VocabAnswerVerdict.Close;

    public bool AnswerIsWrong => TypedResult?.Verdict == VocabAnswerVerdict.Wrong;

    /// <summary>The phone's short verdict on a typed pinyin, said with the right reading: "tones slipped, it is bǔ jiù".</summary>
    public string PinyinVerdictText => !AsksPinyin || TypedResult is not { } result ? "" : result.Verdict switch
    {
        VocabAnswerVerdict.Correct => $"right, {Phonetic}",
        VocabAnswerVerdict.Close => $"tones slipped, it is {Phonetic}",
        _ => Typed.Any(VocabText.IsHan) ? $"that is the character, its sound is {Phonetic}" : $"not quite, it is {Phonetic}",
    };

    partial void OnTypedResultChanged(VocabAnswerResult? value)
    {
        OnPropertyChanged(nameof(HasAnswer));
        OnPropertyChanged(nameof(AnswerPieces));
        OnPropertyChanged(nameof(AnswerMessage));
        OnPropertyChanged(nameof(AnswerIsCorrect));
        OnPropertyChanged(nameof(AnswerIsClose));
        OnPropertyChanged(nameof(AnswerIsWrong));
        OnPropertyChanged(nameof(PinyinVerdictText));
        OnPropertyChanged(nameof(SuggestsRemembered));
        OnPropertyChanged(nameof(SuggestsForgot));
        OnAnswerLabelsChanged();
    }

    public bool HasFrontNote => FrontNote.Length > 0;

    public bool HasPinyinMnemonic => PinyinMnemonic.Length > 0;

    public bool HasMistakeNote => MistakeNote.Length > 0;

    partial void OnMistakeNoteChanged(string value) => OnPropertyChanged(nameof(HasMistakeNote));

    partial void OnPinyinMnemonicChanged(string value) => OnPropertyChanged(nameof(HasPinyinMnemonic));

    /// <summary>"3 done · 2 remembered", or "No cards yet".</summary>
    public string RoundText => AnsweredCount == 0 ? "No cards yet" : $"{AnsweredCount} done · {RememberedCount} remembered";

    partial void OnAnsweredCountChanged(int value) => OnPropertyChanged(nameof(RoundText));

    partial void OnRememberedCountChanged(int value) => OnPropertyChanged(nameof(RoundText));

    /// <summary>What the card asks, shown as its label: "Word → meaning", "Type its pinyin"…</summary>
    public string KindText => AsksPinyin ? "Type its pinyin" : Mode switch
    {
        VocabCardMode.MeaningToWord => "Meaning → word",
        VocabCardMode.Listen => "Listen → word",
        VocabCardMode.FillGap => "Fill the gap",
        VocabCardMode.Type => "Type the word",
        _ => "Word → meaning",
    };

    /// <summary>
    /// The typed pinyin was wrong (or only its tones): if the meaning was there, "Remembered" records a pinyin slip, not a
    /// forget. A Chinese card's buttons answer for the meaning only.
    /// </summary>
    public bool PinyinSlipped => AsksPinyin && TypedResult?.Verdict is VocabAnswerVerdict.Close or VocabAnswerVerdict.Wrong;

    /// <summary>"Forgot", or "Forgot the meaning" on a card that asked the pinyin.</summary>
    public string ForgotText => AsksPinyin ? "Forgot the meaning" : "Forgot";

    /// <summary>"Remembered", or "Knew the meaning" on a card that asked the pinyin.</summary>
    public string RememberedText => AsksPinyin ? "Knew the meaning" : "Remembered";

    /// <summary>When a forgotten word comes back.</summary>
    public string ForgotHint => "again " + VocabFormat.In(VocabQuiz.Relearn);

    /// <summary>When the word comes back if remembered: "next in 8 days", or after a pinyin slip "pinyin slip · back tomorrow".</summary>
    public string RememberedHint
    {
        get
        {
            if (PinyinSlipped) return "pinyin slip · back " + VocabFormat.In(VocabQuiz.SlipAgain);
            var onTime = _stats.Due is not { } due || store.Now >= due;
            var level = onTime ? Math.Min(VocabQuiz.TopLevel, _stats.Level + 1) : Math.Max(1, _stats.Level);
            return "next " + VocabFormat.In(VocabQuiz.Interval(level));
        }
    }

    /// <summary>Under the typed pinyin's verdict: what the two buttons now mean.</summary>
    public string VerdictHint => !AsksPinyin || TypedResult is null ? ""
        : PinyinSlipped ? "Only the pinyin slipped? Press “Knew the meaning”: a pinyin slip never counts as forgetting the word."
        : "Now: did you know the meaning?";

    public bool HasVerdictHint => VerdictHint.Length > 0;

    private void OnAnswerLabelsChanged()
    {
        OnPropertyChanged(nameof(KindText));
        OnPropertyChanged(nameof(PinyinSlipped));
        OnPropertyChanged(nameof(ForgotText));
        OnPropertyChanged(nameof(RememberedText));
        OnPropertyChanged(nameof(RememberedHint));
        OnPropertyChanged(nameof(VerdictHint));
        OnPropertyChanged(nameof(HasVerdictHint));
    }

    /// <summary>After revealing a card that did not show the word, the word comes up large.</summary>
    public bool ShowsWordOnReveal => IsRevealed && !FrontIsWord;

    partial void OnPartLinesChanged(IReadOnlyList<string> value) => OnPropertyChanged(nameof(HasParts));

    partial void OnExplanationTreeChanged(VocabWordDetailViewModel? value) => OnPropertyChanged(nameof(HasExplanationTree));

    partial void OnModeChanged(VocabCardMode value)
    {
        OnPropertyChanged(nameof(FrontIsWord));
        OnPropertyChanged(nameof(FrontIsListen));
        OnPropertyChanged(nameof(FrontIsText));
        OnPropertyChanged(nameof(FrontIsType));
        OnPropertyChanged(nameof(IsTyping));
        OnPropertyChanged(nameof(ShowsWordOnReveal));
        OnPropertyChanged(nameof(KindText));
    }

    partial void OnFrontNoteChanged(string value) => OnPropertyChanged(nameof(HasFrontNote));

    partial void OnIsRevealedChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowsWordOnReveal));
        OnPropertyChanged(nameof(IsTyping));
    }

    /// <summary>Raised after an answer is recorded (the PC pop-up closes on it).</summary>
    public event EventHandler? Answered;

    /// <summary>Raised with the word's text after the user hid it from the cards.</summary>
    public event EventHandler<string>? WordHidden;

    /// <summary>The word on the card; null when there is none.</summary>
    public string? WordId => _wordId;

    /// <summary>The pop-up cards' "Full details": everything known about the word, by section (built when asked).</summary>
    public IReadOnlyList<VocabDetailSection> Details() => _word is null ? [] : VocabCardDetails.Build(store, _word);

    /// <summary>The typed word was right: the card suggests Remembered (not on pinyin cards: the pinyin says nothing of the meaning).</summary>
    public bool SuggestsRemembered => !AsksPinyin && TypedResult?.Verdict == VocabAnswerVerdict.Correct;

    /// <summary>The typed word was wrong: the card suggests Forgot (not on pinyin cards: a wrong pinyin is a slip, not a forget).</summary>
    public bool SuggestsForgot => !AsksPinyin && TypedResult?.Verdict == VocabAnswerVerdict.Wrong;

    /// <summary>Shows a word picked by the quiz (another than the one shown); false when no word is analyzed yet.</summary>
    public bool ShowNext()
    {
        var next = quiz.Next(except: _wordId);
        Show(next?.Id, next?.Value);
        return next is not null;
    }

    /// <summary>Shows this word, the answer hidden.</summary>
    public void Show(string? id, VocabWord? word)
    {
        _wordId = word is null ? null : id;
        _word = word;
        ExplanationTree = null;
        HasWord = word is not null;
        IsRevealed = false;
        Text = word?.Text ?? "";
        Phonetic = word?.Phonetic ?? "";
        HanViet = word?.HanViet ?? "";
        Traditional = word?.Traditional ?? "";
        Meaning = word?.Meaning ?? "";
        Explanation = word?.Explanation ?? "";
        Info = word is null ? null : new VocabWordInfo(word);
        // "补 (衤 + 卜) + 救 (求 + 攵)": two levels, as a reminder of how the word is built.
        PartsText = word is null ? "" : VocabTree.Outline(store, word);
        PartLines = word is null ? [] : VocabTree.Lines(store, word);
        var stats = id is null ? VocabWordStats.New : quiz.StatsOf(id);
        _stats = stats;
        LevelText = id is null ? "" : VocabFormat.Level(stats, store.Now);
        IsHard = word is not null && VocabQuiz.IsHard(word, stats);
        IsSlipping = word is not null && VocabQuiz.IsSlipping(word, stats);
        PinyinMnemonic = word?.PinyinMnemonic ?? "";
        MistakeNote = word?.MistakeNote ?? "";
        IsNewlyHelped = word?.HelpedAt is { } helped && store.Now - helped < TimeSpan.FromDays(7);
        OnPropertyChanged(nameof(IsChinese));
        AskFront(word);
    }

    /// <summary>Asks the same word again the way the settings now say (the mode changed), unless its answer is shown.</summary>
    public void AskAgain()
    {
        if (!IsRevealed) AskFront(_word);
    }

    /// <summary>Picks how this card asks (in Mixed mode, at random among the ways this word can be asked).</summary>
    private void AskFront(VocabWord? word)
    {
        var wanted = (options?.Invoke() ?? VocabCardOptions.Default).Mode;
        var cloze = word is null ? null : VocabCloze.Make(word);
        var mode = wanted;
        if (wanted == VocabCardMode.Mixed)
        {
            var ways = new List<VocabCardMode> { VocabCardMode.WordToMeaning, VocabCardMode.MeaningToWord };
            if (CanSay) ways.Add(VocabCardMode.Listen);
            if (cloze is not null) ways.Add(VocabCardMode.FillGap);
            ways.Add(VocabCardMode.Type);
            mode = ways[_random.Next(ways.Count)];
        }
        // A word without a sentence to hide it in, or no voice to say it: asked the usual way.
        if (mode == VocabCardMode.FillGap && cloze is null || mode == VocabCardMode.Listen && !CanSay) mode = VocabCardMode.WordToMeaning;
        var asksPinyin = word is { Language: VocabLanguage.Chinese, Phonetic.Length: > 0 } && (options?.Invoke() ?? VocabCardOptions.Default).TypePinyin;
        if (asksPinyin != AsksPinyin)
        {
            AsksPinyin = asksPinyin;
            OnPropertyChanged(nameof(AsksPinyin));
            OnPropertyChanged(nameof(TypePrompt));
        }
        OnAnswerLabelsChanged();
        Mode = mode;
        OnPropertyChanged(nameof(IsTyping));
        Typed = "";
        TypedResult = null;
        (FrontText, FrontHint, FrontNote) = asksPinyin ? mode switch
        {
            // Chinese, reading practised: every kind of card asks for the pinyin.
            VocabCardMode.Type or VocabCardMode.MeaningToWord => (Meaning, "Which word means this? Type its pinyin (no tones is fine), then Enter.", ""),
            VocabCardMode.Listen => ("", "Play it, then type its pinyin (no tones is fine).", ""),
            VocabCardMode.FillGap => (cloze!.Value.Sentence, "Which word fills the gap? Type its pinyin (no tones is fine).", cloze.Value.Translation),
            _ => (Text, "How is it read? Type its pinyin (no tones is fine), then Enter.", ""),
        } : mode switch
        {
            VocabCardMode.Type => (Meaning, IsChinese ? "Type the word: its characters or its pinyin (tones as marks or numbers), then Enter." : "Type the word, then Enter.", ""),
            VocabCardMode.MeaningToWord => (Meaning, "Which word means this? Say it, then check.", ""),
            VocabCardMode.Listen => ("", "Play it, then say the word and its meaning.", ""),
            VocabCardMode.FillGap => (cloze!.Value.Sentence, "Which word fills the gap? Say it, then check.", cloze.Value.Translation),
            _ => (Text, "Say the meaning in your head, then check.", ""),
        };
    }

    [RelayCommand]
    private void Reveal()
    {
        IsRevealed = HasWord;
        if (!IsRevealed) return;
        if (explain is not null && _wordId is { } id && _word is { } word && word.Parts.Count > 0) ExplanationTree = explain(id, word);
        if (options?.Invoke().AutoSay == true && Mode != VocabCardMode.Listen) _ = SayAsync();
    }

    private bool CanCheck() => Typed.Trim().Length > 0;

    /// <summary>Checks the typed word (Type cards) and shows the answer.</summary>
    [RelayCommand(CanExecute = nameof(CanCheck))]
    private void Check()
    {
        if (_word is null || IsRevealed) return;
        TypedResult = AsksPinyin ? VocabAnswer.CheckPinyin(_word, Typed) : VocabAnswer.Check(_word, Typed);
        Reveal();
    }

    /// <summary>"I know this": it was known already, back in a month; the next word comes up.</summary>
    [RelayCommand]
    private void Know()
    {
        if (_wordId is null) return;
        store.RecordKnown(_wordId);
        Answered?.Invoke(this, EventArgs.Empty);
        ShowNext();
    }

    /// <summary>Leaves the word out of the cards, the pop-up and the bubble (Words → Hidden shows it again).</summary>
    [RelayCommand]
    private void Hide()
    {
        if (_wordId is null || _word is null) return;
        var text = _word.Text;
        store.SetHidden(_wordId, true);
        WordHidden?.Invoke(this, text);
        ShowNext();
    }

    [RelayCommand]
    private Task SayAsync() => _word is { } word && voice is not null ? voice.SayAsync(word.Text, word.Language) : Task.CompletedTask;

    [RelayCommand]
    private void YouGlish()
    {
        if (_word is { } word) voice?.OpenYouGlish(word.Text, word.Language);
    }

    [RelayCommand]
    private void Remembered() => Answer(true);

    [RelayCommand]
    private void Forgot() => Answer(false);

    /// <summary>Another word without answering this one.</summary>
    [RelayCommand]
    private void Skip() => ShowNext();

    /// <summary>How this card asked and what was typed on it, kept with the answer for an agent to read.</summary>
    private VocabAttempt Attempt() => new(
        AsksPinyin ? "pinyin" : Mode switch
        {
            VocabCardMode.MeaningToWord => "meaning-to-word",
            VocabCardMode.Listen => "listen",
            VocabCardMode.FillGap => "fill-gap",
            VocabCardMode.Type => "type",
            _ => "word-to-meaning",
        },
        TypedResult is null ? "" : Typed.Trim(),
        TypedResult?.Verdict switch
        {
            VocabAnswerVerdict.Correct => "correct",
            VocabAnswerVerdict.Close => "close",
            VocabAnswerVerdict.Wrong => "wrong",
            _ => "",
        });

    private void Answer(bool remembered)
    {
        if (_wordId is null || !IsRevealed) return;
        store.Record(_wordId, remembered, pinyinSlip: remembered && PinyinSlipped, Attempt());
        AnsweredCount++;
        if (remembered) RememberedCount++;
        Answered?.Invoke(this, EventArgs.Empty);
        ShowNext();
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Helm.Core.Deploy;

namespace Helm.Deploy.Ui;

public enum ReleaseSetupStage
{
    /// <summary>No token: paste one, draw a pattern, draw it again.</summary>
    Setup,
    /// <summary>A token is sealed: its details, change the pattern, forget it.</summary>
    Ready,
    /// <summary>Changing the pattern: the current one, then the new one twice.</summary>
    Change,
}

/// <summary>
/// General → Phát hành for one gate (the real repository, or the test repository of developer mode): set the token up
/// behind a pattern, see when it expires, change the pattern, forget the token.
/// </summary>
public sealed partial class ReleaseSetupModel : ObservableObject
{
    private readonly ReleaseGate _gate;
    private readonly Func<DateTimeOffset> _now;
    private IReadOnlyList<int>? _first;
    private IReadOnlyList<int>? _current;

    public ReleaseSetupModel(ReleaseGate gate, Func<DateTimeOffset>? clock = null)
    {
        _gate = gate;
        _now = clock ?? (() => DateTimeOffset.Now);
        Restart();
    }

    public string Repository => _gate.Repository;

    public bool Sandbox => _gate.Sandbox;

    public string Heading => Sandbox ? "Repo thử (chế độ dev)" : "Token phát hành";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSetup), nameof(IsReady), nameof(IsChange), nameof(ShowsGrid))]
    private ReleaseSetupStage _stage;

    public bool IsSetup => Stage == ReleaseSetupStage.Setup;

    public bool IsReady => Stage == ReleaseSetupStage.Ready;

    public bool IsChange => Stage == ReleaseSetupStage.Change;

    public bool ShowsGrid => !IsReady;

    /// <summary>The pasted token (Setup). Cleared once sealed.</summary>
    [ObservableProperty]
    private string _token = "";

    /// <summary>What the grid asks for now ("1 · Vẽ hình mới", …).</summary>
    [ObservableProperty]
    private string _step = "";

    [ObservableProperty]
    private string _message = "";

    [ObservableProperty]
    private bool _messageIsProblem;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _details = "";

    /// <summary>Asking "forget the token?" (a second press forgets).</summary>
    [ObservableProperty]
    private bool _confirmForget;

    /// <summary>Raised when the grid should show the last stroke as right (true) or wrong (false).</summary>
    public event EventHandler<bool>? Verdict;

    public void Restart()
    {
        _first = null;
        _current = null;
        ConfirmForget = false;
        Message = "";
        if (_gate.IsConfigured)
        {
            Stage = ReleaseSetupStage.Ready;
            Details = Describe();
        }
        else
        {
            Stage = ReleaseSetupStage.Setup;
            Step = "Dán token rồi vẽ hình mới (ít nhất 6 chấm).";
        }
    }

    [RelayCommand]
    private void StartChange()
    {
        Stage = ReleaseSetupStage.Change;
        _first = null;
        _current = null;
        Step = "Vẽ hình hiện tại.";
        Say("", false);
    }

    [RelayCommand]
    private void Cancel() => Restart();

    [RelayCommand]
    private void Forget()
    {
        if (!ConfirmForget)
        {
            ConfirmForget = true;
            return;
        }
        _gate.Forget();
        Restart();
        Say("Đã xoá token khỏi máy này. Thu hồi nó trên GitHub nữa nếu không dùng.", false);
    }

    /// <summary>A stroke ended on the grid; <paramref name="injected"/>: a program moved the mouse meanwhile.</summary>
    public async Task DrawnAsync(IReadOnlyList<int> dots, bool injected)
    {
        if (IsBusy) return;
        if (injected)
        {
            Fail("Có thao tác chuột do phần mềm tạo ra: vẽ lại bằng tay.");
            return;
        }
        switch (Stage)
        {
            case ReleaseSetupStage.Setup:
                await SetupStrokeAsync(dots);
                break;
            case ReleaseSetupStage.Change:
                await ChangeStrokeAsync(dots);
                break;
        }
    }

    private async Task SetupStrokeAsync(IReadOnlyList<int> dots)
    {
        if (_first is null)
        {
            if (string.IsNullOrWhiteSpace(Token))
            {
                Fail("Dán token vào trước.");
                return;
            }
            if (UnlockPattern.Weakness(dots) is { } weak)
            {
                Fail(weak);
                return;
            }
            _first = dots;
            Verdict?.Invoke(this, true);
            Step = "Vẽ lại hình đó một lần nữa.";
            Say("", false);
            return;
        }
        if (!dots.SequenceEqual(_first))
        {
            _first = null;
            Step = "Dán token rồi vẽ hình mới (ít nhất 6 chấm).";
            Fail("Hai lần vẽ khác nhau. Vẽ lại từ đầu.");
            return;
        }
        IsBusy = true;
        Say("Đang kiểm tra token với GitHub và khoá nó lại…", false);
        try
        {
            var problem = await _gate.SetUpAsync(Token, dots);
            if (problem is not null)
            {
                _first = null;
                Step = "Dán token rồi vẽ hình mới (ít nhất 6 chấm).";
                Fail(problem);
                return;
            }
            Token = "";
            Verdict?.Invoke(this, true);
            Restart();
            Say("Xong. Từ giờ mỗi lô chỉ cần vẽ hình này một lần.", false);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ChangeStrokeAsync(IReadOnlyList<int> dots)
    {
        if (_current is null)
        {
            _current = dots;
            Verdict?.Invoke(this, true);
            Step = "Vẽ hình mới (ít nhất 6 chấm).";
            Say("", false);
            return;
        }
        if (_first is null)
        {
            if (UnlockPattern.Weakness(dots) is { } weak)
            {
                Fail(weak);
                return;
            }
            _first = dots;
            Verdict?.Invoke(this, true);
            Step = "Vẽ lại hình mới một lần nữa.";
            return;
        }
        if (!dots.SequenceEqual(_first))
        {
            _first = null;
            Step = "Vẽ hình mới (ít nhất 6 chấm).";
            Fail("Hai lần vẽ khác nhau.");
            return;
        }
        IsBusy = true;
        Say("Đang khoá lại token bằng hình mới…", false);
        try
        {
            var result = await _gate.Store.ChangePatternAsync(_current, dots);
            switch (result.Outcome)
            {
                case UnlockOutcome.Opened:
                    Verdict?.Invoke(this, true);
                    Restart();
                    Say("Đã đổi hình.", false);
                    break;
                case UnlockOutcome.Wiped or UnlockOutcome.Missing:
                    Restart();
                    Fail("Sai hình hiện tại quá 5 lần: token đã bị xoá. Dán lại token.");
                    break;
                default:
                    _current = null;
                    _first = null;
                    Step = "Vẽ hình hiện tại.";
                    Fail(result.Outcome == UnlockOutcome.Waiting
                        ? $"Hình hiện tại sai. Đợi tới {result.WaitUntil!.Value.ToLocalTime():HH:mm:ss}."
                        : $"Hình hiện tại sai. Còn {result.TriesLeft} lần.");
                    break;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string Describe()
    {
        if (_gate.Store.Info() is not { } info) return "";
        var lines = new List<string> { $"Repo: {info.Repository}", $"Đặt lúc {info.SavedAt.ToLocalTime():dd/MM/yyyy HH:mm}" };
        if (info.ExpiresAt is { } expires)
        {
            var days = (int)Math.Floor((expires - _now()).TotalDays);
            lines.Add(days < 0 ? "Token ĐÃ HẾT HẠN: tạo token mới rồi dán lại."
                : days <= 7 ? $"Token hết hạn sau {days} ngày ({expires.ToLocalTime():dd/MM/yyyy}): tạo token mới sớm."
                : $"Token hết hạn {expires.ToLocalTime():dd/MM/yyyy} (còn {days} ngày).");
        }
        if (info.Failures > 0) lines.Add($"Đã vẽ sai {info.Failures} lần liền (sai {ReleaseTokenStore.MaxTries} lần thì token bị xoá).");
        return string.Join('\n', lines);
    }

    private void Fail(string text)
    {
        Say(text, true);
        Verdict?.Invoke(this, false);
    }

    private void Say(string text, bool problem)
    {
        Message = text;
        MessageIsProblem = problem;
    }
}

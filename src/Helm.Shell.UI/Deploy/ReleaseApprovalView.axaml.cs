using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Helm.Core.Deploy;
using Helm.Core.Ui;

namespace Helm.Deploy.Ui;

/// <summary>
/// Shows a batch and takes the pattern (see the XAML). A stroke drawn while a program moved the mouse is refused before
/// it is tried (<see cref="IHandInputGuard"/>), so it costs no try. <see cref="Finished"/> gives the open batch, or
/// null when cancelled (X, Escape, closing the window) or when the token was wiped.
/// </summary>
public partial class ReleaseApprovalView : UserControl
{
    private readonly ReleaseApprovalModel _model;
    private readonly IHandInputGuard? _guard;
    private IHandInputWatch? _watch;
    private bool _done;

    public ReleaseApprovalView() : this(null!, null)
    {
    }

    public ReleaseApprovalView(ReleaseApprovalModel model, IHandInputGuard? guard)
    {
        _model = model;
        _guard = guard;
        DataContext = model;
        InitializeComponent();
        PortColours.Tint(this);
        model?.SayDefault();
        CloseButton.Click += (_, _) => Finish(null);
        Pattern.Started += (_, _) =>
        {
            _watch?.Dispose();
            _watch = _guard?.Watch();
        };
        Pattern.Completed += async (_, dots) => await OnDrawnAsync(dots);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Finish(null);
        }, RoutingStrategies.Tunnel);
        Card.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            DragRequested?.Invoke(this, e);
        };
        DetachedFromVisualTree += (_, _) => _watch?.Dispose();
    }

    /// <summary>The prompt is over: the open batch, or null.</summary>
    public event EventHandler<ReleaseSession?>? Finished;

    /// <summary>The card (not the grid) was pressed: the window may move with the mouse.</summary>
    public event EventHandler<PointerPressedEventArgs>? DragRequested;

    /// <summary>Tries a stroke (the grid calls it; tests call it with dots).</summary>
    internal async Task OnDrawnAsync(IReadOnlyList<int> dots)
    {
        var injected = _watch?.SawInjected == true;
        _watch?.Dispose();
        _watch = null;
        if (injected)
        {
            _model.Say("Có thao tác chuột do phần mềm tạo ra trong lúc vẽ: Helm không nhận hình này. Vẽ lại bằng tay.", true);
            Pattern.ShowWrong();
            return;
        }
        if (dots.Count < UnlockPattern.MinimumDots)
        {
            _model.Say($"Nối ít nhất {UnlockPattern.MinimumDots} chấm.", true);
            Pattern.ShowWrong();
            return;
        }
        Pattern.State = PatternLockState.Busy;
        _model.Say("Đang mở khoá…", false);
        var answer = await _model.Request.TryAsync(dots);
        switch (answer.Outcome)
        {
            case UnlockOutcome.Opened when answer.Session is not null:
                Pattern.State = PatternLockState.Right;
                _model.Say("Đã mở lô.", false);
                Finish(answer.Session);
                break;
            case UnlockOutcome.Wiped or UnlockOutcome.Missing:
                _model.Say(answer.Message ?? "", true);
                Pattern.State = PatternLockState.Wrong;
                Pattern.IsEnabled = false;
                break;
            default:
                _model.Say(answer.Message ?? "Không mở được.", true);
                Pattern.ShowWrong();
                break;
        }
    }

    /// <summary>Closes the prompt without a batch (a closed window, too).</summary>
    public void Cancel() => Finish(null);

    private void Finish(ReleaseSession? session)
    {
        if (_done)
        {
            // Opened after the window was closed: the batch must not stay open unseen.
            session?.Close();
            return;
        }
        _done = true;
        Finished?.Invoke(this, session);
    }
}

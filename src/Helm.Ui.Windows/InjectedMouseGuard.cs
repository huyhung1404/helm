using Helm.Core.Hooks;
using Helm.Core.Ui;

namespace Helm.Ui.Windows;

/// <summary>
/// <see cref="IHandInputGuard"/> over Helm's shared low-level mouse hook, installed only while a watch is alive (while a
/// pattern is drawn). Any mouse message with LLMHF_INJECTED (SendInput, mouse_event, UI automation that moves the
/// pointer) marks the watch.
/// </summary>
public sealed class InjectedMouseGuard(LowLevelMouseHook hook) : IHandInputGuard
{
    public IHandInputWatch Watch() => new MouseWatch(hook);

    private sealed class MouseWatch : IHandInputWatch
    {
        private readonly LowLevelMouseHook _hook;
        private readonly IDisposable? _lease;
        private volatile bool _injected;

        public MouseWatch(LowLevelMouseHook hook)
        {
            _hook = hook;
            _hook.Intercept += OnMouse;
            try
            {
                _lease = hook.Acquire();
            }
            catch (HookInstallException)
            {
                // No hook, no proof of a hand: treat the stroke as made by a program.
                _injected = true;
            }
        }

        public bool SawInjected => _injected;

        private void OnMouse(object? sender, MouseHookEventArgs e)
        {
            if (e.IsInjected) _injected = true;
        }

        public void Dispose()
        {
            _hook.Intercept -= OnMouse;
            _lease?.Dispose();
        }
    }
}

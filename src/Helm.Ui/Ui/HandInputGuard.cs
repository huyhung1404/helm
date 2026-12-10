namespace Helm.Core.Ui;

/// <summary>
/// Tells whether pointer input was made by a program rather than a hand while a pattern is drawn (Windows: the
/// LLMHF_INJECTED flag of the low-level mouse hook). A device without a way to tell has none (null): the pattern is
/// then trusted as drawn.
/// </summary>
public interface IHandInputGuard
{
    /// <summary>Starts watching; dispose to stop. Cheap to start per stroke.</summary>
    IHandInputWatch Watch();
}

public interface IHandInputWatch : IDisposable
{
    /// <summary>Some pointer input since <see cref="IHandInputGuard.Watch"/> was injected by a program.</summary>
    bool SawInjected { get; }
}

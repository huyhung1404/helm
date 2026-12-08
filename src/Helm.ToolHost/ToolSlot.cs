namespace Helm.ToolHost;

/// <summary>
/// A packaged tool's place in Helm (its menu entry, its MCP tools): the version in use, which developer mode replaces
/// in place (a new build, turning developer mode on or off) while the menu, tabs and MCP stay the same.
/// </summary>
public sealed class ToolSlot(ToolInstance first)
{
    public string Id { get; } = first.Info.Id;

    public ToolInstance Current { get; private set; } = first;

    /// <summary>Raised on the UI thread after <see cref="Current"/> changed; open pages show the new version.</summary>
    public event EventHandler? Swapped;

    internal ToolInstance Replace(ToolInstance next)
    {
        if (next.Info.Id != Id) throw new ArgumentException($"{next.Info.Id} cannot replace {Id}.", nameof(next));
        var old = Current;
        Current = next;
        Swapped?.Invoke(this, EventArgs.Empty);
        return old;
    }
}

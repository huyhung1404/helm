using System.Text.RegularExpressions;

namespace Helm.Tools.Spaces;

/// <summary>
/// What is new in each window, as far as Windows lets another app see: the window flashed its taskbar button (counts
/// one until the window is brought to the front), or its title carries a number ("(3) Inbox", "199 new items").
/// </summary>
public sealed partial class WindowNews
{
    private readonly HashSet<nint> _flashed = [];
    private readonly Dictionary<nint, int> _titles = [];

    /// <summary>The window flashed: something wants the user. Returns whether that is new.</summary>
    public bool Flashed(nint handle) => _flashed.Add(handle);

    /// <summary>The window's title changed. Returns whether its count changed.</summary>
    public bool Titled(nint handle, string title)
    {
        var count = CountIn(title);
        var before = _titles.GetValueOrDefault(handle);
        if (count == 0) _titles.Remove(handle);
        else _titles[handle] = count;
        return count != before;
    }

    /// <summary>The window came to the front: the user saw it. Returns whether something was cleared.</summary>
    public bool Seen(nint handle) => _flashed.Remove(handle);

    public void Gone(nint handle)
    {
        _flashed.Remove(handle);
        _titles.Remove(handle);
    }

    /// <summary>How much is new in the window, and where that was read.</summary>
    public (int Count, NotificationSource Source) Of(nint handle) =>
        _titles.TryGetValue(handle, out var n) ? (n, NotificationSource.Title)
        : _flashed.Contains(handle) ? (1, NotificationSource.Flash)
        : (0, NotificationSource.None);

    /// <summary>The number of new things a title names: "(3) Inbox", "[12] …", "… - 199 new items - Slack", "5 tin nhắn mới".</summary>
    public static int CountIn(string title)
    {
        var m = Count().Match(title);
        if (!m.Success) return 0;
        var digits = m.Groups.Values.Skip(1).FirstOrDefault(g => g.Success)?.Value;
        return int.TryParse(digits, out var n) && n is > 0 and < 100000 ? n : 0;
    }

    [GeneratedRegex(@"^\s*[\(\[](\d+)\+?[\)\]]|\b(\d+)\+?\s+(?:new\s+(?:items?|messages?|notifications?)|unread|tin nhắn mới|thông báo mới|chưa đọc)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Count();
}

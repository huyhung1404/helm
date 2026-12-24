namespace Helm.Tools.ClaudeEnv;

/// <summary>
/// A named way for Claude Code to reach a model: the environment variables it sets. No variables: the Claude account
/// signed in on this PC.
/// </summary>
/// <param name="Look">Which planet it is drawn as (0 is the account's sun).</param>
public sealed record EnvProfile(string Id, string Name, IReadOnlyDictionary<string, string> Variables, int Look = 0)
{
    public const string AccountId = "account";

    public static EnvProfile Account { get; } = new(AccountId, "Tài khoản Claude", new Dictionary<string, string>());

    public static EnvProfile Proxy(string id, string name, string baseUrl, string token, int look = 1) => new(id, name,
        new Dictionary<string, string> { [EnvPlan.BaseUrl] = baseUrl, [EnvPlan.AuthToken] = token }, look);

    public bool IsAccount => Variables.Count == 0;
}

public static class EnvPlan
{
    public const string BaseUrl = "ANTHROPIC_BASE_URL";
    public const string AuthToken = "ANTHROPIC_AUTH_TOKEN";

    /// <summary>Every variable a profile may have written: what Env Switch may change in a settings file.</summary>
    public static IReadOnlySet<string> Managed(IEnumerable<EnvProfile> profiles) =>
        profiles.SelectMany(p => p.Variables.Keys).Append(BaseUrl).Append(AuthToken).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The variables for a settings file that uses <paramref name="profile"/>. The managed ones it lacks are blanked, not
    /// left out: a running session takes a value that is set or blanked from its next message, but keeps the old value of
    /// one that is gone from the file; and a blank in a project overrides the PC-wide file. (Measured, Claude Code 2.1.357.)
    /// </summary>
    public static IReadOnlyDictionary<string, string> For(EnvProfile profile, IReadOnlySet<string> managed) =>
        managed.ToDictionary(k => k, k => profile.Variables.GetValueOrDefault(k, ""));

    /// <summary>Nothing of ours in the file (once no session that read it still runs).</summary>
    public static IReadOnlyDictionary<string, string> Nothing { get; } = new Dictionary<string, string>();

    /// <summary>
    /// The profile a settings file holds. <paramref name="known"/> false: a proxy no profile has (set by hand or by another
    /// tool). Null with <paramref name="known"/> true: the file says nothing, so what is above it counts.
    /// </summary>
    public static EnvProfile? ProfileOf(IReadOnlyDictionary<string, string> env, IReadOnlyList<EnvProfile> profiles, out bool known)
    {
        known = true;
        var url = env.GetValueOrDefault(BaseUrl);
        var token = env.GetValueOrDefault(AuthToken);
        if (url is null && token is null) return null;
        if (string.IsNullOrEmpty(url) && string.IsNullOrEmpty(token)) return EnvProfile.Account;
        var match = profiles.FirstOrDefault(p => !p.IsAccount && p.Variables.GetValueOrDefault(BaseUrl, "") == (url ?? "") && p.Variables.GetValueOrDefault(AuthToken, "") == (token ?? ""));
        known = match is not null;
        return match;
    }
}

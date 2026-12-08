namespace Helm.ToolHost;

/// <summary>
/// The keys whose packages Helm loads (ECDSA P-256, SubjectPublicKeyInfo base64).
/// <list type="bullet">
/// <item>Release key: its private half is a secret of CI's `release` environment, so it signs only in runs Hùng approved
/// (docs/tool-packages.md); a copy is kept outside git in %USERPROFILE%\.helm\tool-signing.</item>
/// <item>Dev key: scripts/tool-signing/private.pem, in git on purpose; accepted only by Debug builds of Helm.</item>
/// </list>
/// Changing the release key strands every installed package: add the new key next to the old one first.
/// </summary>
public static class ToolTrust
{
    public const string ReleaseKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEIwLN6SehimdeElSwF3InG4ViA2dOdDEWVsR7RSEpnFTXdX3derjlm2K5KStp+uM3cyxTuXlcavwsNSM2/YxFRg==";

    public const string DevKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEEGWv2a5U34PmO/v7hGuRJELFoMttyC5JOiNTvjaCRT3utJsZ0lWzsyGSKUIXv2g1PwIj2mD49yXiHOPx3gSq6A==";

    public static IReadOnlyList<string> Keys { get; } =
#if DEBUG
        [ReleaseKey, DevKey];
#else
        [ReleaseKey];
#endif
}

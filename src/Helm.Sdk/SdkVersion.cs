namespace Helm.Sdk;

/// <summary>
/// The SDK this Helm carries. A package states the lowest version it needs (manifest "sdk": "1.0"); Helm loads it when
/// the major is the same and its minor is at least the package's.
/// </summary>
public static class SdkVersion
{
    public const int Major = 1;

    /// <summary>Raised by one each time the SDK gains something.</summary>
    public const int Minor = 3;

    public static Version Current { get; } = new(Major, Minor);

    /// <summary>Whether a package that needs <paramref name="required"/> runs on this SDK.</summary>
    public static bool Supports(Version required) => required.Major == Major && required.Minor <= Minor;
}

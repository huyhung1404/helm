namespace Helm.Sdk.Data;

/// <summary>
/// A folder of the tool's own on this device, for files that are neither settings nor synced records (pictures a tool
/// received, a cache). Never synced and never read by other tools; deleted with the tool's data. In developer mode it
/// is a folder of the tool's test data, never the real one. Since SDK 1.3; in services as itself.
/// </summary>
public interface IToolStorage
{
    /// <summary>The folder (it exists).</summary>
    string Directory { get; }
}

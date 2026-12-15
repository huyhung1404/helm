namespace Helm.Tools.Spaces.Tests;

/// <summary>The browser extension travels inside the tool's DLL: a package carries only assemblies (0.1.0–0.1.3 had no extension).</summary>
public sealed class ExtensionShipsTests
{
    [Fact]
    public void The_extension_files_are_inside_the_dll()
    {
        var names = typeof(SpacesService).Assembly.GetManifestResourceNames();
        Assert.Contains("BrowserExtension/manifest.json", names);
        Assert.Contains("BrowserExtension/background.js", names);
        Assert.Contains("BrowserExtension/icon128.png", names);
    }
}

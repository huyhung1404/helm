namespace Helm.Tools.Keyboard.Tests;

public sealed class KeyboardInstallerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-kbd-inuse-" + Guid.NewGuid().ToString("N"));

    public KeyboardInstallerTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "shell", "x64"));
        File.WriteAllText(Path.Combine(_dir, "core.txt"), "j");
        File.WriteAllText(Path.Combine(_dir, "shell", "x64", "HelmKeyboard.dll"), "dll");
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void A_folder_with_any_file_open_in_an_app_is_in_use()
    {
        // As an app holds a DLL it loaded (a test install's shell in VS Code): the whole folder, core.txt too, stays.
        using (new FileStream(Path.Combine(_dir, "shell", "x64", "HelmKeyboard.dll"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.True(KeyboardInstaller.InUse(_dir));
        Assert.False(KeyboardInstaller.InUse(_dir));
    }
}

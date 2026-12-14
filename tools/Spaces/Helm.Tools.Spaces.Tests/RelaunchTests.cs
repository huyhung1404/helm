namespace Helm.Tools.Spaces.Tests;

/// <summary>Finding how a window opens again: VS Code's folder or workspace by its title, Unity's project by its command line.</summary>
public sealed class RelaunchTests(ITestOutputHelper output)
{
    private static readonly string[] Recent =
    [
        "file:///c%3A/Project/QDC/QDC_Android.code-workspace",
        "file:///c%3A/Project/Helm",
        "file:///c%3A/tmp/hspaces",
        "vscode-remote://wsl+Ubuntu/home/x",
    ];

    [Fact]
    public void A_workspace_title_finds_its_code_workspace_file()
    {
        Assert.Equal(@"c:\Project\QDC\QDC_Android.code-workspace", Relaunch.MatchUri(Recent, "QDC_Android (Workspace)"), ignoreCase: true);
    }

    [Fact]
    public void A_folder_title_finds_its_folder()
    {
        Assert.Equal(@"c:\Project\Helm", Relaunch.MatchUri(Recent, "Helm"), ignoreCase: true);
        Assert.Null(Relaunch.MatchUri(Recent, "Fairy"));
    }

    [Theory]
    [InlineData("\"C:\\Unity\\Editor\\Unity.exe\" -projectPath \"C:\\Project\\My Game\" -useHub", "C:\\Project\\My Game")]
    [InlineData("Unity.exe -projectpath C:\\Project\\Bird -hubIPC", "C:\\Project\\Bird")]
    [InlineData("Unity.exe -batchmode", null)]
    public void Unity_s_project_comes_from_its_command_line(string commandLine, string? project)
    {
        Assert.Equal(project, Relaunch.ProjectFromCommandLine(commandLine));
    }

    /// <summary>On a PC with VS Code (HELM_SPACES_WIN32=1): what this PC's VS Code list gives for a few titles (read only).</summary>
    [Fact]
    public void This_pc_s_vs_code_list_can_be_read()
    {
        if (Environment.GetEnvironmentVariable("HELM_SPACES_WIN32") != "1") return;
        foreach (var title in new[] { "Helm (Workspace)", "QDC_Android (Workspace)", "GameStudio (Workspace)", "Helm" })
            output.WriteLine($"{title} -> {Relaunch.VsCodePath("Code", title) ?? "(none)"}");
    }
}

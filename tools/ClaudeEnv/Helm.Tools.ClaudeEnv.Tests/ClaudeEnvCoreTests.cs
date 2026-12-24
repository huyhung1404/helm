using System.Text.Json.Nodes;

namespace Helm.Tools.ClaudeEnv.Tests;

public sealed class ClaudeEnvCoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("helm-claude-env").FullName;
    private static readonly EnvProfile Proxy = EnvProfile.Proxy("p", "Proxy", "https://proxy.example", "token-1");
    private static readonly IReadOnlySet<string> Managed = EnvPlan.Managed([EnvProfile.Account, Proxy]);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private ClaudeSettingsFile Project(string? content = null)
    {
        var file = ClaudeSettingsFile.ForProject(_folder);
        if (content is null) return file;
        Directory.CreateDirectory(Path.GetDirectoryName(file.Path)!);
        File.WriteAllText(file.Path, content);
        return file;
    }

    private static void Use(ClaudeSettingsFile file, EnvProfile? profile) =>
        file.Apply(profile is null ? EnvPlan.Nothing : EnvPlan.For(profile, Managed), Managed);

    [Fact]
    public void A_profile_is_written_and_the_rest_of_the_file_stays()
    {
        var file = Project("""{"permissions":{"allow":["Bash(ls:*)"]},"env":{"MINE":"1"},"model":"opus"}""");
        Use(file, Proxy);

        var root = JsonNode.Parse(File.ReadAllText(file.Path))!;
        Assert.Equal("Bash(ls:*)", (string?)root["permissions"]!["allow"]![0]);
        Assert.Equal("opus", (string?)root["model"]);
        Assert.Equal("1", file.ReadEnv()["MINE"]);
        Assert.Equal("https://proxy.example", file.ReadEnv()[EnvPlan.BaseUrl]);
        Assert.Contains("\"MINE\":\"1\"", File.ReadAllText(file.Path + ".bak"));
    }

    [Fact]
    public void The_account_blanks_the_proxy_so_running_sessions_switch()
    {
        var file = Project();
        Use(file, Proxy);
        Use(file, EnvProfile.Account);
        Assert.Equal("", file.ReadEnv()[EnvPlan.BaseUrl]);
        Assert.Equal("", file.ReadEnv()[EnvPlan.AuthToken]);
        Assert.Equal(EnvProfile.Account, EnvPlan.ProfileOf(file.ReadEnv(), [EnvProfile.Account, Proxy], out _));
    }

    [Fact]
    public void Following_the_PC_makes_no_file_where_there_was_none()
    {
        var file = Project();
        Use(file, null);
        Assert.False(File.Exists(file.Path));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[1]")]
    [InlineData("""{"env":"text"}""")]
    public void A_file_that_is_not_understood_is_left_alone(string content)
    {
        var file = Project(content);
        Assert.Throws<InvalidDataException>(() => file.Apply(Proxy.Variables, Managed));
        Assert.Equal(content, File.ReadAllText(file.Path));
    }

    [Fact]
    public void A_session_belongs_to_its_project_only()
    {
        var session = ClaudeSession.Parse("""{"pid":42,"cwd":"c:\\Project\\Helm\\src","entrypoint":"claude-vscode"}""")!;
        Assert.True(session.InVsCode);
        Assert.True(session.IsIn("C:/Project/Helm/src/"));
        // Claude Code does not read the settings of a folder above the one it runs in.
        Assert.False(session.IsIn(@"C:\Project\Helm"));
        Assert.Null(ClaudeSession.Parse("{"));
        Assert.Null(ClaudeSession.Parse("""{"pid":"x"}"""));
    }
}

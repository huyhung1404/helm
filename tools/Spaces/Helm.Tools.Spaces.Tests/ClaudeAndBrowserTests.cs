using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Tools.Spaces.Tests;

/// <summary>Claude's hooks in its settings file, what a hook says, and the local server's doors.</summary>
public sealed class ClaudeAndBrowserTests
{
    private const string Settings = """
        {
          "model": "opus",
          "hooks": {
            "Stop": [ { "hooks": [ { "type": "command", "command": "powershell -File notifier-on-stop.ps1" } ] } ]
          },
          "permissions": { "allow": ["Bash(git status)"] }
        }
        """;

    [Fact]
    public void Installing_keeps_every_other_hook_and_setting_and_removing_takes_only_ours()
    {
        var installed = ClaudeHooks.Install(Settings, 47391, "tok");
        Assert.True(ClaudeHooks.IsInstalled(installed, 47391, "tok"));
        Assert.False(ClaudeHooks.IsInstalled(installed, 47392, "tok"));
        using (var doc = JsonDocument.Parse(installed))
        {
            var stop = doc.RootElement.GetProperty("hooks").GetProperty("Stop");
            Assert.Equal(2, stop.GetArrayLength()); // the notifier's and ours
            Assert.Equal("opus", doc.RootElement.GetProperty("model").GetString());
            Assert.Equal("Bash(git status)", doc.RootElement.GetProperty("permissions").GetProperty("allow")[0].GetString());
        }

        var again = ClaudeHooks.Install(installed, 47391, "tok");
        Assert.Equal(installed, again); // installing twice adds nothing

        var removed = ClaudeHooks.Uninstall(installed)!;
        using var after = JsonDocument.Parse(removed);
        var hooks = after.RootElement.GetProperty("hooks");
        Assert.Equal("command", hooks.GetProperty("Stop")[0].GetProperty("hooks")[0].GetProperty("type").GetString());
        Assert.False(hooks.TryGetProperty("UserPromptSubmit", out _));
        Assert.Null(ClaudeHooks.Uninstall(removed)); // nothing of ours left: nothing to write
    }

    [Theory]
    [InlineData("""{"hook_event_name":"PermissionRequest","cwd":"C:\\P","tool_name":"AskUserQuestion","tool_input":{"questions":[{"question":"Build Android now?"}]}}""", "Claude đang hỏi: Build Android now?")]
    [InlineData("""{"hook_event_name":"PermissionRequest","cwd":"C:\\P","tool_name":"Bash"}""", "Claude cần quyền: Bash")]
    [InlineData("""{"hook_event_name":"Stop","cwd":"C:\\P","last_assistant_message":"Done.\nAll 68 tests pass."}""", "Claude đã xong: Done. All 68 tests pass.")]
    [InlineData("""{"hook_event_name":"UserPromptSubmit","cwd":"C:\\P","prompt":"go"}""", null)]
    public void A_hook_becomes_the_line_on_its_window(string json, string? note)
    {
        var said = ClaudeHooks.NoteOf(JsonDocument.Parse(json).RootElement);
        Assert.Equal(("C:\\P", note), (said!.Value.Cwd, said.Value.Note));
    }

    [Fact]
    public async Task The_server_takes_hooks_only_with_the_token_and_tabs_only_from_an_extension()
    {
        var hooks = new List<string>();
        var tabs = new List<string>();
        await using var server = LocalServer.Start("secret", h => hooks.Add(h.GetRawText()), b => tabs.Add(b.GetRawText()), NullLogger.Instance);
        Assert.NotNull(server);
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{server!.Port}") };
        var ct = TestContext.Current.CancellationToken;

        async Task<HttpStatusCode> Post(string path, string? bearer = null, string? origin = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent("""{"cwd":"C:\\P"}""", Encoding.UTF8, "application/json") };
            if (bearer is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            if (origin is not null) request.Headers.Add("Origin", origin);
            using var response = await http.SendAsync(request, ct);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await Post(LocalServer.HookPath, "secret"));
        Assert.Equal(HttpStatusCode.Forbidden, await Post(LocalServer.HookPath, "wrong"));
        Assert.Equal(HttpStatusCode.Forbidden, await Post(LocalServer.HookPath, "secret", "https://evil.example")); // a web page
        Assert.Equal(HttpStatusCode.Forbidden, await Post("/helm/spaces/browser", origin: "https://evil.example"));
        Assert.Equal(HttpStatusCode.OK, await Post("/helm/spaces/browser", origin: "chrome-extension://abcdef"));
        Assert.Single(hooks);
        Assert.Single(tabs);

        // The extension finds Helm with a GET that carries no Origin (Edge 159, seen 15/12): the ping must answer it.
        async Task<HttpStatusCode> Ping(string? origin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/helm/spaces/ping");
            if (origin is not null) request.Headers.Add("Origin", origin);
            using var response = await http.SendAsync(request, ct);
            return response.StatusCode;
        }
        Assert.Equal(HttpStatusCode.OK, await Ping(null));
        Assert.Equal(HttpStatusCode.OK, await Ping("chrome-extension://abcdef"));
        Assert.Equal(HttpStatusCode.Forbidden, await Ping("https://evil.example"));
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/138.0.0.0 Safari/537.36 Edg/138.0.0.0", "msedge.exe")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) coc_coc_browser/138.0.0 Chrome/132.0.0.0 Safari/537.36", "browser.exe")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/138.0.0.0 Safari/537.36", "chrome.exe")]
    [InlineData(null, null)]
    public void The_browser_comes_from_its_user_agent(string? userAgent, string? exe) => Assert.Equal(exe, SpacesService.BrowserExe(userAgent));
}

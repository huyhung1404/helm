using System.Text.Json;
using Helm.Core.Mcp;
using Helm.ToolHost.Dev;

namespace Helm.Tests.Tools;

/// <summary>Developer mode over MCP: turning it on runs a folder's code inside Helm, so the user is asked every time.</summary>
public sealed class ToolDevMcpToolsTests
{
    private static McpTool Tool(string name) => new ToolDevMcpTools(null!, null!).Tools.Single(t => t.Name == name);

    [Fact]
    public void The_tools_are_offered_with_the_right_risks()
    {
        var tools = new ToolDevMcpTools(null!, null!).Tools.ToDictionary(t => t.Name);
        Assert.Equal(["tool_dev_off", "tool_dev_on", "tool_dev_rebuild", "tools_list"], tools.Keys.Order());
        Assert.True(tools["tools_list"].ReadOnly);
        Assert.All(new[] { "tool_dev_on", "tool_dev_off", "tool_dev_rebuild" }, n => Assert.Equal(McpRisk.Change, tools[n].Risk));
        Assert.NotNull(tools["tool_dev_on"].AskFirst);
    }

    [Fact]
    public async Task Turning_developer_mode_on_is_asked_every_time_and_never_for_the_session()
    {
        var args = JsonDocument.Parse("""{"folder":"C:\\Project\\Helm-develop\\tools\\Review"}""").RootElement;
        var request = (await Tool("tool_dev_on").AskFirst!(args, CancellationToken.None))!;
        Assert.Equal(McpDanger.High, request.Danger);
        Assert.True(request.Elevated);
        Assert.Equal(@"C:\Project\Helm-develop\tools\Review", request.Details);

        // Not elevated and "ask before every change" off: still asked, and "for this session" is never offered.
        var prompt = new Prompt();
        var policy = new McpConsentPolicy(prompt, new McpActivityLog(null), askBeforeChanges: () => false, helmElevated: () => false);
        var client = new McpClientInfo(Guid.NewGuid(), "claude-code", "2.0");
        Assert.Equal(McpConsentAnswer.AllowOnce, await policy.AskAsync(request, client, CancellationToken.None));
        Assert.Equal(McpConsentAnswer.AllowOnce, await policy.AskAsync(request, client, CancellationToken.None));
        Assert.Equal(2, prompt.Asked.Count);
        Assert.All(prompt.Asked, p => Assert.False(p.OfferSession));
    }

    [Fact]
    public async Task A_folder_that_is_not_there_is_refused_before_anything_builds()
    {
        var args = JsonDocument.Parse("""{"folder":"C:\\nowhere\\tool"}""").RootElement;
        var error = await Assert.ThrowsAsync<McpToolException>(() => Tool("tool_dev_on").Run(args, CancellationToken.None));
        Assert.Contains("No folder", error.Message);
    }

    private sealed class Prompt : IMcpConsentPrompt
    {
        public List<McpConsentPrompt> Asked { get; } = [];

        public Task<McpConsentAnswer> AskAsync(McpConsentPrompt prompt, CancellationToken ct)
        {
            Asked.Add(prompt);
            return Task.FromResult(McpConsentAnswer.AllowOnce);
        }
    }
}

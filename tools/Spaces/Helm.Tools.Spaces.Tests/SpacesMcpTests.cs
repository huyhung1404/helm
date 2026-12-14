using System.Text.Json;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Tools.Spaces.Tests;

/// <summary>space_list and space_focus over the real service (no engine: nothing touches windows).</summary>
public sealed class SpacesMcpTests
{
    private static (SpacesHolder Holder, SpacesStore Store) Make()
    {
        var store = new SpacesStore(new MemoryData());
        var service = new SpacesService(store, new MemoryBlobs(), new NowShell(), new MemorySettings(), NullLogger.Instance);
        return (new SpacesHolder { Service = service, Post = a => a() }, store);
    }

    private static async Task<JsonElement> Call(SpacesHolder holder, string name, string json) =>
        JsonSerializer.SerializeToElement(await SpacesMcp.Tools(holder).Single(t => t.Name == name).Run(JsonDocument.Parse(json).RootElement, CancellationToken.None));

    [AvaloniaFact]
    public async Task The_list_names_each_space_with_its_hotkey()
    {
        var (holder, store) = Make();
        store.Create(new SpaceDraft("QDC Android", "#22D3EE", "Phone", 1));
        var list = await Call(holder, "space_list", "{}");
        var space = list.GetProperty("spaces")[0];
        Assert.Equal("QDC Android", space.GetProperty("name").GetString());
        Assert.Equal("Ctrl+Alt+1", space.GetProperty("hotkey").GetString());
        Assert.Equal(JsonValueKind.Null, list.GetProperty("focused").ValueKind);
    }

    [AvaloniaFact]
    public async Task Focus_finds_a_space_by_name_and_says_what_exists_when_not()
    {
        var (holder, store) = Make();
        store.Create(new SpaceDraft("Helm", "#A78BFA", "Rocket", 2));
        Assert.Equal("Helm", (await Call(holder, "space_focus", """{"space":"helm"}""")).GetProperty("focused").GetString());
        Assert.Contains("Spaces: Helm", (await Call(holder, "space_focus", """{"space":"Fairy"}""")).GetProperty("error").GetString());
        Assert.Equal(JsonValueKind.Null, (await Call(holder, "space_focus", "{}")).GetProperty("focused").ValueKind);
    }

    [AvaloniaFact]
    public async Task Not_running_says_so()
    {
        var result = JsonSerializer.SerializeToElement(await SpacesMcp.Tools(new SpacesHolder()).First().Run(default, CancellationToken.None));
        Assert.Contains("not running", result.GetProperty("error").GetString());
    }

    [Fact]
    public void Only_list_reads_without_asking()
    {
        var tools = SpacesMcp.Tools(new SpacesHolder());
        Assert.True(tools.Single(t => t.Name == "space_list").ReadOnly);
        Assert.False(tools.Single(t => t.Name == "space_focus").ReadOnly);
    }

    [AvaloniaFact]
    public void Another_hotkey_style_shows_on_the_cards()
    {
        var page = SpacesDemo.Page(SpacesDemoStage.Normal);
        try
        {
            page.Backend.HotkeyStyle = "AltShift";
            Assert.Equal("Alt+Shift+1", page.Spaces.First(s => s.Space.Hotkey == 1).HotkeyText);
            Assert.Equal((uint)(1 | 4), HotkeyStyles.Modifiers("AltShift"));
        }
        finally
        {
            page.Backend.HotkeyStyle = HotkeyStyles.Default;
        }
    }
}

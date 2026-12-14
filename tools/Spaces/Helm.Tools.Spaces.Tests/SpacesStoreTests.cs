namespace Helm.Tools.Spaces.Tests;

/// <summary>The synced spaces: one hotkey per space, rules kept once, the shared apps.</summary>
public sealed class SpacesStoreTests
{
    [Fact]
    public void A_hotkey_belongs_to_one_space()
    {
        var store = new SpacesStore(new MemoryData());
        var a = store.Create(new SpaceDraft("A", "#22D3EE", "Phone", 1));
        var b = store.Create(new SpaceDraft("B", "#A78BFA", "Rocket", 2));
        store.Update(b, new SpaceDraft("B", "#A78BFA", "Rocket", 1));
        Assert.Equal(0, store.Spaces.Single(s => s.Id == a).Hotkey);
        Assert.Equal(1, store.Spaces.Single(s => s.Id == b).Hotkey);
    }

    [Fact]
    public void A_rule_is_kept_once_and_survives_the_round_trip()
    {
        var store = new SpacesStore(new MemoryData());
        var a = store.Create(new SpaceDraft("A", "#22D3EE", "Phone", 1));
        var rule = new WindowRule("r1", AppKind.VsCode, "VS Code", "QDC", null);
        store.AddRule(a, rule);
        store.AddRule(a, rule with { Id = "r2", Match = "qdc" });
        var saved = Assert.Single(store.Spaces.Single().Windows);
        Assert.Equal(rule, saved);
    }

    [Fact]
    public void Shared_apps_start_with_the_usual_ones_and_can_change()
    {
        var store = new SpacesStore(new MemoryData());
        Assert.True(store.IsShared("slack.exe"));
        store.RemoveShared("Slack.exe");
        store.AddShared("Zalo.exe");
        Assert.False(store.IsShared("Slack.exe"));
        Assert.True(store.IsShared("zalo.exe"));
    }

    [Fact]
    public void A_change_is_announced()
    {
        var store = new SpacesStore(new MemoryData());
        var changes = 0;
        store.Changed += () => changes++;
        store.Create(new SpaceDraft("A", "#22D3EE", "Phone", 1));
        Assert.True(changes > 0);
    }
}

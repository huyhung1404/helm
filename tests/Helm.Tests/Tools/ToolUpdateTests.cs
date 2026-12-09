using System.IO.Compression;
using System.Text;
using Helm.Sdk.Shell;
using Helm.ToolHost;
using Helm.ToolHost.Dev;
using Helm.ToolHost.Updates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Tests.Tools;

/// <summary>Tool updates (the signed index, what to install, installing) and what CI and the release button rely on.</summary>
public sealed class ToolUpdateTests : IDisposable
{
    private static readonly (string Private, string Public) Key = ToolSignature.CreateKey();
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-08T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-tool-updates-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static ToolIndexEntry Entry(string version, string sdk = "1.0", string? commit = null) =>
        new(version, $"https://example.test/{version}.zip", "sha256:00", sdk, commit);

    // ---- index --------------------------------------------------------------------------------------------------

    [Fact]
    public void A_signed_index_reads_back_and_a_foreign_signature_is_refused()
    {
        var index = new ToolIndex().With("flow", "windows", ToolIndex.Preview, Entry("0.2.0", commit: "abc"), Now);
        var bytes = index.ToUtf8();

        var read = ToolIndex.Verify(bytes, ToolSignature.Sign(bytes, Key.Private), [Key.Public]);
        Assert.Equal("0.2.0", read.Find("flow", "windows", ToolIndex.Preview)!.Version);
        Assert.Equal("abc", read.Find("flow", "windows", ToolIndex.Preview)!.Commit);
        Assert.Equal(Now, read.Updated);

        var other = ToolSignature.CreateKey();
        Assert.Throws<ToolPackageException>(() => ToolIndex.Verify(bytes, ToolSignature.Sign(bytes, other.PrivatePem), [Key.Public]));
        var changed = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("0.2.0", "9.9.9", StringComparison.Ordinal));
        Assert.Throws<ToolPackageException>(() => ToolIndex.Verify(changed, ToolSignature.Sign(bytes, Key.Private), [Key.Public]));
    }

    [Fact]
    public void The_index_is_written_with_LF_line_ends_on_every_machine()
    {
        // CI signs on Windows and git keeps the file as LF: a CRLF index no longer matched its signature.
        var index = new ToolIndex().With("flow", "windows", ToolIndex.Preview, Entry("0.2.0", commit: "line\r\nbreak"), Now);
        var bytes = index.ToUtf8();

        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.Contains((byte)'\n', bytes);
        // A CR LF inside a value is escaped and comes back as it was.
        Assert.Equal("line\r\nbreak", ToolIndex.Parse(bytes).Find("flow", "windows", ToolIndex.Preview)!.Commit);
    }

    [Fact]
    public void Stable_gets_the_stable_version_and_preview_the_newer_of_both()
    {
        var index = new ToolIndex()
            .With("flow", "windows", ToolIndex.Stable, Entry("0.2.0"), Now)
            .With("flow", "windows", ToolIndex.Preview, Entry("0.3.0"), Now);

        Assert.Equal("0.2.0", index.For("flow", "windows", ToolIndex.Stable)!.Version);
        Assert.Equal("0.3.0", index.For("flow", "windows", ToolIndex.Preview)!.Version);
        Assert.Null(index.For("flow", "android", ToolIndex.Stable));

        var promoted = index.Promote("flow", "0.3.0", Now.AddHours(1));
        Assert.Equal("0.3.0", promoted.For("flow", "windows", ToolIndex.Stable)!.Version);
        Assert.Equal("0.2.0", index.For("flow", "windows", ToolIndex.Stable)!.Version);
        Assert.Throws<ToolPackageException>(() => index.Promote("flow", "0.2.0", Now));
    }

    [Fact]
    public void A_preview_only_tool_waits_for_promotion_on_stable()
    {
        var index = new ToolIndex().With("flow", "windows", ToolIndex.Preview, Entry("0.1.0"), Now);

        Assert.Null(index.For("flow", "windows", ToolIndex.Stable));
        Assert.Equal("0.1.0", index.For("flow", "windows", ToolIndex.Preview)!.Version);
    }

    // ---- what to install ----------------------------------------------------------------------------------------

    [Fact]
    public void Plans_new_tools_and_newer_versions_only()
    {
        var index = new ToolIndex()
            .With("flow", "windows", ToolIndex.Stable, Entry("0.3.0"), Now)
            .With("hello", "windows", ToolIndex.Stable, Entry("0.1.0"), Now)
            .With("notes2", "windows", ToolIndex.Stable, Entry("1.0.0"), Now)
            .With("other", "android", ToolIndex.Stable, Entry("1.0.0"), Now);
        ToolStoreEntry[] installed =
        [
            new("flow", "0.2.0", ["0.2.0"], [], null),
            new("hello", "0.2.0", ["0.2.0", "0.1.0"], [], null),
        ];

        var plans = ToolUpdater.Plan(index, installed, "windows", ToolIndex.Stable, out var notes);

        Assert.Equal(["flow 0.3.0", "notes2 1.0.0"], plans.Select(p => $"{p.Id} {p.Entry.Version}"));
        Assert.Empty(notes);
    }

    [Fact]
    public void A_tool_taken_out_of_the_index_is_no_longer_offered()
    {
        var index = new ToolIndex()
            .With("keyboard", "windows", ToolIndex.Stable, Entry("0.1.3"), Now)
            .With("hello", "windows", ToolIndex.Preview, Entry("0.1.0"), Now)
            .Without("hello", Now);

        Assert.Equal(["keyboard"], index.Tools.Keys);
        Assert.Equal(["keyboard 0.1.3"], ToolUpdater.Plan(index, [], "windows", ToolIndex.Preview, out _).Select(p => $"{p.Id} {p.Entry.Version}"));
    }

    [Fact]
    public void A_tool_the_user_removed_is_not_installed_again()
    {
        var index = new ToolIndex()
            .With("flow", "windows", ToolIndex.Stable, Entry("0.3.0"), Now)
            .With("hello", "windows", ToolIndex.Stable, Entry("0.1.0"), Now);
        ToolStoreEntry[] installed =
        [
            new("flow", null, [], [], null, Removed: true),
            new("hello", "0.1.0", ["0.1.0"], [], null, Removed: true),
        ];

        Assert.Empty(ToolUpdater.Plan(index, installed, "windows", ToolIndex.Stable, out _));
    }

    [Fact]
    public void A_version_set_aside_here_is_not_installed_again()
    {
        var index = new ToolIndex().With("flow", "windows", ToolIndex.Stable, Entry("0.3.0"), Now);
        ToolStoreEntry[] installed = [new("flow", "0.2.0", ["0.3.0", "0.2.0"], ["0.3.0"], "0.3.0 failed to open 2 times")];

        Assert.Empty(ToolUpdater.Plan(index, installed, "windows", ToolIndex.Stable, out _));
    }

    [Fact]
    public void A_version_needing_a_newer_sdk_waits_with_a_note()
    {
        var index = new ToolIndex().With("flow", "windows", ToolIndex.Stable, Entry("0.3.0", sdk: "1.9"), Now);

        Assert.Empty(ToolUpdater.Plan(index, [], "windows", ToolIndex.Stable, out var notes));
        Assert.Contains("newer Helm", notes["flow"]);
    }

    // ---- installing -------------------------------------------------------------------------------------------------

    private sealed class FakeSource : IToolIndexSource
    {
        public Dictionary<string, byte[]> Files { get; } = [];

        public (byte[] Json, string Signature) Index { get; set; }

        public Task<(byte[] Json, string Signature)> GetIndexAsync(CancellationToken ct) => Task.FromResult(Index);

        public Task<byte[]> DownloadAsync(string url, CancellationToken ct) =>
            Files.TryGetValue(url, out var bytes) ? Task.FromResult(bytes) : throw new HttpRequestException($"404 {url}");
    }

    private sealed class NoShell : IToolShell
    {
        public void Notify(string title, string message) { }

        public void Post(Action action) => action();

        public void OpenTool(string id) { }
    }

    private (ToolUpdater Updater, ToolPackageStore Store, FakeSource Source) Updater()
    {
        var store = new ToolPackageStore(Path.Combine(_dir, "store"), "windows", [Key.Public], NullLogger.Instance);
        var catalog = new ToolCatalog(store, new Dictionary<string, ToolSlot>(), new Dictionary<string, string>());
        var runtime = new ToolRuntime(catalog, new ServiceCollection().BuildServiceProvider(), new NoShell(), "windows", NullLoggerFactory.Instance);
        var source = new FakeSource();
        return (new ToolUpdater(runtime, source, () => ToolIndex.Stable, [Key.Public], swapInPlace: true, NullLoggerFactory.Instance), store, source);
    }

    private static byte[] Package(string id, string version)
    {
        var dll = Encoding.UTF8.GetBytes("code " + version);
        var manifest = new ToolManifest
        {
            Id = id, Version = version, Sdk = "1.0", Platform = "windows", Entry = "lib/Entry.dll",
            Files = new() { ["lib/Entry.dll"] = ToolSignature.Sha256(dll) },
        }.ToUtf8();
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in new[] { ("manifest.json", manifest), ("signature", Encoding.ASCII.GetBytes(ToolSignature.Sign(manifest, Key.Private))), ("lib/Entry.dll", dll) })
            {
                using var stream = zip.CreateEntry(name).Open();
                stream.Write(bytes);
            }
        }
        return memory.ToArray();
    }

    private static (byte[], string) Signed(ToolIndex index)
    {
        var bytes = index.ToUtf8();
        return (bytes, ToolSignature.Sign(bytes, Key.Private));
    }

    [Fact]
    public async Task A_check_installs_the_new_version_and_notes_that_a_new_tool_needs_a_restart()
    {
        var (updater, store, source) = Updater();
        var zip = Package("flow", "0.3.0");
        source.Files["https://x/flow.zip"] = zip;
        source.Index = Signed(new ToolIndex().With("flow", "windows", ToolIndex.Stable,
            new ToolIndexEntry("0.3.0", "https://x/flow.zip", ToolSignature.Sha256(zip), "1.0"), Now));

        var installed = await updater.CheckAsync(CancellationToken.None);

        Assert.Equal("flow", Assert.Single(installed).Id);
        Assert.Equal("0.3.0", Assert.Single(store.Entries()).Current);
        Assert.Contains("restart Helm", updater.Note("flow"));
        Assert.Null(updater.LastError);
        Assert.Empty(await updater.CheckAsync(CancellationToken.None));
    }

    [Fact]
    public async Task General_Updates_keeps_saying_a_new_tool_waits_for_a_restart_after_later_checks()
    {
        var (updater, _, source) = Updater();
        var zip = Package("flow", "0.3.0");
        source.Files["https://x/flow.zip"] = zip;
        source.Index = Signed(new ToolIndex().With("flow", "windows", ToolIndex.Stable,
            new ToolIndexEntry("0.3.0", "https://x/flow.zip", ToolSignature.Sha256(zip), "1.0"), Now));

        await updater.CheckAsync(CancellationToken.None);
        // The next check finds nothing to install and clears its notes: the state comes from what is installed.
        await updater.CheckAsync(CancellationToken.None);

        var status = Assert.Single(updater.Status());
        Assert.Equal(ToolUpdateState.WaitsForRestart, status.State);
        Assert.Equal("0.3.0", status.Target);
        Assert.Equal("Installed: restart Helm to add it.", status.Detail);
        Assert.Equal(ToolIndex.Stable, updater.Channel);
    }

    [Fact]
    public async Task A_tool_that_does_not_update_on_its_own_is_offered_its_new_version_until_told_to_update()
    {
        var (updater, store, source) = Updater();
        var zip = Package("flow", "0.3.0");
        source.Files["https://x/flow.zip"] = zip;
        source.Index = Signed(new ToolIndex().With("flow", "windows", ToolIndex.Stable,
            new ToolIndexEntry("0.3.0", "https://x/flow.zip", ToolSignature.Sha256(zip), "1.0"), Now));
        store.Install(Write("flow-0.2.0.zip", Package("flow", "0.2.0")));
        updater.SetAutoUpdate("flow", false);

        Assert.Empty(await updater.CheckAsync(CancellationToken.None));
        Assert.Equal("0.2.0", Assert.Single(store.Entries()).Current);
        var offered = Assert.Single(updater.Status());
        Assert.Equal(ToolUpdateState.Available, offered.State);
        Assert.Equal("0.3.0", offered.Target);
        Assert.False(offered.AutoUpdate);

        Assert.True(await updater.UpdateNowAsync("flow"));
        Assert.Equal("0.3.0", Assert.Single(store.Entries()).Current);
        Assert.NotEqual(ToolUpdateState.Available, Assert.Single(updater.Status()).State);
        Assert.False(await updater.UpdateNowAsync("flow"));
    }

    [Fact]
    public void The_choice_to_update_by_hand_is_kept_on_the_device()
    {
        var (first, _, _) = Updater();
        first.SetAutoUpdate("flow", false);
        var (second, _, _) = Updater();
        Assert.False(second.IsAutoUpdate("flow"));
        Assert.True(second.IsAutoUpdate("hello"));
        second.SetAutoUpdate("flow", true);
        Assert.True(Updater().Updater.IsAutoUpdate("flow"));
    }

    private string Write(string name, byte[] bytes)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public async Task A_download_that_does_not_match_the_index_is_refused()
    {
        var (updater, store, source) = Updater();
        source.Files["https://x/flow.zip"] = Package("flow", "0.3.0");
        source.Index = Signed(new ToolIndex().With("flow", "windows", ToolIndex.Stable,
            new ToolIndexEntry("0.3.0", "https://x/flow.zip", ToolSignature.Sha256(Package("flow", "0.3.1")), "1.0"), Now));

        Assert.Empty(await updater.CheckAsync(CancellationToken.None));
        Assert.Empty(store.Entries());
        Assert.Contains("hash", updater.Note("flow"));
    }

    [Fact]
    public async Task An_index_older_than_one_seen_is_refused()
    {
        var (updater, _, source) = Updater();
        source.Index = Signed(new ToolIndex().With("flow", "windows", ToolIndex.Stable, Entry("0.1.0"), Now));
        await updater.ReadIndexAsync(CancellationToken.None);

        source.Index = Signed(new ToolIndex().With("flow", "windows", ToolIndex.Stable, Entry("0.0.1"), Now.AddDays(-1)));

        await Assert.ThrowsAsync<ToolPackageException>(() => updater.ReadIndexAsync(CancellationToken.None));
        Assert.Empty(await updater.CheckAsync(CancellationToken.None));
        Assert.NotNull(updater.LastError);
    }

    [Fact]
    public async Task An_unsigned_index_installs_nothing()
    {
        var (updater, store, source) = Updater();
        var zip = Package("flow", "0.3.0");
        source.Files["https://x/flow.zip"] = zip;
        var bytes = new ToolIndex().With("flow", "windows", ToolIndex.Stable, new ToolIndexEntry("0.3.0", "https://x/flow.zip", ToolSignature.Sha256(zip), "1.0"), Now).ToUtf8();
        source.Index = (bytes, ToolSignature.Sign(bytes, ToolSignature.CreateKey().PrivatePem));

        Assert.Empty(await updater.CheckAsync(CancellationToken.None));
        Assert.Empty(store.Entries());
        Assert.Contains("trusted", updater.LastError);
    }

    // ---- what CI and the release button rely on ---------------------------------------------------------------------

    [Fact]
    public void The_sdk_check_refuses_helms_insides()
    {
        var bad = Directory.CreateDirectory(Path.Combine(_dir, "bad")).FullName;
        File.Copy(typeof(ToolSdkCheck).Assembly.Location, Path.Combine(bad, "Tool.dll"));
        var good = Directory.CreateDirectory(Path.Combine(_dir, "good")).FullName;
        File.Copy(typeof(Helm.Sdk.SdkVersion).Assembly.Location, Path.Combine(good, "Tool.dll"));
        File.Copy(typeof(ToolSdkCheck).Assembly.Location, Path.Combine(good, "Helm.ToolHost.dll"));

        Assert.Contains(ToolSdkCheck.Problems(bad), p => p.Contains("Helm.Core", StringComparison.Ordinal));
        Assert.Empty(ToolSdkCheck.Problems(good));
        Assert.Equal(["Tool.dll"], ToolSdkCheck.OwnAssemblies(good).Select(Path.GetFileName));
    }

    [Fact]
    public void The_sdk_check_lets_a_packages_own_assemblies_use_each_other()
    {
        // A tool split in two (its view using its core) is fine; Helm's insides still are not.
        var tool = Directory.CreateDirectory(Path.Combine(_dir, "split")).FullName;
        var bin = Path.GetDirectoryName(typeof(ToolSdkCheck).Assembly.Location)!;
        foreach (var name in new[] { "Helm.Modules.Habits.UI.dll", "Helm.Modules.Habits.Core.dll" })
            File.Copy(Path.Combine(bin, name), Path.Combine(tool, name));

        var problems = ToolSdkCheck.Problems(tool);
        Assert.DoesNotContain(problems, p => p.Contains("uses Helm.Modules.Habits.Core:", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("uses Helm.Core", StringComparison.Ordinal));
    }

    [Fact]
    public void Tool_json_reads_and_a_new_version_keeps_the_rest()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "Flow")).FullName;
        File.WriteAllText(Path.Combine(folder, ToolSource.FileName), "{ \"id\": \"flow\", \"version\": \"0.3.0\", \"windows\": \"Flow.Windows/Flow.Windows.csproj\", \"tests\": \"Flow.Tests/Flow.Tests.csproj\", \"note\": \"kept\" }");

        var source = ToolSource.Read(folder)!;
        Assert.Equal(("flow", "0.3.0", "Flow.Tests/Flow.Tests.csproj"), (source.Id, source.Version, source.Tests));
        Assert.Null(source.Android);

        ToolSource.SetVersion(folder, "0.3.1");
        Assert.Equal("0.3.1", ToolSource.Read(folder)!.Version);
        Assert.Contains("\"note\": \"kept\"", File.ReadAllText(Path.Combine(folder, ToolSource.FileName)));
        Assert.Null(ToolSource.Read(Path.Combine(_dir, "none")));
    }

    [Theory]
    [InlineData("0.3.0", "0.3.1")]
    [InlineData("1.9.9", "1.9.10")]
    [InlineData("0.4.0-preview.2", "0.4.0")]
    public void The_next_version_is_the_next_patch(string version, string next) => Assert.Equal(next, ToolSource.NextPatch(version));
}

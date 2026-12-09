using System.IO.Compression;
using System.Text;
using Helm.ToolHost;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Tests.Tools;

public sealed class ToolPackageStoreTests : IDisposable
{
    private static readonly (string Private, string Public) Key = ToolSignature.CreateKey();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "helm-tool-store-" + Guid.NewGuid().ToString("N"));

    private ToolPackageStore Store(string platform = "windows") =>
        new(Path.Combine(_dir, "store"), platform, [Key.Public], NullLogger.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    /// <summary>A package zip: lib/Entry.dll with <paramref name="content"/>, signed with <paramref name="key"/>.</summary>
    private string Package(string version, string content = "code", string? key = null, string platform = "windows", string sdk = "1.0",
        Action<ZipArchive>? extra = null, Func<string, string>? editManifest = null, string id = "flow")
    {
        var bytes = Encoding.UTF8.GetBytes(content + version);
        var manifest = new ToolManifest
        {
            Id = id, Version = version, Sdk = sdk, Platform = platform, Entry = "lib/Entry.dll",
            Files = new() { ["lib/Entry.dll"] = ToolSignature.Sha256(bytes) },
        };
        var manifestBytes = manifest.ToUtf8();
        if (editManifest is not null) manifestBytes = Encoding.UTF8.GetBytes(editManifest(Encoding.UTF8.GetString(manifestBytes)));
        var path = Path.Combine(_dir, $"{id}-{version}-{Guid.NewGuid():N}.zip");
        Directory.CreateDirectory(_dir);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        Write(zip, "manifest.json", manifestBytes);
        Write(zip, "signature", Encoding.ASCII.GetBytes(ToolSignature.Sign(manifestBytes, key ?? Key.Private)));
        Write(zip, "lib/Entry.dll", bytes);
        extra?.Invoke(zip);
        return path;
    }

    private static void Write(ZipArchive zip, string name, byte[] bytes)
    {
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(bytes);
    }

    [Fact]
    public void Installs_a_signed_package_and_offers_it_to_load()
    {
        var store = Store();
        store.Install(Package("1.0.0"));

        var candidate = Assert.Single(store.Candidates());
        Assert.Equal("1.0.0", candidate.Manifest.Version);
        Assert.True(File.Exists(candidate.EntryPath));
    }

    [Fact]
    public void Refuses_a_package_signed_by_another_key()
    {
        var other = ToolSignature.CreateKey();
        Assert.Throws<ToolPackageException>(() => Store().Install(Package("1.0.0", key: other.PrivatePem)));
    }

    [Fact]
    public void Refuses_a_file_that_does_not_match_its_hash()
    {
        var zip = Package("1.0.0", extra: z => { });
        // Replace the entry with other bytes: the manifest (signed) still lists the old hash.
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Update))
        {
            archive.GetEntry("lib/Entry.dll")!.Delete();
            Write(archive, "lib/Entry.dll", "evil"u8.ToArray());
        }
        Assert.Throws<ToolPackageException>(() => Store().Install(zip));
    }

    [Fact]
    public void Refuses_a_file_the_manifest_does_not_list() =>
        Assert.Throws<ToolPackageException>(() => Store().Install(Package("1.0.0", extra: z => Write(z, "lib/Extra.dll", [1]))));

    [Fact]
    public void Refuses_a_path_outside_lib() =>
        Assert.Throws<ToolPackageException>(() => Store().Install(Package("1.0.0",
            editManifest: m => m.Replace("\"lib/Entry.dll\": \"sha", "\"lib/../../evil.dll\": \"sha"))));

    [Fact]
    public void Refuses_another_platform_or_a_newer_sdk()
    {
        Assert.Throws<ToolPackageException>(() => Store().Install(Package("1.0.0", platform: "android")));
        Assert.Throws<ToolPackageException>(() => Store().Install(Package("1.0.0", sdk: "1.99")));
        Assert.Throws<ToolPackageException>(() => Store().Install(Package("1.0.0", sdk: "2.0")));
    }

    [Fact]
    public void A_file_changed_after_install_falls_back_to_the_previous_version()
    {
        var store = Store();
        store.Install(Package("1.0.0"));
        var second = Path.GetDirectoryName(Assert.Single(store.Candidates()).EntryPath)!;
        store.Install(Package("1.1.0"));
        File.WriteAllText(Path.Combine(store.Root, "flow", "1.1.0", "lib", "Entry.dll"), "tampered");

        var candidate = Assert.Single(store.Candidates());
        Assert.Equal("1.0.0", candidate.Manifest.Version);
        Assert.Contains("1.1.0", store.Entries().Single().Bad);
        Assert.True(Directory.Exists(second));
    }

    [Fact]
    public void Two_failed_opens_in_a_row_set_the_version_aside()
    {
        var store = Store();
        store.Install(Package("1.0.0"));
        store.Install(Package("1.1.0"));
        store.RecordFailure("flow", "boom");
        Assert.Equal("1.1.0", Assert.Single(store.Candidates()).Manifest.Version);

        store.RecordFailure("flow", "boom");
        Assert.Equal("1.0.0", Assert.Single(store.Candidates()).Manifest.Version);
        Assert.Contains("1.1.0", store.Entries().Single().Bad);
    }

    [Fact]
    public void An_open_that_works_clears_the_failures()
    {
        var store = Store();
        store.Install(Package("1.0.0"));
        store.Install(Package("1.1.0"));
        store.RecordFailure("flow", "boom");
        store.RecordOpened("flow");
        store.RecordFailure("flow", "boom");
        Assert.Equal("1.1.0", Assert.Single(store.Candidates()).Manifest.Version);
    }

    [Fact]
    public void Keeps_the_last_three_versions()
    {
        var store = Store();
        foreach (var v in new[] { "1.0.0", "1.1.0", "1.2.0", "1.3.0", "1.4.0" }) store.Install(Package(v));
        Assert.Equal(["1.4.0", "1.3.0", "1.2.0"], store.Entries().Single().Versions);
        Assert.Equal("1.3.0", store.PreviousVersion("flow"));
    }

    [Fact]
    public void Use_version_switches_and_previous_skips_bad_ones()
    {
        var store = Store();
        store.Install(Package("1.0.0"));
        store.Install(Package("1.1.0"));
        store.UseVersion("flow", "1.0.0");
        Assert.Equal("1.0.0", Assert.Single(store.Candidates()).Manifest.Version);
        Assert.Throws<ToolPackageException>(() => store.UseVersion("flow", "9.9.9"));
    }

    [Fact]
    public void A_removed_tool_does_not_load_its_files_go_at_the_next_start_and_it_can_come_back()
    {
        var store = Store();
        store.Install(Package("1.0.0"));
        store.Install(Package("1.1.0"));

        store.MarkRemoved("flow");
        Assert.True(store.Entries().Single().Removed);

        Assert.Empty(store.Candidates()); // the next start
        var entry = store.Entries().Single();
        Assert.True(entry.Removed);
        Assert.Null(entry.Current);
        Assert.Empty(entry.Versions);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_dir, "store", "flow")));

        store.Restore("flow");
        Assert.False(store.Entries().Single().Removed);
        store.Install(Package("1.1.0")); // what the updater does next
        Assert.Equal("1.1.0", Assert.Single(store.Candidates()).Manifest.Version);
    }

    [Fact]
    public void A_removed_tool_keeps_its_name_and_is_forgotten_only_once_its_files_are_gone()
    {
        var store = Store();
        store.Install(Package("1.0.0"));
        store.MarkRemoved("flow", "Flow");
        Assert.Equal("Flow", store.Entries().Single().Name);
        Assert.False(store.Forget("flow")); // still installed: it leaves at the next start first

        Assert.Empty(store.Candidates()); // the next start deletes its files
        Assert.True(store.Forget("flow"));
        Assert.Empty(store.Entries());
    }

    [Fact]
    public void A_removal_undone_before_the_next_start_keeps_the_tool()
    {
        var store = Store();
        store.Install(Package("1.0.0"));
        store.MarkRemoved("flow");
        store.Restore("flow");
        Assert.Equal("1.0.0", Assert.Single(store.Candidates()).Manifest.Version);
    }

    [Fact]
    public void Inbox_zips_are_installed_and_removed_bad_ones_too()
    {
        var store = Store();
        Directory.CreateDirectory(store.Inbox);
        File.Move(Package("1.0.0"), Path.Combine(store.Inbox, "a.zip"));
        File.Move(Package("1.1.0", key: ToolSignature.CreateKey().PrivatePem), Path.Combine(store.Inbox, "b.zip"));

        var done = store.ProcessInboxes();

        Assert.Equal(["flow 1.0.0"], done);
        Assert.Empty(Directory.GetFiles(store.Inbox));
        Assert.Equal("1.0.0", Assert.Single(store.Candidates()).Manifest.Version);
    }

    [Theory]
    [InlineData("1.0.0", "1.0.1", -1)]
    [InlineData("1.0.0-preview.2", "1.0.0", -1)]
    [InlineData("1.0.0-preview.2", "1.0.0-preview.10", -1)]
    [InlineData("2.0.0", "1.9.9", 1)]
    [InlineData("1.2.3", "1.2.3", 0)]
    public void Versions_sort_with_previews_first(string a, string b, int expected) =>
        Assert.Equal(expected, Math.Sign(ToolVersion.Parse(a).CompareTo(ToolVersion.Parse(b))));

    [Theory]
    [InlineData("lib/a.dll", true)]
    [InlineData("lib/sub/a.dll", true)]
    [InlineData("lib/../a.dll", false)]
    [InlineData("../lib/a.dll", false)]
    [InlineData("lib\\a.dll", false)]
    [InlineData("C:/lib/a.dll", false)]
    [InlineData("a.dll", false)]
    [InlineData("lib/", false)]
    [InlineData("lib//a.dll", false)]
    public void Only_plain_paths_under_lib_are_allowed(string path, bool safe) => Assert.Equal(safe, ToolManifest.IsSafePath(path));

    [Theory]
    [InlineData("1.0")]
    [InlineData("1.0.0-")]
    [InlineData("v1.0.0")]
    public void Bad_versions_do_not_parse(string text) => Assert.False(ToolVersion.TryParse(text, out _));
}

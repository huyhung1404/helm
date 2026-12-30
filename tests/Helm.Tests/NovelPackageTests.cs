using System.Text.Json;
using Helm.Core.Settings;
using Helm.Core.Sync;
using Helm.Sdk;
using Helm.ToolHost;
using Helm.Tools.NovelReader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helm.Tests;

/// <summary>
/// Novel Reader as the tool package Helm loads (docs/tool-packages.md P5): it starts through the SDK like any package,
/// offers its MCP tools, and finds what the built-in Novel Reader ("novel-reader") left on the device.
/// </summary>
public sealed class NovelPackageTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly List<IDisposable> _owned = [];

    public void Dispose()
    {
        foreach (var owned in Enumerable.Reverse(_owned)) owned.Dispose();
        _dir.Dispose();
    }

    private T Own<T>(T disposable) where T : IDisposable
    {
        _owned.Add(disposable);
        return disposable;
    }

    private ServiceProvider Host(HelmPaths paths)
    {
        Directory.CreateDirectory(paths.SyncDirectory);
        var db = Own(new SyncDatabase(paths.SyncDatabaseFile, TestKeys.Local));
        var blobs = new BlobStore(db, new NullBlobTransport(), paths.SyncBlobsDirectory);
        var services = new ServiceCollection();
        services.AddSingleton(paths);
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(blobs);
        services.AddSingleton(new SyncEngine(db, new NullSyncTransport(), new InMemoryMasterKeyStore(SyncKeyring.CreateMasterKey()), [], blobs: blobs));
        return Own(services.BuildServiceProvider());
    }

    [Fact]
    public async Task The_package_starts_like_any_package_and_offers_its_tools_for_agents()
    {
        var paths = new HelmPaths(_dir.Path);
        using var tool = ToolInstance.Of(new NovelReaderTool(), "0.1.0");

        // Every service the tool registers can be made (the container is checked as it is built).
        tool.Start(Host(paths), new HeadlessToolShell(), "windows");
        Assert.Equal("novel", tool.Info.Id);
        Assert.Equal("novel.", tool.Info.DataPrefix);
        var names = tool.McpTools.Select(t => t.Name).ToHashSet();
        foreach (var name in new[] { "novel_list", "novel_names", "novel_name_candidates", "novel_add_names", "novel_ignore_names", "novel_remove_names",
                     "novel_translation_reports", "novel_suggest_translations" })
            Assert.Contains(name, names);

    }

    [Fact]
    public async Task Its_agent_part_alone_answers_once_started_as_on_fairys_connector()
    {
        using var tool = ToolInstance.Of(new NovelAgentTool(), "built-in");
        tool.Start(Host(new HelmPaths(_dir.Path)), new HeadlessToolShell(), "connector");
        var list = tool.McpTools.Single(t => t.Name == "novel_list");

        // Before the tool's start its tools say so; after it they read the store.
        await Assert.ThrowsAsync<InvalidOperationException>(() => list.Run(JsonDocument.Parse("{}").RootElement, CancellationToken.None));
        Assert.Null(await tool.StartBackgroundAsync(NullLogger.Instance));
        var listed = await list.Run(JsonDocument.Parse("{}").RootElement, CancellationToken.None);
        Assert.Empty(JsonSerializer.SerializeToElement(listed).EnumerateArray());
    }

    [Fact]
    public void What_the_built_in_novel_reader_left_is_moved_to_the_packages_places_once()
    {
        var paths = new HelmPaths(_dir.Path);
        Directory.CreateDirectory(paths.SettingsDirectory);
        File.WriteAllText(Path.Combine(paths.SettingsDirectory, "novel-reader.json"), """{ "version": 2, "fontSize": 23 }""");
        Directory.CreateDirectory(Path.Combine(paths.SettingsDirectory, "novel-reader", "dictionaries"));
        File.WriteAllText(Path.Combine(paths.SettingsDirectory, "novel-reader", "dictionaries", "VietPhrase.txt"), "的=của");
        Directory.CreateDirectory(Path.Combine(paths.Root, "cache", "novel-reader", "scraper-profile"));
        File.WriteAllText(Path.Combine(paths.Root, "cache", "novel-reader", "scraper-slow-sites.txt"), "www.novels.com.tw");
        Directory.CreateDirectory(Path.Combine(paths.Root, "models", "vieneu-v3-turbo"));
        File.WriteAllText(Path.Combine(paths.Root, "models", "vieneu-v3-turbo", "model.onnx"), "model");

        using var tool = ToolInstance.Of(new NovelReaderTool(), "0.1.0");
        tool.Start(Host(paths), new HeadlessToolShell(), "windows");

        var files = Path.Combine(paths.SettingsDirectory, "novel", "files");
        Assert.True(File.Exists(Path.Combine(files, "dictionaries", "VietPhrase.txt")));
        Assert.True(Directory.Exists(Path.Combine(files, "cache", "scraper-profile")));
        Assert.True(File.Exists(Path.Combine(files, "cache", "scraper-slow-sites.txt")));
        Assert.True(File.Exists(Path.Combine(files, "models", "vieneu-v3-turbo", "model.onnx")));
        Assert.False(Directory.Exists(Path.Combine(paths.Root, "cache", "novel-reader")));
        Assert.False(Directory.Exists(Path.Combine(paths.Root, "models", "vieneu-v3-turbo")));
        // The settings the built-in tool kept read on.
        var services = tool.Services!;
        Assert.Equal(23, services.GetRequiredService<Helm.Sdk.Data.IToolSettingsStore<NovelReaderSettings>>().Current.FontSize);
        Assert.Equal(Path.Combine(files, "dictionaries"), services.GetRequiredService<Helm.Tools.NovelReader.Dictionaries.DictionaryLibrary>().Folder);
    }

    [Fact]
    public void A_developer_build_on_the_real_data_reads_and_writes_the_tools_own_places()
    {
        var paths = new HelmPaths(_dir.Path);
        Directory.CreateDirectory(paths.SettingsDirectory);
        File.WriteAllText(Path.Combine(paths.SettingsDirectory, "novel.json"), """{ "version": 2, "fontSize": 21 }""");
        var dll = Path.Combine(AppContext.BaseDirectory, "Helm.Tools.NovelReader.dll");

        // No ToolForks in the host: a build that wanted a copy of the data would fail to start.
        using var tool = ToolInstance.Load(dll, "dev", "novel", development: true, realData: true);
        tool.Start(Host(paths), new HeadlessToolShell(), "windows");

        Assert.True(tool.IsDevelopment);
        Assert.True(tool.UsesRealData);
        var services = tool.Services!;
        Assert.False(services.GetRequiredService<IToolContext>().IsDevelopment);
        var settings = services.GetRequiredService<Helm.Sdk.Data.IToolSettingsStore<NovelReaderSettings>>();
        Assert.Equal(21, settings.Current.FontSize);
        settings.Update(s => s.FontSize = 19);
        Assert.True(File.Exists(Path.Combine(paths.SettingsDirectory, "novel", "settings.json")));
        Assert.False(Directory.Exists(Path.Combine(paths.Root, "dev")));
    }
}

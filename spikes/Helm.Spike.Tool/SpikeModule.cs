using FluentIcons.Common;
using Helm.Core.Modules;
using Microsoft.Extensions.Logging;

namespace Helm.Spike.Tool;

/// <summary>A tool that Helm did not know when it was built: found and loaded from a package at start-up.</summary>
public sealed class SpikeModule : AndroidModuleBase
{
    public SpikeModule(ILogger<SpikeModule> logger)
    {
        logger.LogInformation("Spike tool package constructed from {Location}", typeof(SpikeModule).Assembly.Location);
    }

    public override string Id => "spike-tool-package";
    public override string DisplayName => "Gói thử";
    public override string Description => "Tool nạp từ gói lúc chạy (spike).";
    public override ModuleGroup Group => ModuleGroup.Planning;
    public override Symbol Icon => Symbol.Box;
    public override Type PageType => typeof(SpikePage);

    public override Task EnableAsync(CancellationToken ct) => Task.CompletedTask;
    public override Task DisableAsync() => Task.CompletedTask;
}

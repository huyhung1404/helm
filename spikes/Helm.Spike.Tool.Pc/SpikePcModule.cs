using Avalonia.Controls;
using FluentIcons.Common;
using Helm.Core.Hotkeys;
using Helm.Core.Modules;
using Microsoft.Extensions.Logging;

namespace Helm.Spike.Tool;

/// <summary>A PC tool Helm was not built with: loaded from its build folder and reloaded after each build.</summary>
public sealed class SpikePcModule(ILogger<SpikePcModule> logger) : HelmModuleBase
{
    public override string Id => "spike-tool-pc";
    public override string DisplayName => "Gói thử PC";
    public override string Description => "Tool nạp lại khi đang chạy (spike).";
    public override ModuleGroup Group => ModuleGroup.Planning;
    public override Symbol Icon => Symbol.Box;
    public override IReadOnlyList<HotkeyDefinition> Hotkeys => [];

    public override Control CreatePage()
    {
        logger.LogInformation("Spike PC page made ({Text})", SpikePcPage.Text);
        return new SpikePcPage();
    }

    public override Task EnableAsync(CancellationToken ct) => Task.CompletedTask;
    public override Task DisableAsync() => Task.CompletedTask;
}

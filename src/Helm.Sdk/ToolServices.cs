using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace Helm.Sdk;

/// <summary>The tool's page: a new one is made each time Helm opens the tool's tab.</summary>
public sealed record ToolPage(Type ViewType);

public static class ToolServices
{
    /// <summary>The view Helm shows for the tool (one adaptive view for phone and PC). Made through the tool's services.</summary>
    public static IServiceCollection AddToolPage<TView>(this IServiceCollection services) where TView : Control
    {
        services.AddTransient<TView>();
        services.AddSingleton(new ToolPage(typeof(TView)));
        return services;
    }
}

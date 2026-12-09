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

    /// <summary>Work the tool does while it is on (<see cref="IToolBackground"/>), made through the tool's services. Since SDK 1.1.</summary>
    public static IServiceCollection AddToolBackground<TBackground>(this IServiceCollection services) where TBackground : class, IToolBackground
    {
        services.AddSingleton<TBackground>();
        services.AddSingleton<IToolBackground>(sp => sp.GetRequiredService<TBackground>());
        return services;
    }

    /// <summary>What the tool undoes outside Helm when it is removed (<see cref="IToolRemoval"/>). Since SDK 1.2.</summary>
    public static IServiceCollection AddToolRemoval<TRemoval>(this IServiceCollection services) where TRemoval : class, IToolRemoval
    {
        services.AddSingleton<IToolRemoval, TRemoval>();
        return services;
    }
}

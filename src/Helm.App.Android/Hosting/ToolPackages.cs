using System.Reflection;
using System.Runtime.Loader;
using Avalonia.Controls;
using Helm.Core.Modules;
using Microsoft.Extensions.DependencyInjection;
using AndroidApp = Android.App.Application;

namespace Helm.App.Android.Hosting;

/// <summary>
/// SPIKE (spike/tool-packages): tools that Helm was not built with, loaded at start-up from
/// &lt;files&gt;/Helm/tool-packages/&lt;Name&gt;/&lt;Name&gt;.dll and, for adb pushes, from the app's external files folder.
/// Each package gets its own load context; anything Helm already carries (Avalonia, Helm.Core…) is shared with it.
/// No signature check yet: the spike only answers "can Android load an Avalonia tool at run time".
/// </summary>
internal static class ToolPackages
{
    public static void Register(IServiceCollection services, string helmRoot)
    {
        var log = Serilog.Log.ForContext(typeof(ToolPackages));
        var roots = new List<string> { Path.Combine(helmRoot, "tool-packages") };
        var external = AndroidApp.Context.GetExternalFilesDir(null)?.AbsolutePath;
        if (external is not null) roots.Add(Path.Combine(external, "tool-packages"));

        foreach (var dir in roots.Where(Directory.Exists).SelectMany(Directory.GetDirectories))
        {
            var name = Path.GetFileName(dir);
            var main = Path.Combine(dir, name + ".dll");
            if (!File.Exists(main)) continue;
            try
            {
                var context = new ToolPackageContext(dir);
                var assembly = context.LoadFromAssemblyPath(main);
                var count = 0;
                foreach (var type in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
                {
                    if (typeof(IAndroidModule).IsAssignableFrom(type))
                    {
                        services.AddSingleton(type);
                        services.AddSingleton(sp => (IAndroidModule)sp.GetRequiredService(type));
                        count++;
                    }
                    else if (typeof(Control).IsAssignableFrom(type) && type.IsPublic)
                    {
                        services.AddTransient(type);
                    }
                }
                log.Information("Tool package {Name} loaded from {Path}: {Count} tool(s)", name, main, count);
            }
            catch (Exception ex)
            {
                log.Error(ex, "Tool package {Name} could not be loaded from {Path}", name, main);
            }
        }
    }

    private sealed class ToolPackageContext(string dir) : AssemblyLoadContext("tool:" + Path.GetFileName(dir))
    {
        protected override Assembly? Load(AssemblyName name)
        {
            // Shared with Helm when Helm has it; otherwise the package's own copy.
            try
            {
                Default.LoadFromAssemblyName(name);
                return null;
            }
            catch (FileNotFoundException)
            {
                var own = Path.Combine(dir, name.Name + ".dll");
                return File.Exists(own) ? LoadFromAssemblyPath(own) : null;
            }
        }
    }
}

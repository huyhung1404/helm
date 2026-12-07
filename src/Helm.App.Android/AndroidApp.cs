using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Helm.App.Android.Hosting;
using Helm.Core;

namespace Helm.App.Android;

[Application]
public sealed class AndroidApp : AvaloniaAndroidApplication<App>
{
    public AndroidApp(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }

    /// <summary>
    /// Runs before any activity, widget or receiver of the process: from here on every component can reach Helm's
    /// services (built on first use) through <see cref="HelmAndroidServices"/>.
    /// </summary>
    public override void OnCreate()
    {
        HelmAndroidServices.Configure(AndroidHost.Build);
        // First of all, so a crash in Java anywhere in the process (an activity started by a widget, a receiver) keeps
        // its black box; the path is the one AndroidHost gives HelmPaths.
        JavaCrashHandler.Install(new Helm.Core.Settings.HelmPaths(Path.Combine(FilesDir!.AbsolutePath, "Helm")).CrashBlackBoxFile);
        base.OnCreate();
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).WithInterFont().WithChineseFont();
}

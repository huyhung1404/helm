using System.Runtime.Loader;
using Avalonia.Controls;

namespace Helm.Spike.Tool;

public partial class SpikePcPage : UserControl
{
    /// <summary>Changed between builds to see the reload.</summary>
    public const string Text = "Phiên bản B";

    public SpikePcPage()
    {
        InitializeComponent();
        Title.Text = Text;
        var asm = typeof(SpikePcPage).Assembly;
        Info.Text = $"Context: {AssemblyLoadContext.GetLoadContext(asm)?.Name}";
    }
}

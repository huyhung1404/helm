using System.Formats.Tar;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.Loader;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Helm.Spike.Tool;

public partial class SpikePage : UserControl
{
    public SpikePage(SpikeModule module)
    {
        InitializeComponent();
        var asm = typeof(SpikePage).Assembly;
        Info.Text = $"{module.DisplayName}: {asm.GetName().Name} {asm.GetName().Version}\n"
                    + $"Context: {AssemblyLoadContext.GetLoadContext(asm)?.Name}\n"
                    + $"From: {asm.Location}";
        Run();
    }

    private void OnRun(object? sender, RoutedEventArgs e) => Run();

    private void Run()
    {
        var sb = new StringBuilder();
        Check(sb, "BigInteger.Pow", () => BigInteger.Pow(2, 200).ToString().Length.ToString());
        Check(sb, "ZLibStream", () =>
        {
            using var ms = new MemoryStream();
            using (var z = new ZLibStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
                z.Write(new byte[4096]);
            return $"{ms.Length} bytes";
        });
        Check(sb, "TarWriter", () =>
        {
            using var ms = new MemoryStream();
            using (var tar = new TarWriter(ms, leaveOpen: true))
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, "a.txt") { DataStream = new MemoryStream([1, 2, 3]) };
                tar.WriteEntry(entry);
            }
            return $"{ms.Length} bytes";
        });
        Check(sb, "Regex NonBacktracking", () => Regex.IsMatch("helm-flow", "^h.*w$", RegexOptions.NonBacktracking).ToString());
        Check(sb, "PriorityQueue", () =>
        {
            var q = new PriorityQueue<string, int>();
            q.Enqueue("b", 2); q.Enqueue("a", 1);
            return q.Dequeue();
        });
        Results.Text = sb.ToString();
    }

    private static void Check(StringBuilder sb, string name, Func<string> test)
    {
        try { var result = test(); sb.AppendLine($"OK   {name}: {result}"); }
        catch (Exception ex) { sb.AppendLine($"FAIL {name}: {ex.GetType().Name}: {ex.Message}"); }
    }
}

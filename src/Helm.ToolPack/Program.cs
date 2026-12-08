using System.IO.Compression;
using Helm.ToolHost;

namespace Helm.ToolPack;

/// <summary>
/// helm-toolpack keygen &lt;dir&gt;
/// helm-toolpack pack --dir &lt;build output&gt; --entry &lt;Entry.dll&gt; --platform windows|android --version 1.2.3
///                    [--channel stable] [--commit sha] [--sdk 1.0] --key &lt;private.pem&gt; (or env HELM_TOOL_SIGNING_KEY) --out &lt;zip&gt;
/// </summary>
public static class Program
{
    /// <summary>Assemblies Helm carries (the SDK set and Helm's own): never copied into a package.</summary>
    private static readonly string[] HostAssemblies =
    [
        "Avalonia", "Helm.Sdk", "Helm.Ui", "Helm.Core", "Helm.Shell", "Helm.ToolHost", "CommunityToolkit.", "FluentIcons.",
        "Microsoft.", "SkiaSharp", "HarfBuzzSharp", "MicroCom.", "System.", "Tmds.", "Konscious.", "SQLitePCLRaw.",
        "Mono.", "Java.", "Xamarin.", "_Microsoft.", "netstandard", "mscorlib", "WindowsBase",
    ];

    public static int Main(string[] args)
    {
        try
        {
            return args.FirstOrDefault() switch
            {
                "keygen" when args.Length == 2 => KeyGen(args[1]),
                "pack" => Pack(Options(args.Skip(1).ToArray())),
                _ => Usage(),
            };
        }
        catch (Exception ex) when (ex is ToolPackageException or ArgumentException or IOException or KeyNotFoundException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int KeyGen(string dir)
    {
        Directory.CreateDirectory(dir);
        var (privatePem, publicKey) = ToolSignature.CreateKey();
        var file = Path.Combine(dir, "private.pem");
        if (File.Exists(file)) throw new IOException($"{file} exists; not overwriting a key.");
        File.WriteAllText(file, privatePem);
        File.WriteAllText(Path.Combine(dir, "public.txt"), publicKey + Environment.NewLine);
        Console.WriteLine($"public key: {publicKey}");
        return 0;
    }

    private static int Pack(Dictionary<string, string> o)
    {
        var dir = Path.GetFullPath(o["dir"]);
        var entryName = o["entry"];
        var entryPath = Path.Combine(dir, entryName);
        if (!File.Exists(entryPath)) throw new IOException($"{entryPath} does not exist.");
        var platform = o["platform"];
        var key = o.TryGetValue("key", out var keyFile) ? File.ReadAllText(keyFile)
            : Environment.GetEnvironmentVariable("HELM_TOOL_SIGNING_KEY") ?? throw new ArgumentException("No key: --key or HELM_TOOL_SIGNING_KEY.");

        // The tool's id from its own code, so the package and the tool never disagree (--id for an Android entry,
        // which cannot be loaded on a PC; Helm still checks the two match when it loads the package).
        string id;
        if (o.TryGetValue("id", out var given)) id = given;
        else
        {
            var probe = ToolInstance.Load(entryPath, o["version"], expectedId: null, development: true);
            try { id = probe.Info.Id; }
            finally { probe.Dispose(); }
        }

        var files = Directory.GetFiles(dir)
            .Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
            .Where(f => !HostAssemblies.Any(h => Path.GetFileName(f).StartsWith(h, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal).ToList();
        if (!files.Any(f => Path.GetFileName(f).Equals(entryName, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"{entryName} looks like one of Helm's own assemblies; rename the tool's project.");

        var manifest = new ToolManifest
        {
            Id = id,
            Version = o["version"],
            Sdk = o.GetValueOrDefault("sdk", Helm.Sdk.SdkVersion.Current.ToString(2)),
            Platform = platform,
            Entry = "lib/" + entryName,
            Channel = o.GetValueOrDefault("channel", "stable"),
            Commit = o.GetValueOrDefault("commit"),
            BuiltAt = DateTimeOffset.UtcNow,
            Files = files.ToDictionary(f => "lib/" + Path.GetFileName(f), f => ToolSignature.Sha256(File.ReadAllBytes(f)), StringComparer.Ordinal),
        };
        var manifestBytes = manifest.ToUtf8();
        ToolManifest.Parse(manifestBytes);   // the same checks Helm makes

        var output = Path.GetFullPath(o["out"]);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        if (File.Exists(output)) File.Delete(output);
        using (var zip = ZipFile.Open(output, ZipArchiveMode.Create))
        {
            zip.CreateEntry("manifest.json").Open().Using(s => s.Write(manifestBytes));
            zip.CreateEntry("signature").Open().Using(s => s.Write(System.Text.Encoding.ASCII.GetBytes(ToolSignature.Sign(manifestBytes, key))));
            foreach (var file in files) zip.CreateEntryFromFile(file, "lib/" + Path.GetFileName(file));
        }
        Console.WriteLine($"{id} {manifest.Version} ({platform}, {files.Count} files) → {output}");
        Console.WriteLine($"signed by {ToolSignature.PublicKeyOf(key)}");
        return 0;
    }

    private static void Using(this Stream stream, Action<Stream> write)
    {
        using (stream) write(stream);
    }

    private static Dictionary<string, string> Options(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length) throw new ArgumentException($"Unexpected “{args[i]}”.");
            o[args[i][2..]] = args[++i];
        }
        foreach (var required in new[] { "dir", "entry", "platform", "version", "out" })
            if (!o.ContainsKey(required)) throw new ArgumentException($"--{required} is required.");
        return o;
    }

    private static int Usage()
    {
        Console.Error.WriteLine("helm-toolpack keygen <dir>");
        Console.Error.WriteLine("helm-toolpack pack --dir <build output> --entry <Entry.dll> --platform windows|android --version <x.y.z> --key <private.pem> --out <zip>");
        return 2;
    }
}

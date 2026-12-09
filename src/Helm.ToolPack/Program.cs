using System.IO.Compression;
using Helm.ToolHost;

namespace Helm.ToolPack;

/// <summary>
/// helm-toolpack keygen &lt;dir&gt;
/// helm-toolpack check --dir &lt;build output&gt;
/// helm-toolpack pack --dir &lt;build output&gt; --entry &lt;Entry.dll&gt; --platform windows|android --version 1.2.3
///                    [--channel stable] [--commit sha] [--sdk 1.0] --key &lt;private.pem&gt; (or env HELM_TOOL_SIGNING_KEY) --out &lt;zip&gt;
/// helm-toolpack index-add --index &lt;tool-index.json&gt; --zip &lt;package&gt; --url &lt;download url&gt; [--channel preview] --key …
/// helm-toolpack index-promote --index &lt;tool-index.json&gt; --id &lt;id&gt; --version &lt;x.y.z&gt; --key …
/// helm-toolpack index-remove --index &lt;tool-index.json&gt; --id &lt;id&gt; --key …
/// The index commands write the index and its signature (&lt;index&gt;.sig); a missing index starts empty.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            var rest = args.Skip(1).ToArray();
            return args.FirstOrDefault() switch
            {
                "keygen" when args.Length == 2 => KeyGen(args[1]),
                "check" => Check(Options(rest, "dir")),
                "pack" => Pack(Options(rest, "dir", "entry", "platform", "version", "out")),
                "index-add" => IndexAdd(Options(rest, "index", "zip", "url")),
                "index-promote" => IndexPromote(Options(rest, "index", "id", "version")),
                "index-remove" => IndexRemove(Options(rest, "index", "id")),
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

    private static string Key(Dictionary<string, string> o) =>
        o.TryGetValue("key", out var keyFile) ? File.ReadAllText(keyFile)
        : Environment.GetEnvironmentVariable("HELM_TOOL_SIGNING_KEY") is { Length: > 0 } key ? key
        : throw new ArgumentException("No key: --key or HELM_TOOL_SIGNING_KEY.");

    /// <summary>The SDK check: the build's own assemblies reference only the SDK set of Helm's.</summary>
    private static int Check(Dictionary<string, string> o)
    {
        var problems = ToolSdkCheck.Problems(Path.GetFullPath(o["dir"]));
        foreach (var problem in problems) Console.Error.WriteLine($"error: {problem}");
        if (problems.Count == 0) Console.WriteLine($"SDK check passed ({ToolSdkCheck.OwnAssemblies(o["dir"]).Count} assemblies).");
        return problems.Count == 0 ? 0 : 1;
    }

    private static int Pack(Dictionary<string, string> o)
    {
        var dir = Path.GetFullPath(o["dir"]);
        var entryName = o["entry"];
        var entryPath = Path.Combine(dir, entryName);
        if (!File.Exists(entryPath)) throw new IOException($"{entryPath} does not exist.");
        var platform = o["platform"];
        var key = Key(o);
        if (ToolSdkCheck.Problems(dir) is { Count: > 0 } problems) throw new ArgumentException(string.Join(Environment.NewLine, problems));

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
            .Where(f => !ToolSdkCheck.IsHostAssembly(Path.GetFileName(f)))
            .Order(StringComparer.Ordinal).ToList();
        // Native parts (tool.json "native", built by CI into native/<name>/<arch>/): carried and verified like the rest,
        // never loaded as assemblies (IToolFiles gives the tool their paths).
        var native = Path.Combine(dir, "native");
        if (Directory.Exists(native))
            files.AddRange(Directory.GetFiles(native, "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal));
        string LibPath(string file) => "lib/" + Path.GetRelativePath(dir, file).Replace(Path.DirectorySeparatorChar, '/');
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
            Files = files.ToDictionary(LibPath, f => ToolSignature.Sha256(File.ReadAllBytes(f)), StringComparer.Ordinal),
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
            foreach (var file in files) zip.CreateEntryFromFile(file, LibPath(file));
        }
        Console.WriteLine($"{id} {manifest.Version} ({platform}, {files.Count} files) → {output}");
        Console.WriteLine($"signed by {ToolSignature.PublicKeyOf(key)}");
        return 0;
    }

    /// <summary>Lists a package in the index (its id, version, SDK and commit from its own manifest) and signs the index.</summary>
    private static int IndexAdd(Dictionary<string, string> o)
    {
        var key = Key(o);
        var zipPath = Path.GetFullPath(o["zip"]);
        ToolManifest manifest;
        using (var zip = ZipFile.OpenRead(zipPath))
        {
            var entry = zip.GetEntry("manifest.json") ?? throw new ToolPackageException($"{zipPath} has no manifest.json.");
            using var stream = entry.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            manifest = ToolManifest.Parse(memory.ToArray());
        }
        var channel = o.GetValueOrDefault("channel", Helm.ToolHost.Updates.ToolIndex.Preview);
        var index = ReadIndex(o["index"]).With(manifest.Id, manifest.Platform, channel,
            new Helm.ToolHost.Updates.ToolIndexEntry(manifest.Version, o["url"], ToolSignature.Sha256(File.ReadAllBytes(zipPath)), manifest.Sdk, manifest.Commit, manifest.BuiltAt),
            DateTimeOffset.UtcNow);
        WriteIndex(o["index"], index, key);
        Console.WriteLine($"index: {manifest.Id} {manifest.Version} ({manifest.Platform}, {channel})");
        return 0;
    }

    /// <summary>Makes a tool's preview version the stable one on every platform it has, and signs the index.</summary>
    private static int IndexPromote(Dictionary<string, string> o)
    {
        var key = Key(o);
        var index = ReadIndex(o["index"]).Promote(o["id"], o["version"], DateTimeOffset.UtcNow);
        WriteIndex(o["index"], index, key);
        Console.WriteLine($"index: {o["id"]} {o["version"]} is stable");
        return 0;
    }

    /// <summary>Takes a tool out of the index (its source left the repository) and signs the index.</summary>
    private static int IndexRemove(Dictionary<string, string> o)
    {
        var key = Key(o);
        var index = ReadIndex(o["index"]).Without(o["id"], DateTimeOffset.UtcNow);
        WriteIndex(o["index"], index, key);
        Console.WriteLine($"index: {o["id"]} removed");
        return 0;
    }

    private static Helm.ToolHost.Updates.ToolIndex ReadIndex(string path) =>
        File.Exists(path) ? Helm.ToolHost.Updates.ToolIndex.Parse(File.ReadAllBytes(path)) : new Helm.ToolHost.Updates.ToolIndex();

    private static void WriteIndex(string path, Helm.ToolHost.Updates.ToolIndex index, string key)
    {
        var bytes = index.ToUtf8();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, bytes);
        File.WriteAllText(path + ".sig", ToolSignature.Sign(bytes, key));
        Console.WriteLine($"signed by {ToolSignature.PublicKeyOf(key)}");
    }

    private static void Using(this Stream stream, Action<Stream> write)
    {
        using (stream) write(stream);
    }

    private static Dictionary<string, string> Options(string[] args, params string[] required)
    {
        var o = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length) throw new ArgumentException($"Unexpected “{args[i]}”.");
            o[args[i][2..]] = args[++i];
        }
        foreach (var name in required)
            if (!o.ContainsKey(name)) throw new ArgumentException($"--{name} is required.");
        return o;
    }

    private static int Usage()
    {
        Console.Error.WriteLine("helm-toolpack keygen <dir>");
        Console.Error.WriteLine("helm-toolpack check --dir <build output>");
        Console.Error.WriteLine("helm-toolpack pack --dir <build output> --entry <Entry.dll> --platform windows|android --version <x.y.z> --key <private.pem> --out <zip>");
        Console.Error.WriteLine("helm-toolpack index-add --index <tool-index.json> --zip <package> --url <download url> [--channel preview] --key <private.pem>");
        Console.Error.WriteLine("helm-toolpack index-promote --index <tool-index.json> --id <id> --version <x.y.z> --key <private.pem>");
        return 2;
    }
}

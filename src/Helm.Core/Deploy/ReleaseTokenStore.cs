using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Helm.Core.Sync;
using Konscious.Security.Cryptography;

namespace Helm.Core.Deploy;

/// <summary>Argon2id parameters, kept with the sealed token.</summary>
public sealed record PatternKdf(
    [property: JsonPropertyName("memoryKib")] int MemoryKib,
    [property: JsonPropertyName("passes")] int Passes,
    [property: JsonPropertyName("lanes")] int Lanes,
    [property: JsonPropertyName("salt")] byte[] Salt)
{
    /// <summary>256 MiB, 3 passes: about two seconds on a PC, so each guess at a stolen file costs as much.</summary>
    public static PatternKdf Default() => new(256 * 1024, 3, 4, RandomNumberGenerator.GetBytes(16));

    internal bool IsSupported => MemoryKib is >= 8 * 1024 and <= 1024 * 1024 && Passes is >= 1 and <= 20 && Lanes is >= 1 and <= 16 && Salt.Length == 16;
}

/// <summary>What is known about the saved token without opening it.</summary>
/// <param name="Repository">"owner/name" the token is for.</param>
/// <param name="ExpiresAt">When GitHub says the token stops working; null when it did not say.</param>
public sealed record ReleaseTokenInfo(string Repository, DateTimeOffset SavedAt, DateTimeOffset? ExpiresAt, int Failures, DateTimeOffset? WaitUntil);

public enum UnlockOutcome
{
    Opened,
    /// <summary>Wrong pattern; <see cref="UnlockResult.TriesLeft"/> more before the token is wiped.</summary>
    Wrong,
    /// <summary>Too many wrong patterns lately: try again after <see cref="UnlockResult.WaitUntil"/>.</summary>
    Waiting,
    /// <summary>The last try was wrong too: the token is gone and must be pasted again.</summary>
    Wiped,
    /// <summary>No token is saved.</summary>
    Missing,
}

public sealed record UnlockResult(UnlockOutcome Outcome, string? Token = null, int TriesLeft = 0, DateTimeOffset? WaitUntil = null);

/// <summary>
/// The GitHub token that approves releases, sealed twice on disk: AES-256-GCM under a key made from the drawn pattern
/// (Argon2id), then the platform's protection (DPAPI for this Windows user). Without the pattern the token cannot be
/// read, even by code that reads Helm's files as this user. Wrong patterns are counted: the 3rd waits 30 s, the 4th
/// 5 min, the 5th wipes the token. Not synced, never logged.
/// </summary>
public sealed class ReleaseTokenStore(string file, ISecretProtector protector, Func<DateTimeOffset>? clock = null, Func<PatternKdf>? newKdf = null)
{
    public const int MaxTries = 5;
    private const string Purpose = "helm.release-token";
    private const string Aad = "helm.release-token.v1";
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly Func<PatternKdf> _newKdf = newKdf ?? PatternKdf.Default;

    public bool Exists => File.Exists(file);

    /// <summary>The saved token's details; null when none is saved or the file cannot be read here.</summary>
    public ReleaseTokenInfo? Info()
    {
        var saved = Read();
        return saved is null ? null : new ReleaseTokenInfo(saved.Repository, saved.SavedAt, saved.ExpiresAt, saved.Failures, saved.WaitUntil);
    }

    /// <summary>Seals <paramref name="token"/> under <paramref name="pattern"/> (replacing any saved token). Slow: off the UI thread.</summary>
    /// <exception cref="ArgumentException">The pattern is too weak (<see cref="UnlockPattern.Weakness"/>).</exception>
    public async Task SaveAsync(string token, IReadOnlyList<int> pattern, string repository, DateTimeOffset? expiresAt)
    {
        if (UnlockPattern.Weakness(pattern) is { } weak) throw new ArgumentException(weak, nameof(pattern));
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("The token is empty.", nameof(token));
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var kdf = _newKdf();
            var key = await Task.Run(() => Key(pattern, kdf)).ConfigureAwait(false);
            var plain = Encoding.UTF8.GetBytes(token.Trim());
            try
            {
                var sealedToken = Seal(key, plain);
                Write(new Saved(repository, _now(), expiresAt, kdf, sealedToken, 0, null));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
                CryptographicOperations.ZeroMemory(plain);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Opens the token with a drawn pattern. Slow: off the UI thread.</summary>
    public async Task<UnlockResult> UnlockAsync(IReadOnlyList<int> pattern)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var saved = Read();
            if (saved is null) return new UnlockResult(UnlockOutcome.Missing);
            if (saved.WaitUntil is { } wait && wait > _now()) return new UnlockResult(UnlockOutcome.Waiting, TriesLeft: MaxTries - saved.Failures, WaitUntil: wait);
            if (!saved.Kdf.IsSupported) return new UnlockResult(UnlockOutcome.Missing);

            var key = await Task.Run(() => Key(pattern, saved.Kdf)).ConfigureAwait(false);
            try
            {
                var plain = Open(key, saved.Sealed);
                if (plain is not null)
                {
                    var token = Encoding.UTF8.GetString(plain);
                    CryptographicOperations.ZeroMemory(plain);
                    if (saved.Failures != 0) Write(saved with { Failures = 0, WaitUntil = null });
                    return new UnlockResult(UnlockOutcome.Opened, token, MaxTries);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }

            var failures = saved.Failures + 1;
            if (failures >= MaxTries)
            {
                DeleteFile();
                return new UnlockResult(UnlockOutcome.Wiped);
            }
            DateTimeOffset? until = failures switch
            {
                3 => _now().AddSeconds(30),
                4 => _now().AddMinutes(5),
                _ => null,
            };
            Write(saved with { Failures = failures, WaitUntil = until });
            return until is null
                ? new UnlockResult(UnlockOutcome.Wrong, TriesLeft: MaxTries - failures)
                : new UnlockResult(UnlockOutcome.Waiting, TriesLeft: MaxTries - failures, WaitUntil: until);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Seals the same token under a new pattern; the old pattern must open it (counts as a try).</summary>
    public async Task<UnlockResult> ChangePatternAsync(IReadOnlyList<int> oldPattern, IReadOnlyList<int> newPattern)
    {
        if (UnlockPattern.Weakness(newPattern) is { } weak) throw new ArgumentException(weak, nameof(newPattern));
        var opened = await UnlockAsync(oldPattern).ConfigureAwait(false);
        if (opened.Outcome != UnlockOutcome.Opened) return opened;
        var info = Info()!;
        await SaveAsync(opened.Token!, newPattern, info.Repository, info.ExpiresAt).ConfigureAwait(false);
        return opened with { Token = null };
    }

    /// <summary>Forgets the token (it still works on GitHub until revoked there).</summary>
    public void Delete()
    {
        _gate.Wait();
        try
        {
            DeleteFile();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void DeleteFile()
    {
        if (!File.Exists(file)) return;
        // Overwrite first: the sealed bytes should not linger in free disk space as an offline target.
        try
        {
            File.WriteAllBytes(file, RandomNumberGenerator.GetBytes((int)Math.Min(new FileInfo(file).Length, 64 * 1024)));
        }
        catch (IOException)
        {
        }
        File.Delete(file);
    }

    private static byte[] Key(IReadOnlyList<int> pattern, PatternKdf kdf)
    {
        var secret = UnlockPattern.Secret(pattern);
        try
        {
            using var argon = new Argon2id(secret) { Salt = kdf.Salt, MemorySize = kdf.MemoryKib, Iterations = kdf.Passes, DegreeOfParallelism = kdf.Lanes };
            return argon.GetBytes(32);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    private static byte[] Seal(byte[] key, byte[] plain)
    {
        var output = new byte[12 + 16 + plain.Length];
        RandomNumberGenerator.Fill(output.AsSpan(0, 12));
        using var gcm = new AesGcm(key, 16);
        gcm.Encrypt(output.AsSpan(0, 12), plain, output.AsSpan(28), output.AsSpan(12, 16), Encoding.UTF8.GetBytes(Aad));
        return output;
    }

    private static byte[]? Open(byte[] key, byte[] sealedData)
    {
        if (sealedData.Length < 28) return null;
        var plain = new byte[sealedData.Length - 28];
        using var gcm = new AesGcm(key, 16);
        try
        {
            gcm.Decrypt(sealedData.AsSpan(0, 12), sealedData.AsSpan(28), sealedData.AsSpan(12, 16), plain, Encoding.UTF8.GetBytes(Aad));
            return plain;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plain);
            return null;
        }
    }

    private Saved? Read()
    {
        if (!File.Exists(file)) return null;
        try
        {
            var plain = protector.Unprotect(File.ReadAllBytes(file), Purpose);
            return JsonSerializer.Deserialize<Saved>(plain, Json);
        }
        catch (Exception e) when (e is CryptographicException or JsonException or IOException)
        {
            return null;
        }
    }

    private void Write(Saved saved)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + ".tmp";
        File.WriteAllBytes(temp, protector.Protect(JsonSerializer.SerializeToUtf8Bytes(saved, Json), Purpose));
        File.Move(temp, file, overwrite: true);
    }

    private sealed record Saved(
        [property: JsonPropertyName("repository")] string Repository,
        [property: JsonPropertyName("savedAt")] DateTimeOffset SavedAt,
        [property: JsonPropertyName("expiresAt")] DateTimeOffset? ExpiresAt,
        [property: JsonPropertyName("kdf")] PatternKdf Kdf,
        [property: JsonPropertyName("sealed")] byte[] Sealed,
        [property: JsonPropertyName("failures")] int Failures,
        [property: JsonPropertyName("waitUntil")] DateTimeOffset? WaitUntil);
}

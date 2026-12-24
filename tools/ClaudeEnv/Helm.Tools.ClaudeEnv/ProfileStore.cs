using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using Helm.Sdk.Data;

namespace Helm.Tools.ClaudeEnv;

/// <summary>Env Switch's settings on this PC (not synced: tokens and folders are this PC's).</summary>
public sealed class ClaudeEnvSettings
{
    public List<SavedProfile> Profiles { get; set; } = [];

    /// <summary>Projects added by hand.</summary>
    public List<string> Added { get; set; } = [];

    /// <summary>What restarts with each project, by folder, as last chosen.</summary>
    public Dictionary<string, RestartMode> Restart { get; set; } = [];

    /// <summary>The groups the user made: projects that change together.</summary>
    public List<SavedGroup> Together { get; set; } = [];

    /// <summary>
    /// Groups switched as a whole, each with the folders it had: one that is new there (a branch just checked out) gets the
    /// group's profile too, one that was changed on its own since keeps its own.
    /// </summary>
    public Dictionary<string, List<string>> Groups { get; set; } = [];

    /// <summary>
    /// Projects that follow the PC while their file still holds the PC's values, for sessions that run: a session keeps the
    /// old value of a variable that goes away. The values are taken out once no session of the project runs.
    /// </summary>
    public List<string> Leaving { get; set; } = [];
}

/// <param name="Id">Starts with <see cref="Prefix"/>: it stands where a project's folder does.</param>
/// <param name="Projects">Its projects, by the folder of their cards.</param>
public sealed record SavedGroup(string Id, string Name, List<string> Projects)
{
    public const string Prefix = "group:";
}

/// <param name="Secret">The variables as JSON, encrypted for this Windows user (DPAPI).</param>
public sealed record SavedProfile(string Id, string Name, int Look, string Secret);

/// <summary>The profiles, their variables encrypted at rest.</summary>
public sealed class ProfileStore(IToolSettingsStore<ClaudeEnvSettings> settings)
{
    public ClaudeEnvSettings Settings => settings.Current;

    public void Update(Action<ClaudeEnvSettings> change) => settings.Update(change);

    /// <summary>The account first. A profile this Windows user cannot decrypt is left out (and kept in the file).</summary>
    public IReadOnlyList<EnvProfile> Profiles()
    {
        var all = new List<EnvProfile> { EnvProfile.Account };
        foreach (var saved in Settings.Profiles)
        {
            try
            {
                all.Add(new(saved.Id, saved.Name, JsonSerializer.Deserialize<Dictionary<string, string>>(Dpapi.Unprotect(Convert.FromBase64String(saved.Secret)))!, saved.Look));
            }
            catch (Exception e) when (e is Win32Exception or FormatException or JsonException)
            {
                // Made by another Windows user or damaged.
            }
        }
        return all;
    }

    public void Save(EnvProfile profile)
    {
        var saved = new SavedProfile(profile.Id, profile.Name, profile.Look, Convert.ToBase64String(Dpapi.Protect(JsonSerializer.SerializeToUtf8Bytes(profile.Variables))));
        Update(s =>
        {
            var i = s.Profiles.FindIndex(p => p.Id == profile.Id);
            if (i < 0) s.Profiles.Add(saved);
            else s.Profiles[i] = saved;
        });
    }

    public void Delete(string id) => Update(s => s.Profiles.RemoveAll(p => p.Id == id));
}

/// <summary>Windows' encryption for the signed-in user (crypt32).</summary>
internal static class Dpapi
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { public int Size; public nint Data; }

    [DllImport("crypt32", SetLastError = true)]
    private static extern bool CryptProtectData(ref Blob input, nint description, nint entropy, nint reserved, nint prompt, int flags, out Blob output);

    [DllImport("crypt32", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob input, nint description, nint entropy, nint reserved, nint prompt, int flags, out Blob output);

    [DllImport("kernel32")]
    private static extern nint LocalFree(nint memory);

    public static byte[] Protect(byte[] data) => Run(data, protect: true);

    public static byte[] Unprotect(byte[] data) => Run(data, protect: false);

    private static byte[] Run(byte[] data, bool protect)
    {
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var input = new Blob { Size = data.Length, Data = pin.AddrOfPinnedObject() };
            const int noPrompt = 1;
            Blob output;
            if (!(protect ? CryptProtectData(ref input, 0, 0, 0, 0, noPrompt, out output) : CryptUnprotectData(ref input, 0, 0, 0, 0, noPrompt, out output)))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            var result = new byte[output.Size];
            Marshal.Copy(output.Data, result, 0, output.Size);
            LocalFree(output.Data);
            return result;
        }
        finally
        {
            pin.Free();
        }
    }
}

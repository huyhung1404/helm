using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Helm.Tools.NovelReader.Speech;

/// <summary>What tells two recordings of a sentence apart; synthesized sound is held in memory under these keys only.</summary>
public static class SpeechKeys
{
    /// <summary>What makes two recordings of a text the same: the voice and its speed, pitch and volume.</summary>
    public static string Profile(SpeechVoice voice, SpeechOptions options) =>
        string.Create(CultureInfo.InvariantCulture, $"{voice.Id}|{options.Rate:0.##}|{options.Pitch:0.##}|{options.Volume:0.##}");

    /// <summary>A sentence's key: a hash of the profile and the text.</summary>
    public static string Key(string profile, string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile + "|" + text)), 0, 16).ToLowerInvariant();

}

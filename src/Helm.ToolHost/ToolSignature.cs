using System.Security.Cryptography;

namespace Helm.ToolHost;

/// <summary>
/// The package signature: ECDSA P-256 with SHA-256 over the exact bytes of manifest.json (which holds every file's
/// hash), stored base64 in the package's "signature" file.
/// </summary>
public static class ToolSignature
{
    public static string Sign(byte[] manifest, string privateKeyPem)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        return Convert.ToBase64String(key.SignData(manifest, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    /// <summary>True when one of <paramref name="trustedKeys"/> (SubjectPublicKeyInfo, base64) signed it.</summary>
    public static bool Verify(byte[] manifest, string signatureBase64, IEnumerable<string> trustedKeys)
    {
        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(signatureBase64.Trim());
        }
        catch (FormatException)
        {
            return false;
        }
        foreach (var trusted in trustedKeys)
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(trusted), out _);
            if (key.VerifyData(manifest, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)) return true;
        }
        return false;
    }

    /// <summary>A new key pair: (private key PEM, public key base64). For `helm-toolpack keygen` and tests.</summary>
    public static (string PrivatePem, string PublicBase64) CreateKey()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (key.ExportPkcs8PrivateKeyPem(), Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
    }

    public static string PublicKeyOf(string privateKeyPem)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        return Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    }

    public static string Sha256(Stream content) => "sha256:" + Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    public static string Sha256(byte[] content) => "sha256:" + Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}

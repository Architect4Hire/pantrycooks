using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace PantryCooks.BuildingBlocks.Auth;

/// <summary>Reads the gateway's ECDSA P-256 keys from PEM, refusing anything else.</summary>
public static class EcdsaKeys
{
    /// <summary>
    /// A SubjectPublicKeyInfo PEM holding a P-256 public key. A private key is refused: signing material is never
    /// configured on a service.
    /// </summary>
    public static bool TryImportPublicKey(string? pem, out ECDsaSecurityKey? key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(pem) || !pem.Contains("-----BEGIN PUBLIC KEY-----", StringComparison.Ordinal)
            || pem.Contains("PRIVATE KEY", StringComparison.Ordinal))
        {
            return false;
        }

        return TryImport(pem, requirePrivate: false, out key);
    }

    /// <summary>A PKCS#8 PEM holding a P-256 private key. Only the gateway holds one.</summary>
    public static bool TryImportPrivateKey(string? pem, out ECDsaSecurityKey? key)
    {
        key = null;
        return !string.IsNullOrWhiteSpace(pem) && TryImport(pem, requirePrivate: true, out key);
    }

    private static bool TryImport(string pem, bool requirePrivate, out ECDsaSecurityKey? key)
    {
        key = null;

        // Not disposed: IdentityModel caches signature providers process-wide by key, so a disposed key could
        // break a provider still in use. Each is created once per process.
        var ecdsa = ECDsa.Create();
        try
        {
            ecdsa.ImportFromPem(pem);
            if (ecdsa.KeySize != 256)
            {
                ecdsa.Dispose();
                return false;
            }

            if (requirePrivate)
            {
                _ = ecdsa.ExportParameters(includePrivateParameters: true); // throws for a public-only key
            }

            key = new ECDsaSecurityKey(ecdsa);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
            // Never echo key material into a message.
            ecdsa.Dispose();
            return false;
        }
    }
}

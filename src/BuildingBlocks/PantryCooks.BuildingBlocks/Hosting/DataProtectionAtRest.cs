using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace PantryCooks.BuildingBlocks.Hosting;

/// <summary>
/// Encrypts a Data Protection key ring at rest (section <c>DataProtection</c>). A key ring kept in a database or in
/// Redis is otherwise stored as plain XML, and anyone who can read it can forge what it protects: Identity's reset
/// and confirmation tokens, the gateway's session cookie (RP.0.5 review, PC-38).
/// </summary>
/// <remarks>
/// Outside Development a host refuses to start without a key-encryption certificate; in Development the ring stays
/// readable, on a developer's own machine, so a clean clone runs with nothing to provision.
/// </remarks>
public static class DataProtectionAtRest
{
    public const string SectionName = "DataProtection";

    /// <summary>A PKCS#12 (PFX) certificate with its private key, base64. A secret: an Aspire secret parameter or the deployment's store.</summary>
    public const string CertificateKey = "DataProtection:KeyEncryptionCertificate";

    /// <summary>The PFX's password, if it has one. A secret.</summary>
    public const string CertificatePasswordKey = "DataProtection:KeyEncryptionCertificatePassword";

    public static IDataProtectionBuilder ProtectKeysAtRest(
        this IDataProtectionBuilder builder, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var encoded = configuration[CertificateKey];
        if (string.IsNullOrWhiteSpace(encoded))
        {
            return environment.IsDevelopment()
                ? builder
                : throw new InvalidOperationException(
                    $"{CertificateKey} is not configured. Outside Development the Data Protection key ring is encrypted at rest; supply the certificate as a secret.");
        }

        byte[] pfx;
        try
        {
            pfx = Convert.FromBase64String(encoded);
        }
        catch (FormatException)
        {
            // Never echo the value.
            throw new InvalidOperationException($"{CertificateKey} is not base64.");
        }

        var certificate = X509CertificateLoader.LoadPkcs12(pfx, configuration[CertificatePasswordKey]);
        if (!certificate.HasPrivateKey)
        {
            throw new InvalidOperationException($"{CertificateKey} has no private key, so the key ring could not be read back.");
        }

        return builder.ProtectKeysWithCertificate(certificate);
    }
}

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using PantryCooks.BuildingBlocks.Hosting;

namespace PantryCooks.BuildingBlocks.Tests.Auth;

/// <summary>
/// A key ring kept in a database or Redis is encrypted at rest outside Development (RP.0.5 review, PC-38): otherwise
/// whoever reads it can forge reset tokens and session cookies.
/// </summary>
public sealed class DataProtectionAtRestTests
{
    private static IHostEnvironment Environment(string name) => new HostingEnvironment { EnvironmentName = name };

    private static IConfiguration Configuration(string? certificate = null) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [DataProtectionAtRest.CertificateKey] = certificate })
            .Build();

    [Fact]
    public void Outside_development_a_host_will_not_start_without_a_key_encryption_certificate()
    {
        var services = new ServiceCollection();

        var refused = Assert.Throws<InvalidOperationException>(() =>
            services.AddDataProtection().ProtectKeysAtRest(Configuration(), Environment(Environments.Production)));

        Assert.Contains(DataProtectionAtRest.CertificateKey, refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void In_development_the_ring_may_stay_readable_on_the_developers_own_machine() =>
        new ServiceCollection().AddDataProtection().ProtectKeysAtRest(Configuration(), Environment(Environments.Development));

    [Fact]
    public void With_the_certificate_the_stored_key_is_encrypted()
    {
        using var key = RSA.Create(2048);
        using var certificate = new CertificateRequest("CN=pantrycooks-test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var pfx = Convert.ToBase64String(certificate.Export(X509ContentType.Pkcs12));

        var store = new MemoryRepository();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection()
            .ProtectKeysAtRest(Configuration(pfx), Environment(Environments.Production))
            .Services.Configure<KeyManagementOptions>(options => options.XmlRepository = store);

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("payload"u8.ToArray());

        var stored = Assert.Single(store.GetAllElements());
        Assert.Contains("encryptedSecret", stored.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("<masterKey", stored.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_certificate_that_is_not_base64_is_refused_without_echoing_it() =>
        Assert.DoesNotContain("not-a-pfx", Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddDataProtection().ProtectKeysAtRest(Configuration("not-a-pfx!"), Environment(Environments.Production)))
            .Message, StringComparison.Ordinal);

    private sealed class MemoryRepository : IXmlRepository
    {
        private readonly List<XElement> elements = [];

        public IReadOnlyCollection<XElement> GetAllElements() => [.. elements];

        public void StoreElement(XElement element, string friendlyName) => elements.Add(element);
    }
}

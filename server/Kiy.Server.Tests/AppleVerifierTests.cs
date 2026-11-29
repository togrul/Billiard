using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Kiy.Server.Store;
using Microsoft.Extensions.Configuration;
using Xunit;

/// <summary>Builds an Apple-shaped certificate chain of our own and checks the JWS verification against it.</summary>
public class AppleVerifierTests
{
    private const string LeafOid = "1.2.840.113635.100.6.11.1", IntermediateOid = "1.2.840.113635.100.6.2.1";

    private sealed class Chain
    {
        public X509Certificate2 Root, Intermediate, Leaf;
        public ECDsa LeafKey;
    }

    private static Chain MakeChain(bool appleMarkers = true)
    {
        using ECDsa rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var rootReq = new CertificateRequest("CN=Test Root", rootKey, HashAlgorithmName.SHA256);
        rootReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rootReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        X509Certificate2 root = rootReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));

        ECDsa interKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var interReq = new CertificateRequest("CN=Test Intermediate", interKey, HashAlgorithmName.SHA256);
        interReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        interReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        if (appleMarkers) interReq.CertificateExtensions.Add(new X509Extension(IntermediateOid, new byte[] { 5, 0 }, false));
        X509Certificate2 inter = interReq.Create(root, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(4), new byte[] { 1, 2 }).CopyWithPrivateKey(interKey);

        ECDsa leafKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var leafReq = new CertificateRequest("CN=Test Leaf", leafKey, HashAlgorithmName.SHA256);
        if (appleMarkers) leafReq.CertificateExtensions.Add(new X509Extension(LeafOid, new byte[] { 5, 0 }, false));
        X509Certificate2 leaf = leafReq.Create(inter, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(3), new byte[] { 3, 4 });
        return new Chain { Root = new X509Certificate2(root.Export(X509ContentType.Cert)), Intermediate = inter, Leaf = leaf, LeafKey = leafKey };
    }

    private static string Sign(Chain chain, object payload)
    {
        string header = AppleVerifier.B64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            alg = "ES256",
            x5c = new[] { Convert.ToBase64String(chain.Leaf.RawData), Convert.ToBase64String(chain.Intermediate.RawData), Convert.ToBase64String(chain.Root.RawData) },
        }));
        string body = AppleVerifier.B64Url(JsonSerializer.SerializeToUtf8Bytes(payload));
        byte[] sig = chain.LeafKey.SignData(Encoding.ASCII.GetBytes(header + "." + body), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return header + "." + body + "." + AppleVerifier.B64Url(sig);
    }

    private static AppleVerifier Verifier(X509Certificate2 root) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string> { ["Store:Apple:BundleId"] = "com.kiy.game" }).Build(), null, root);

    private static readonly object Good = new { bundleId = "com.kiy.game", productId = "kiy.gold.80", transactionId = "2000001" };

    [Fact]
    public async Task A_correctly_signed_transaction_is_accepted()
    {
        Chain chain = MakeChain();
        StoreVerification v = await Verifier(chain.Root).VerifyAsync("kiy.gold.80", Sign(chain, Good), default);
        Assert.True(v.Valid, v.Error);
        Assert.Equal("2000001", v.TransactionId);
    }

    [Fact]
    public async Task Tampering_wrong_product_wrong_app_foreign_roots_and_revocations_are_refused()
    {
        Chain chain = MakeChain();
        AppleVerifier apple = Verifier(chain.Root);
        string jws = Sign(chain, Good);

        string[] parts = jws.Split('.');
        string forged = parts[0] + "." + AppleVerifier.B64Url(JsonSerializer.SerializeToUtf8Bytes(new { bundleId = "com.kiy.game", productId = "kiy.gold.13000", transactionId = "2000001" })) + "." + parts[2];
        Assert.Equal("bad_signature", (await apple.VerifyAsync("kiy.gold.13000", forged, default)).Error);
        Assert.Equal("wrong_product", (await apple.VerifyAsync("kiy.gold.450", jws, default)).Error);
        Assert.Equal("wrong_bundle", (await apple.VerifyAsync("kiy.gold.80", Sign(chain, new { bundleId = "com.other", productId = "kiy.gold.80", transactionId = "1" }), default)).Error);
        Assert.Equal("revoked", (await apple.VerifyAsync("kiy.gold.80", Sign(chain, new { bundleId = "com.kiy.game", productId = "kiy.gold.80", transactionId = "1", revocationDate = 1 }), default)).Error);

        Chain stranger = MakeChain();
        Assert.Equal("invalid_chain", (await apple.VerifyAsync("kiy.gold.80", Sign(stranger, Good), default)).Error);
        Chain plain = MakeChain(appleMarkers: false);
        Assert.Equal("invalid_chain", (await Verifier(plain.Root).VerifyAsync("kiy.gold.80", Sign(plain, Good), default)).Error);
        Assert.Equal("invalid_receipt", (await apple.VerifyAsync("kiy.gold.80", "a.b.c", default)).Error);
    }

    [Fact]
    public void The_embedded_root_is_Apple_Root_CA_G3()
    {
        var apple = new AppleVerifier(new ConfigurationBuilder().Build(), null);
        using var s = typeof(AppleVerifier).Assembly.GetManifestResourceStream("AppleRootCA-G3.cer")!;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        var cert = new X509Certificate2(ms.ToArray());
        Assert.Equal("63343ABFB89A6A03EBB57E9B3F5FA7BE7C4F5C756F3017B3A8C488C3653E9179", Convert.ToHexString(SHA256.HashData(cert.RawData)));
    }
}

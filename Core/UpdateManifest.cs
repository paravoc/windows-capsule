using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DynamicIsland.Core;

// New releases require a separate signature from the publisher. A checksum on
// the download site alone is not an authorization to run an installer.
internal sealed record UpdateManifest(string Version, long Size, string Sha256, string TermsSha256, string Signature)
{
    internal const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE/zwY3UHCbxSwZFrS6qjCY1snLPyHITLexUH/wXrWZwGCafvsEX1e/YY7BsLYjWiovGLq8NPMDCRPbdqdmo8QuA==";
    internal const int MaxManifest = 4096;
    internal const long MaxInstaller = 512L * 1024 * 1024;
    internal static readonly Uri Feed = new("https://raw.githubusercontent.com/paravoc/windows-capsule/main/installer/update.json");
    internal Uri Download => new($"https://github.com/paravoc/windows-capsule/releases/download/v{Version}/Windows-Capsule-Setup.exe");
    internal System.Version Release => System.Version.Parse(Version);
    internal bool IsNewerThan(System.Version current) => Release > current;

    static bool Digest(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    internal byte[] Payload() => Encoding.UTF8.GetBytes(
        $"paravoc/windows-capsule/v1\n{Version}\n{Size.ToString(CultureInfo.InvariantCulture)}\n{Sha256}\n{TermsSha256}\n");

    internal static UpdateManifest Read(byte[] data) => Verify(data, Convert.FromBase64String(PublicKey));

    internal static UpdateManifest Verify(byte[] data, byte[] publicKey)
    {
        if (data.Length is 0 or > MaxManifest) throw new InvalidDataException();
        var m = JsonSerializer.Deserialize<UpdateManifest>(data, new JsonSerializerOptions {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 2
        });
        if (m == null || !System.Version.TryParse(m.Version, out var v) || v.Build < 0 ||
            v.Revision != -1 || v.ToString(3) != m.Version || m.Size is <= 0 or > MaxInstaller ||
            !Digest(m.Sha256) || !Digest(m.TermsSha256) || m.Signature is not {Length: 88})
            throw new InvalidDataException();
        using var key = ECDsa.Create();
        key.ImportSubjectPublicKeyInfo(publicKey, out int used);
        if (used != publicKey.Length || !key.VerifyData(m.Payload(), Convert.FromBase64String(m.Signature),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            throw new CryptographicException("Invalid update signature");
        return m;
    }

    internal bool SameTerms(string terms) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(terms.ReplaceLineEndings("\n").TrimEnd()))) == TermsSha256;

    internal void CheckFile(Stream input)
    {
        if (input.Length != Size || Convert.ToHexStringLower(SHA256.HashData(input)) != Sha256)
            throw new InvalidDataException("Installer does not match the signed release");
    }
}

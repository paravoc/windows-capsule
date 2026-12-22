using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using DynamicIsland.Core;

internal static class UpdateChecks
{
    // Nothing goes to the network. Any unexpected request fails the test.
    sealed class Fixture : HttpMessageHandler
    {
        internal readonly Queue<HttpResponseMessage> Replies = new();
        internal readonly List<Uri> Requests = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Requests.Add(request.RequestUri!);
            return Task.FromResult(Replies.Dequeue());
        }
    }

    // Exercise the real staging pipeline using local release files. Never launch the installer.
    internal static async Task Signed(Action<bool, string> check, string manifest, string installer, string terms)
    {
        var fixture = new Fixture();
        using var client = new HttpClient(fixture);
        var directory = Directory.CreateTempSubdirectory("capsule-release-");
        var feed = new UpdateFeed(client, directory.FullName);
        try
        {
            byte[] data = await File.ReadAllBytesAsync(manifest);
            var m = UpdateManifest.Read(data);
            check(m.SameTerms(await File.ReadAllTextAsync(terms)), "Signed terms match the installer");
            var old = new Version(1, 8, 4);
            fixture.Replies.Enqueue(new HttpResponseMessage { Content = new ByteArrayContent(data) });
            fixture.Replies.Enqueue(new HttpResponseMessage { Content = new StreamContent(File.OpenRead(installer)) });
            await feed.Stage(await feed.Fetch(default), old, null, default);
            check(fixture.Requests.SequenceEqual([UpdateManifest.Feed, m.Download]), "Only configured release URLs requested");
            check(feed.Ready(old) == m && feed.Ready(m.Release) == null, "Pending release eligible only for an older version");
            using (var verified = File.OpenRead(feed.Setup)) m.CheckFile(verified);
            using (var copy = File.OpenWrite(feed.Setup)) copy.WriteByte(0);
            bool rejected = false;
            try { using var modified = File.OpenRead(feed.Setup); m.CheckFile(modified); }
            catch (InvalidDataException) { rejected = true; }
            check(rejected, "Modified pending copy rejected before launch");
            var blocked = false;
            try { await feed.Stage(data, m.Release, null, default); }
            catch (InvalidDataException) { blocked = true; }
            check(blocked && fixture.Requests.Count == 2, "Same release cannot be downloaded again");
        }
        finally
        {
            File.Delete(feed.Pending);
            File.Delete(feed.Setup);
            directory.Delete();
        }
    }

    internal static async Task Run(Action<bool, string> check)
    {
        void Reject<T>(Action action, string test) where T : Exception
        {
            try { action(); }
            catch (T) { check(true, test); return; }
            throw new InvalidOperationException(test);
        }

        async Task RejectAsync<T>(Func<Task> action, string test) where T : Exception
        {
            try { await action(); }
            catch (T) { check(true, test); return; }
            throw new InvalidOperationException(test);
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] publicKey = key.ExportSubjectPublicKeyInfo();
        static byte[] Json(UpdateManifest m) => JsonSerializer.SerializeToUtf8Bytes(m, JsonSerializerOptions.Web);
        static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
        UpdateManifest Sign(UpdateManifest m) => m with {
            Signature = Convert.ToBase64String(key.SignData(m.Payload(), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
        };
        byte[] content = "sample"u8.ToArray();
        var m = Sign(new UpdateManifest("1.10.0", content.Length, Hash(content), Hash("a\nb"u8.ToArray()), ""));
        var data = Json(m);
        var release = UpdateManifest.Verify(data, publicKey);
        check(release == m && release.Download.AbsoluteUri ==
            "https://github.com/paravoc/windows-capsule/releases/download/v1.10.0/Windows-Capsule-Setup.exe",
            "Verified release resolves to its exact version on GitHub");
        check(release.IsNewerThan(new Version(1, 9, 9)) && !release.IsNewerThan(release.Release)
            && !release.IsNewerThan(new Version(1, 10, 1)), "Only a strictly newer release is eligible");
        check(release.SameTerms("a\r\nb\r\n") && !release.SameTerms("new"), "Terms comparison handles Windows line endings");
        Reject<CryptographicException>(() => UpdateManifest.Read(data), "The temporary signing key is not trusted by production");
        foreach (var (field, changed) in new[] {
            ("version", m with { Version = "2.0.0" }), ("size", m with { Size = m.Size + 1 }),
            ("installer hash", m with { Sha256 = m.TermsSha256 }), ("terms hash", m with { TermsSha256 = m.Sha256 })
        })
            Reject<CryptographicException>(() => UpdateManifest.Verify(Json(changed), publicKey), $"Signed {field} is required");

        foreach (string version in new[] { "1.0", "1.2.3.4", "01.2.3", "stable" })
            Reject<InvalidDataException>(() => UpdateManifest.Verify(Json(Sign(m with { Version = version })), publicKey),
                $"Reject invalid release version {version}");
        foreach (long size in new[] { 0L, UpdateManifest.MaxInstaller + 1 })
            Reject<InvalidDataException>(() => UpdateManifest.Verify(Json(Sign(m with { Size = size })), publicKey),
                $"Reject invalid installer size {size}");
        release.CheckFile(new MemoryStream(content));
        check(true, "Correct installer bytes are accepted");
        Reject<InvalidDataException>(() => release.CheckFile(new MemoryStream(content[..^1])), "Reject truncated installer");
        Reject<InvalidDataException>(() => release.CheckFile(new MemoryStream("broken"u8.ToArray())), "Reject same-size hash mismatch");

        var fixture = new Fixture();
        using var client = new HttpClient(fixture);
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var feed = new UpdateFeed(client, directory);
        var token = CancellationToken.None;
        static HttpResponseMessage Redirect(string to) => new(HttpStatusCode.Redirect) { Headers = { Location = new Uri(to) } };
        static HttpResponseMessage Bytes(byte[] data) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };
        var asset = "https://release-assets.githubusercontent.com/fixture";
        fixture.Replies.Enqueue(Redirect(asset));
        fixture.Replies.Enqueue(Bytes(data));
        check((await feed.Fetch(token)).SequenceEqual(data) && fixture.Requests.SequenceEqual([UpdateManifest.Feed, new Uri(asset)]),
            "Follow an approved HTTPS redirect");
        foreach (var url in new[] { "https://example.invalid/", "http://github.com/", "https://github.com:8443/" })
        {
            fixture.Replies.Enqueue(Redirect(url));
            await RejectAsync<InvalidDataException>(() => feed.Fetch(token), $"Reject redirect to {url}");
        }
        fixture.Replies.Enqueue(Bytes(new byte[UpdateManifest.MaxManifest + 1]));
        await RejectAsync<InvalidDataException>(() => feed.Fetch(token), "Reject oversized manifest");
        int before = fixture.Requests.Count;
        await RejectAsync<CryptographicException>(() => feed.Stage(data, new Version(1, 0, 0), null, token),
            "Staging rejects an untrusted release");
        check(before == fixture.Requests.Count && !Directory.Exists(directory), "Rejected release makes no transfer or staging files");
    }
}

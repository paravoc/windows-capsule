using System.IO;
using System.Net;
using System.Net.Http;

namespace DynamicIsland.Core;

// Network and staging are separate from launching. Nothing from the manifest
// chooses a local path, a command line or a download host.
internal sealed class UpdateFeed(HttpClient http, string directory)
{
    internal string Pending => Path.Combine(directory, "pending.json");
    internal string Setup => Path.Combine(directory, "Windows-Capsule-Setup.exe");
    static bool Allowed(Uri uri) => uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
        uri.UserInfo.Length == 0 && uri.Host is "github.com" or "raw.githubusercontent.com" or
        "release-assets.githubusercontent.com" or "objects.githubusercontent.com";

    async Task<HttpResponseMessage> Open(Uri url, CancellationToken token)
    {
        for (int i = 0; i < 5 && Allowed(url); i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("WindowsCapsule-Updates/1");
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.OK) return response;
            using (response)
            {
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) || response.Headers.Location == null)
                {
                    response.EnsureSuccessStatusCode();
                    throw new InvalidDataException();
                }
                url = new Uri(url, response.Headers.Location);
            }
        }
        throw new InvalidDataException("Unexpected release redirect");
    }

    static async Task Transfer(HttpResponseMessage response, Stream output, long limit,
        IProgress<int>? progress, CancellationToken token)
    {
        if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException();
        using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var buffer = new byte[81920];
        long received = 0;
        int previous = -1;
        int n;
        while ((n = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            received += n;
            if (received > limit) throw new InvalidDataException();
            await output.WriteAsync(buffer.AsMemory(0,n), token).ConfigureAwait(false);
            int percent = (int)(received * 100 / limit);
            if (previous != percent) progress?.Report(percent);
            previous = percent;
        }
    }

    internal async Task<byte[]> Fetch(CancellationToken token)
    {
        using var response = await Open(UpdateManifest.Feed, token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        await Transfer(response, buffer, UpdateManifest.MaxManifest, null, token).ConfigureAwait(false);
        return buffer.ToArray();
    }

    internal async Task Stage(byte[] data, Version current, IProgress<int>? progress, CancellationToken token)
    {
        var release = UpdateManifest.Read(data);
        if (!release.IsNewerThan(current)) throw new InvalidDataException("Not a newer release");
        Directory.CreateDirectory(directory);
        string part = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".part");
        try
        {
            using var response = await Open(release.Download, token).ConfigureAwait(false);
            using (var file = new FileStream(part, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true))
            {
                await Transfer(response, file, release.Size, progress, token).ConfigureAwait(false);
                file.Position = 0;
                release.CheckFile(file);
            }
            token.ThrowIfCancellationRequested();
            File.Move(part, Setup, true);
            await File.WriteAllBytesAsync(part, data, token).ConfigureAwait(false);
            File.Move(part, Pending, true);
        }
        finally { File.Delete(part); }
    }

    internal UpdateManifest? Ready(Version current)
    {
        if (!File.Exists(Pending) || !File.Exists(Setup)) return null;
        if (new FileInfo(Pending).Length > UpdateManifest.MaxManifest) throw new InvalidDataException();
        var release = UpdateManifest.Read(File.ReadAllBytes(Pending));
        return release.IsNewerThan(current) ? release : null;
    }
}

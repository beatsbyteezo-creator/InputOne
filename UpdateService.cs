using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace InputOne;

internal sealed record UpdateInfo(
    string Version,
    string Tag,
    string Notes,
    Uri InstallerUrl,
    long? InstallerSize,
    string? Sha256);

internal readonly record struct UpdateProgress(long Received, long? Total);

internal static class UpdateService
{
    private const string ApiUrl = "https://api.github.com/repos/beatsbyteezo-creator/InputOne/releases/latest";
    private const string AssetPrefix = "https://github.com/beatsbyteezo-creator/InputOne/releases/download/";
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("InputOne-Update/1.0");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    internal static async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestTimeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var response = await Http.GetAsync(ApiUrl, HttpCompletionOption.ResponseHeadersRead, requestTimeout.Token);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(requestTimeout.Token);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: requestTimeout.Token);
        var release = document.RootElement;
        string tag = release.GetProperty("tag_name").GetString() ?? string.Empty;
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latestVersion))
            return null;

        var currentVersion = typeof(UpdateService).Assembly.GetName().Version ?? new Version(0, 0, 0);
        if (latestVersion <= currentVersion)
            return null;

        var asset = release.GetProperty("assets").EnumerateArray()
            .FirstOrDefault(item => string.Equals(
                item.GetProperty("name").GetString(), "InputOne-Setup.exe", StringComparison.OrdinalIgnoreCase));
        if (asset.ValueKind != JsonValueKind.Object
            || !Uri.TryCreate(asset.GetProperty("browser_download_url").GetString(), UriKind.Absolute, out var installerUrl)
            || !installerUrl.AbsoluteUri.StartsWith(AssetPrefix, StringComparison.OrdinalIgnoreCase))
            return null;

        string notes = release.TryGetProperty("body", out var body)
            ? body.GetString() ?? string.Empty
            : string.Empty;
        if (string.IsNullOrWhiteSpace(notes))
            notes = release.TryGetProperty("name", out var name) ? name.GetString() ?? tag : tag;

        long? size = asset.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var length)
            ? length
            : null;
        string? digest = asset.TryGetProperty("digest", out var digestElement) ? digestElement.GetString() : null;
        string? sha256 = digest?.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) == true
            ? digest[7..]
            : null;

        return new UpdateInfo(latestVersion.ToString(3), tag, notes, installerUrl, size, sha256);
    }

    internal static async Task<string> DownloadInstallerAsync(
        UpdateInfo update,
        IProgress<UpdateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "InputOne", "Updates");
        Directory.CreateDirectory(folder);
        string destination = Path.Combine(folder, $"InputOne-Setup-{update.Tag}.exe");
        if (File.Exists(destination))
            File.Delete(destination);

        using var request = new HttpRequestMessage(HttpMethod.Get, update.InstallerUrl);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        long? total = response.Content.Headers.ContentLength ?? update.InstallerSize;

        await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                         65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            var buffer = new byte[65536];
            long received = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, cancellationToken)) != 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                received += read;
                progress?.Report(new UpdateProgress(received, total));
            }
        }

        var file = new FileInfo(destination);
        if (update.InstallerSize is long expectedSize && file.Length != expectedSize)
        {
            file.Delete();
            throw new InvalidDataException("O instalador baixado está incompleto.");
        }

        if (!string.IsNullOrWhiteSpace(update.Sha256))
        {
            await using var downloaded = File.OpenRead(destination);
            byte[] digest = await SHA256.HashDataAsync(downloaded, cancellationToken);
            string actual = Convert.ToHexString(digest);
            if (!actual.Equals(update.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                file.Delete();
                throw new InvalidDataException("A verificação do instalador falhou.");
            }
        }

        return destination;
    }
}

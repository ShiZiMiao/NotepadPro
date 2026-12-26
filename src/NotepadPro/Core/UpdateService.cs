using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace NotepadPro
{
    /// <summary>One downloadable file attached to a GitHub release.</summary>
    public sealed record UpdateAsset(string Name, string DownloadUrl, long Size, string? Digest = null);

    /// <summary>Metadata of the latest GitHub release.</summary>
    public sealed class UpdateInfo
    {
        public Version Version { get; init; } = new(0, 0, 0);
        public string TagName { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public string ReleaseNotes { get; init; } = string.Empty;
        public string ReleaseUrl { get; init; } = UpdateService.DefaultReleasesPageUrl;
        public UpdateAsset? Installer { get; init; }

        public string DisplayVersion => Version.ToString(3);
    }

    /// <summary>Result of comparing the running version with the latest release.</summary>
    public sealed record UpdateCheckResult(Version CurrentVersion, UpdateInfo? Latest, bool UpdateAvailable);

    /// <summary>
    /// Checks GitHub Releases for a newer NotepadPro version and downloads its
    /// installer. The network endpoint and current version are injectable so
    /// the logic can be unit tested without hitting GitHub.
    /// </summary>
    public sealed class UpdateService : IDisposable
    {
        public const string DefaultReleasesPageUrl =
            "https://github.com/ShiZiMiao/NotepadPro/releases";
        public const string DefaultLatestReleaseApiUrl =
            "https://api.github.com/repos/ShiZiMiao/NotepadPro/releases/latest";

        private readonly HttpClient _http;
        private readonly bool _ownsHttp;
        private readonly string _latestReleaseUrl;

        public Version CurrentVersion { get; }

        public UpdateService(
            HttpClient? httpClient = null,
            string? latestReleaseUrl = null,
            Version? currentVersion = null)
        {
            _ownsHttp = httpClient == null;
            _http = httpClient ?? CreateHttpClient();
            _latestReleaseUrl = latestReleaseUrl ?? DefaultLatestReleaseApiUrl;
            CurrentVersion = NormalizeVersion(currentVersion ?? GetAppVersion());
        }

        /// <summary>The running application's version, normalized to x.y.z.</summary>
        public static Version GetAppVersion()
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            return NormalizeVersion(version ?? new Version(1, 0, 0));
        }

        public static Version NormalizeVersion(Version version) =>
            new(Math.Max(0, version.Major), Math.Max(0, version.Minor), Math.Max(0, version.Build));

        /// <summary>
        /// Parses release tags such as "v1.1.0", "1.1.0" or "v1.1.0-beta.1"
        /// into a normalized x.y.z version. Returns null when unparseable.
        /// </summary>
        public static Version? ParseTagVersion(string? tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            var text = tag.Trim();
            if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];
            int suffix = text.IndexOfAny(new[] { '-', '+' });
            if (suffix >= 0) text = text[..suffix];
            if (!Version.TryParse(text, out var parsed)) return null;
            return NormalizeVersion(parsed);
        }

        public static bool IsNewer(Version current, Version latest) =>
            NormalizeVersion(latest).CompareTo(NormalizeVersion(current)) > 0;

        /// <summary>
        /// Picks the installer executable from release assets: prefers a name
        /// containing "setup" or "installer", otherwise falls back to any .exe.
        /// </summary>
        public static UpdateAsset? SelectInstallerAsset(IEnumerable<UpdateAsset> assets)
        {
            UpdateAsset? best = null;
            int bestScore = 0;
            foreach (var asset in assets)
            {
                if (string.IsNullOrWhiteSpace(asset.Name) ||
                    string.IsNullOrWhiteSpace(asset.DownloadUrl))
                    continue;
                if (!asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;

                int score = 1;
                var name = asset.Name.ToLowerInvariant();
                if (name.Contains("setup") || name.Contains("installer")) score = 3;
                if (best == null || score > bestScore)
                {
                    best = asset;
                    bestScore = score;
                }
            }
            return best;
        }

        /// <summary>
        /// Parses a GitHub "latest release" JSON payload. Returns null for draft
        /// or prerelease payloads or payloads without a valid version tag.
        /// </summary>
        public static UpdateInfo? ParseLatestRelease(string json)
        {
            using var doc = JsonDocument.Parse(json);
            return ParseLatestRelease(doc.RootElement);
        }

        public static UpdateInfo? ParseLatestRelease(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
                return null;
            if (root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True)
                return null;

            var tag = GetString(root, "tag_name");
            var version = ParseTagVersion(tag);
            if (version == null) return null;

            var title = GetString(root, "name");
            if (string.IsNullOrWhiteSpace(title)) title = tag;
            var releaseUrl = GetString(root, "html_url");
            if (string.IsNullOrWhiteSpace(releaseUrl)) releaseUrl = DefaultReleasesPageUrl;

            var assets = new List<UpdateAsset>();
            if (root.TryGetProperty("assets", out var array) && array.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in array.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var name = GetString(item, "name");
                    var url = GetString(item, "browser_download_url");
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url)) continue;
                    long size = item.TryGetProperty("size", out var sizeElement) &&
                                sizeElement.TryGetInt64(out var parsedSize) ? parsedSize : 0;
                    var digest = item.TryGetProperty("digest", out var digestElement) &&
                                 digestElement.ValueKind == JsonValueKind.String
                        ? digestElement.GetString()
                        : null;
                    assets.Add(new UpdateAsset(name, url, size, digest));
                }
            }

            return new UpdateInfo
            {
                Version = version,
                TagName = tag,
                Title = title,
                ReleaseNotes = GetString(root, "body"),
                ReleaseUrl = releaseUrl,
                Installer = SelectInstallerAsset(assets)
            };
        }

        private static string GetString(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString() ?? string.Empty
                : string.Empty;

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "NotepadPro-Updater");
            return client;
        }

        /// <summary>Queries GitHub for the latest release and compares versions.</summary>
        public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _latestReleaseUrl);
            request.Headers.TryAddWithoutValidation("User-Agent", $"NotepadPro/{CurrentVersion}");
            request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            // A repository without any published release answers 404.
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new UpdateCheckResult(CurrentVersion, null, false);

            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content
                .ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var doc = await JsonDocument
                .ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            var latest = ParseLatestRelease(doc.RootElement)
                ?? throw new InvalidDataException("The latest release has no valid version tag.");
            return new UpdateCheckResult(
                CurrentVersion, latest, IsNewer(CurrentVersion, latest.Version));
        }

        /// <summary>
        /// Downloads the release installer to <paramref name="destinationPath"/>
        /// and verifies its SHA-256 digest when GitHub provides one.
        /// </summary>
        public async Task DownloadInstallerAsync(
            UpdateInfo info,
            string destinationPath,
            IProgress<int>? progress = null,
            CancellationToken cancellationToken = default)
        {
            var installer = info.Installer
                ?? throw new InvalidOperationException("This release has no installer asset.");
            if (string.IsNullOrWhiteSpace(destinationPath))
                throw new ArgumentException("Destination path is required.", nameof(destinationPath));

            var directory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var tempPath = destinationPath + ".part";
            try
            {
                using var response = await _http
                    .GetAsync(installer.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                long total = response.Content.Headers.ContentLength ??
                             (installer.Size > 0 ? installer.Size : -1);
                long received = 0;
                int lastPercent = -1;
                progress?.Report(0);

                await using (var input = await response.Content
                    .ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
                await using (var output = new FileStream(
                    tempPath, FileMode.Create, FileAccess.Write, FileShare.None,
                    81920, useAsync: true))
                {
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await input
                        .ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                            .ConfigureAwait(false);
                        received += read;
                        if (total > 0)
                        {
                            int percent = (int)Math.Min(100, received * 100 / total);
                            if (percent != lastPercent)
                            {
                                lastPercent = percent;
                                progress?.Report(percent);
                            }
                        }
                    }
                }

                if (received == 0)
                    throw new InvalidDataException("The downloaded update package is empty.");

                await VerifyDigestAsync(tempPath, installer.Digest, cancellationToken)
                    .ConfigureAwait(false);
                File.Move(tempPath, destinationPath, overwrite: true);
                progress?.Report(100);
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                catch
                {
                    // Best-effort cleanup of the partial download.
                }
                throw;
            }
        }

        private static async Task VerifyDigestAsync(
            string filePath, string? digest, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(digest)) return;
            const string prefix = "sha256:";
            if (!digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return;

            await using var stream = File.OpenRead(filePath);
            var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            var actual = Convert.ToHexString(hash);
            var expected = digest[prefix.Length..].Trim();
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The downloaded update package failed SHA-256 verification.");
        }

        public void Dispose()
        {
            if (_ownsHttp) _http.Dispose();
        }
    }
}

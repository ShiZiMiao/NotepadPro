using System.Net;
using System.Security.Cryptography;
using System.Text;
using NotepadPro;

namespace NotepadPro.Tests
{
    public class UpdateServiceTests
    {
        private const string ReleaseJson = """
            {
              "tag_name": "v1.1.0",
              "name": "NotepadPro v1.1.0",
              "body": "## Changes\n- GitHub update check",
              "html_url": "https://github.com/ShiZiMiao/NotepadPro/releases/tag/v1.1.0",
              "draft": false,
              "prerelease": false,
              "assets": [
                {
                  "name": "NotepadPro-Setup-1.1.0.exe",
                  "browser_download_url": "https://github.com/ShiZiMiao/NotepadPro/releases/download/v1.1.0/NotepadPro-Setup-1.1.0.exe",
                  "size": 12345678,
                  "digest": "sha256:abcdef"
                },
                {
                  "name": "source.zip",
                  "browser_download_url": "https://example.invalid/source.zip",
                  "size": 1000
                }
              ]
            }
            """;

        [Theory]
        [InlineData("v1.1.0", 1, 1, 0)]
        [InlineData("1.1.0", 1, 1, 0)]
        [InlineData("V2.0", 2, 0, 0)]
        [InlineData("v1.2.3-beta.1", 1, 2, 3)]
        [InlineData("v1.2.3+build.5", 1, 2, 3)]
        public void ParseTagVersion_HandlesCommonTags(string tag, int major, int minor, int build)
        {
            Assert.Equal(new Version(major, minor, build), UpdateService.ParseTagVersion(tag));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not-a-version")]
        public void ParseTagVersion_InvalidTags_ReturnNull(string? tag)
        {
            Assert.Null(UpdateService.ParseTagVersion(tag));
        }

        [Theory]
        [InlineData("1.0.0", "1.1.0", true)]
        [InlineData("1.1.0", "1.1.0", false)]
        [InlineData("1.2.0", "1.1.9", false)]
        [InlineData("1.0.0", "1.0.1", true)]
        [InlineData("1.9.9", "2.0.0", true)]
        public void IsNewer_ComparesVersions(string current, string latest, bool expected)
        {
            Assert.Equal(expected, UpdateService.IsNewer(Version.Parse(current), Version.Parse(latest)));
        }

        [Fact]
        public void SelectInstallerAsset_PrefersSetupExecutable()
        {
            var assets = new[]
            {
                new UpdateAsset("NotepadPro-1.1.0.zip", "https://example.invalid/app.zip", 10),
                new UpdateAsset("NotepadPro-Portable.exe", "https://example.invalid/portable.exe", 10),
                new UpdateAsset("NotepadPro-Setup-1.1.0.exe", "https://example.invalid/setup.exe", 10),
                new UpdateAsset("checksums.txt", "https://example.invalid/sums.txt", 10)
            };

            var selected = UpdateService.SelectInstallerAsset(assets);

            Assert.NotNull(selected);
            Assert.Equal("NotepadPro-Setup-1.1.0.exe", selected!.Name);
        }

        [Fact]
        public void SelectInstallerAsset_FallsBackToAnyExe()
        {
            var selected = UpdateService.SelectInstallerAsset(new[]
            {
                new UpdateAsset("readme.txt", "https://example.invalid/readme.txt", 10),
                new UpdateAsset("NotepadPro.exe", "https://example.invalid/NotepadPro.exe", 10)
            });

            Assert.Equal("NotepadPro.exe", selected?.Name);
        }

        [Fact]
        public void SelectInstallerAsset_NoExe_ReturnsNull()
        {
            Assert.Null(UpdateService.SelectInstallerAsset(new[]
            {
                new UpdateAsset("NotepadPro.zip", "https://example.invalid/app.zip", 10)
            }));
        }

        [Fact]
        public void ParseLatestRelease_ExtractsMetadataAndInstaller()
        {
            var info = UpdateService.ParseLatestRelease(ReleaseJson);

            Assert.NotNull(info);
            Assert.Equal(new Version(1, 1, 0), info!.Version);
            Assert.Equal("v1.1.0", info.TagName);
            Assert.Equal("NotepadPro v1.1.0", info.Title);
            Assert.Contains("GitHub update check", info.ReleaseNotes);
            Assert.Equal("https://github.com/ShiZiMiao/NotepadPro/releases/tag/v1.1.0", info.ReleaseUrl);
            Assert.NotNull(info.Installer);
            Assert.Equal("NotepadPro-Setup-1.1.0.exe", info.Installer!.Name);
            Assert.Equal(12345678, info.Installer.Size);
            Assert.Equal("sha256:abcdef", info.Installer.Digest);
        }

        [Theory]
        [InlineData("""{ "tag_name": "v1.1.0", "draft": true }""")]
        [InlineData("""{ "tag_name": "v1.1.0", "prerelease": true }""")]
        [InlineData("""{ "tag_name": "invalid" }""")]
        [InlineData("""{ "name": "no tag" }""")]
        public void ParseLatestRelease_InvalidOrIgnoredPayloads_ReturnNull(string json)
        {
            Assert.Null(UpdateService.ParseLatestRelease(json));
        }

        [Fact]
        public void ParseLatestRelease_WithoutAssets_HasNoInstaller()
        {
            var info = UpdateService.ParseLatestRelease("""{ "tag_name": "v2.0.0" }""");

            Assert.NotNull(info);
            Assert.Equal("v2.0.0", info!.TagName);
            Assert.Null(info.Installer);
            Assert.Equal(UpdateService.DefaultReleasesPageUrl, info.ReleaseUrl);
        }

        [Fact]
        public async Task CheckForUpdateAsync_NewerRelease_ReportsUpdate()
        {
            var handler = new StubHandler(_ => JsonResponse(ReleaseJson));
            using var http = new HttpClient(handler);
            using var service = new UpdateService(
                http,
                "https://api.github.com/repos/ShiZiMiao/NotepadPro/releases/latest",
                new Version(1, 0, 0));

            var result = await service.CheckForUpdateAsync();

            Assert.True(result.UpdateAvailable);
            Assert.Equal(new Version(1, 1, 0), result.Latest!.Version);
            Assert.Equal(new Version(1, 0, 0), result.CurrentVersion);
            Assert.NotNull(handler.LastRequest);
            Assert.Equal(HttpMethod.Get, handler.LastRequest!.Method);
            Assert.Equal(
                "https://api.github.com/repos/ShiZiMiao/NotepadPro/releases/latest",
                handler.LastRequest.RequestUri!.ToString());
            Assert.Contains("NotepadPro", handler.LastRequest.Headers.UserAgent.ToString());
            Assert.Contains("application/vnd.github+json", handler.LastRequest.Headers.Accept.ToString());
        }

        [Theory]
        [InlineData("1.1.0")]
        [InlineData("1.2.0")]
        public async Task CheckForUpdateAsync_NotNewer_ReportsUpToDate(string current)
        {
            var handler = new StubHandler(_ => JsonResponse(ReleaseJson));
            using var http = new HttpClient(handler);
            using var service = new UpdateService(http, currentVersion: Version.Parse(current));

            var result = await service.CheckForUpdateAsync();

            Assert.False(result.UpdateAvailable);
            Assert.Equal(new Version(1, 1, 0), result.Latest!.Version);
        }

        [Fact]
        public async Task CheckForUpdateAsync_NoReleases_ReturnsUpToDate()
        {
            var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
            using var http = new HttpClient(handler);
            using var service = new UpdateService(http, currentVersion: new Version(1, 0, 0));

            var result = await service.CheckForUpdateAsync();

            Assert.False(result.UpdateAvailable);
            Assert.Null(result.Latest);
        }

        [Fact]
        public async Task CheckForUpdateAsync_ReleaseWithoutValidTag_Throws()
        {
            var handler = new StubHandler(_ => JsonResponse("""{ "tag_name": "invalid" }"""));
            using var http = new HttpClient(handler);
            using var service = new UpdateService(http);

            await Assert.ThrowsAsync<InvalidDataException>(() => service.CheckForUpdateAsync());
        }

        [Fact]
        public async Task DownloadInstallerAsync_WritesFileAndReportsProgress()
        {
            var bytes = Encoding.UTF8.GetBytes(new string('x', 200_000));
            var digest = "sha256:" + Convert.ToHexString(SHA256.HashData(bytes));
            var info = new UpdateInfo
            {
                Version = new Version(1, 1, 0),
                Installer = new UpdateAsset(
                    "NotepadPro-Setup-1.1.0.exe",
                    "https://example.invalid/NotepadPro-Setup-1.1.0.exe",
                    bytes.Length,
                    digest)
            };
            var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes)
            });
            using var http = new HttpClient(handler);
            using var service = new UpdateService(http, currentVersion: new Version(1, 0, 0));
            var directory = Path.Combine(Path.GetTempPath(), "NotepadProTests-" + Guid.NewGuid().ToString("N"));
            var destination = Path.Combine(directory, "NotepadPro-Setup-1.1.0.exe");
            var reported = new List<int>();
            var progress = new SynchronousProgress(reported.Add);

            try
            {
                await service.DownloadInstallerAsync(info, destination, progress);

                Assert.True(File.Exists(destination));
                Assert.Equal(bytes, await File.ReadAllBytesAsync(destination));
                Assert.False(File.Exists(destination + ".part"));
                Assert.Equal(0, reported[0]);
                Assert.Equal(100, reported[^1]);
                Assert.Contains(reported, p => p > 0 && p < 100);
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task DownloadInstallerAsync_DigestMismatch_ThrowsAndCleansUp()
        {
            var info = new UpdateInfo
            {
                Version = new Version(1, 1, 0),
                Installer = new UpdateAsset(
                    "NotepadPro-Setup-1.1.0.exe",
                    "https://example.invalid/NotepadPro-Setup-1.1.0.exe",
                    4,
                    "sha256:" + new string('0', 64))
            };
            var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[] { 1, 2, 3, 4 })
            });
            using var http = new HttpClient(handler);
            using var service = new UpdateService(http);
            var directory = Path.Combine(Path.GetTempPath(), "NotepadProTests-" + Guid.NewGuid().ToString("N"));
            var destination = Path.Combine(directory, "NotepadPro-Setup-1.1.0.exe");

            try
            {
                await Assert.ThrowsAsync<InvalidDataException>(
                    () => service.DownloadInstallerAsync(info, destination));

                Assert.False(File.Exists(destination));
                Assert.False(File.Exists(destination + ".part"));
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task DownloadInstallerAsync_WithoutInstaller_Throws()
        {
            using var http = new HttpClient(new StubHandler(_ => JsonResponse(ReleaseJson)));
            using var service = new UpdateService(http);
            var info = new UpdateInfo { Version = new Version(1, 1, 0) };

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.DownloadInstallerAsync(
                    info, Path.Combine(Path.GetTempPath(), "NotepadPro-should-not-exist.exe")));
        }

        private static HttpResponseMessage JsonResponse(string json) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) =>
                _responder = responder;

            public HttpRequestMessage? LastRequest { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                LastRequest = request;
                return Task.FromResult(_responder(request));
            }
        }

        private sealed class SynchronousProgress : IProgress<int>
        {
            private readonly Action<int> _handler;
            public SynchronousProgress(Action<int> handler) => _handler = handler;
            public void Report(int value) => _handler(value);
        }
    }
}

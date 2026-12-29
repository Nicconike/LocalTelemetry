using System.Net;
using LocalTelemetry.App.Services;
using LocalTelemetry.Core.Config;
using LocalTelemetry.Core.Models;
using Xunit;

namespace LocalTelemetry.App.Tests.Services;

public class UpdateCheckServiceTests
{
    private sealed class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responseFunc;

        public MockHttpMessageHandler(HttpResponseMessage response)
        {
            _responseFunc = _ => new HttpResponseMessage(response.StatusCode)
            {
                Content = new StringContent(response.Content.ReadAsStringAsync().GetAwaiter().GetResult(), System.Text.Encoding.UTF8, "application/json")
            };
        }

        public MockHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFunc)
        {
            _responseFunc = responseFunc;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(_responseFunc(request));
        }
    }

    [Fact]
    public void IsVersionNewer_CorrectlyComparesVersions()
    {
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0", "1.1.0"));
        Assert.True(UpdateCheckService.IsVersionNewer("v1.0.0", "v2.0.0"));
        Assert.True(UpdateCheckService.IsVersionNewer("0.1.0-beta.1", "0.2.0"));
        Assert.False(UpdateCheckService.IsVersionNewer("1.1.0", "1.0.0"));
        Assert.False(UpdateCheckService.IsVersionNewer("1.0.0", "1.0.0"));
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0", "beta-2.0.0"));

        // Release Candidate (RC) transitions
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0-beta.4", "1.0.0-rc.1"));
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0-rc.1", "1.0.0-rc.2"));
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0-rc.1", "1.0.0"));
        Assert.False(UpdateCheckService.IsVersionNewer("1.0.0", "1.0.0-rc.1"));
        Assert.False(UpdateCheckService.IsVersionNewer("1.0.0-rc.2", "1.0.0-rc.1"));
        Assert.False(UpdateCheckService.IsVersionNewer("1.0.0-rc.1", "1.0.0-rc.1"));
        Assert.True(UpdateCheckService.IsVersionNewer("v1.0.0-rc.1", "v1.0.0-rc.2"));
    }

    [Fact]
    public async Task CheckForUpdatesAsync_NewerReleaseAvailable_ReturnsUpdateAvailable()
    {
        string json = """
    [
      {
        "tag_name": "v99.0.0",
        "html_url": "https://github.com/Nicconike/LocalTelemetry/releases/tag/v99.0.0",
        "body": "New release features",
        "published_at": "2026-08-15T00:00:00Z",
        "prerelease": false,
        "draft": false
      }
    ]
    """;

        HttpResponseMessage response = new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };

        MockHttpMessageHandler handler = new(response);
        using HttpClient client = new(handler);

        AppSettings cfg = new();
        UpdateCheckService service = new(cfg, client);

        UpdateCheckResult result = await service.CheckForUpdatesAsync(force: true);

        Assert.True(result.IsUpdateAvailable);
        Assert.False(result.IsPrerelease);
        Assert.Equal("99.0.0", result.LatestVersion);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_Prerelease_FiltersCorrectly()
    {
        string json = """
    [
      {
        "tag_name": "v99.0.0-beta.1",
        "html_url": "https://github.com/Nicconike/LocalTelemetry/releases/tag/v99.0.0-beta.1",
        "body": "Beta release",
        "published_at": "2026-08-15T00:00:00Z",
        "prerelease": true,
        "draft": false
      }
    ]
    """;

        MockHttpMessageHandler handlerNoPre = new(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        });
        using HttpClient clientNoPre = new(handlerNoPre);

        AppSettings cfg = new();
        cfg.Updates.IncludePrereleases = false;
        UpdateCheckService serviceNoPre = new(cfg, clientNoPre);

        UpdateCheckResult resultNoPre = await serviceNoPre.CheckForUpdatesAsync(force: true);
        Assert.False(resultNoPre.IsUpdateAvailable);
        Assert.Equal("No stable release found", resultNoPre.ErrorMessage);

        MockHttpMessageHandler handlerPre = new(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        });
        using HttpClient clientPre = new(handlerPre);

        cfg.Updates.IncludePrereleases = true;
        UpdateCheckService servicePre = new(cfg, clientPre);

        UpdateCheckResult resultPre = await servicePre.CheckForUpdatesAsync(force: true);
        Assert.True(resultPre.IsUpdateAvailable);
        Assert.True(resultPre.IsPrerelease);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_EmptyReleasesOrInvalidTag_ReturnsError()
    {
        string jsonEmpty = "[]";
        HttpResponseMessage responseEmpty = new(HttpStatusCode.OK)
        {
            Content = new StringContent(jsonEmpty, System.Text.Encoding.UTF8, "application/json")
        };
        HttpClient clientEmpty = new(new MockHttpMessageHandler(responseEmpty));

        AppSettings cfg = new();
        UpdateCheckService serviceEmpty = new(cfg, clientEmpty);
        UpdateCheckResult resEmpty = await serviceEmpty.CheckForUpdatesAsync(force: true);
        Assert.Equal("No releases found", resEmpty.ErrorMessage);

        string jsonNullTag = """[ { "tag_name": "", "prerelease": false, "draft": false } ]""";
        HttpResponseMessage responseNullTag = new(HttpStatusCode.OK)
        {
            Content = new StringContent(jsonNullTag, System.Text.Encoding.UTF8, "application/json")
        };
        HttpClient clientNullTag = new(new MockHttpMessageHandler(responseNullTag));
        UpdateCheckService serviceNullTag = new(cfg, clientNullTag);
        UpdateCheckResult resNullTag = await serviceNullTag.CheckForUpdatesAsync(force: true);
        Assert.Equal("No release version found", resNullTag.ErrorMessage);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_SameVersion_ReturnsNoUpdate()
    {
        string currentVer = UpdateCheckService.GetCurrentVersionString();
        string json = $$"""
    [
      {
        "tag_name": "v{{currentVer}}",
        "html_url": "https://github.com/Nicconike/LocalTelemetry/releases/tag/v{{currentVer}}",
        "body": "Same release",
        "published_at": "2026-08-15T00:00:00Z",
        "prerelease": false,
        "draft": false
      }
    ]
    """;

        HttpResponseMessage response = new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        };

        MockHttpMessageHandler handler = new(response);
        using HttpClient client = new(handler);

        AppSettings cfg = new();
        UpdateCheckService service = new(cfg, client);

        UpdateCheckResult result = await service.CheckForUpdatesAsync(force: true);

        Assert.False(result.IsUpdateAvailable);
        Assert.Equal(currentVer, result.LatestVersion);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_HttpError_ReturnsErrorMessage()
    {
        HttpResponseMessage response = new(HttpStatusCode.NotFound);
        MockHttpMessageHandler handler = new(response);
        using HttpClient client = new(handler);

        AppSettings cfg = new();
        UpdateCheckService service = new(cfg, client);

        UpdateCheckResult result = await service.CheckForUpdatesAsync(force: true);

        Assert.False(result.IsUpdateAvailable);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_ThrowsException_HandledGracefully()
    {
        MockHttpMessageHandler handler = new(_ => throw new HttpRequestException("Network failure"));
        using HttpClient client = new(handler);

        AppSettings cfg = new();
        UpdateCheckService service = new(cfg, client);

        UpdateCheckResult result = await service.CheckForUpdatesAsync(force: true);

        Assert.False(result.IsUpdateAvailable);
        Assert.Equal("Could not connect to GitHub.", result.ErrorMessage);
    }

    [Fact]
    public async Task CheckForUpdatesAsync_BackgroundNotDue_SkipsCheck()
    {
        AppSettings cfg = new();
        cfg.Updates.CheckFrequency = "weekly";
        cfg.Updates.LastCheckUtc = DateTime.UtcNow;

        UpdateCheckService service = new(cfg);
        UpdateCheckResult result = await service.CheckForUpdatesAsync(force: false);

        Assert.False(result.IsUpdateAvailable);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public void IsCheckDue_EvaluatesFrequencyCorrectly()
    {
        AppSettings cfg = new();

        // Weekly with MinValue last check
        cfg.Updates.CheckFrequency = "weekly";
        cfg.Updates.LastCheckUtc = DateTime.MinValue;
        UpdateCheckService service = new(cfg);
        Assert.True(service.IsCheckDue());

        // Weekly due (8 days ago) vs not due (2 days ago)
        cfg.Updates.LastCheckUtc = DateTime.UtcNow.AddDays(-8);
        Assert.True(service.IsCheckDue());

        cfg.Updates.LastCheckUtc = DateTime.UtcNow.AddDays(-2);
        Assert.False(service.IsCheckDue());

        // Monthly due (35 days ago) vs not due (10 days ago)
        cfg.Updates.CheckFrequency = "monthly";
        cfg.Updates.LastCheckUtc = DateTime.UtcNow.AddDays(-35);
        Assert.True(service.IsCheckDue());

        cfg.Updates.LastCheckUtc = DateTime.UtcNow.AddDays(-10);
        Assert.False(service.IsCheckDue());

        // Manual
        cfg.Updates.CheckFrequency = "manual";
        Assert.False(service.IsCheckDue());
    }

    [Fact]
    public void IsVersionNewer_NumericVsAlphaAndBuildMetadata_Coverage()
    {
        // Numeric vs alphanumeric prerelease identifiers
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0-1", "1.0.0-alpha"));
        Assert.False(UpdateCheckService.IsVersionNewer("1.0.0-alpha", "1.0.0-1"));

        // Build metadata (+) stripped properly
        Assert.True(UpdateCheckService.IsVersionNewer("v1.0.0+build1", "v1.1.0+build2"));
        Assert.False(UpdateCheckService.IsVersionNewer("v1.1.0+build1", "v1.0.0+build2"));
    }

    [Fact]
    public void IsPrereleaseVersion_IdentifiesBetaAndStableVersionsCorrectly()
    {
        Assert.True(UpdateCheckService.IsPrereleaseVersion("1.3.0-beta.1"));
        Assert.True(UpdateCheckService.IsPrereleaseVersion("1.0.0-rc.2"));
        Assert.True(UpdateCheckService.IsPrereleaseVersion("v2.0.0-alpha.5"));
        Assert.False(UpdateCheckService.IsPrereleaseVersion("1.3.0"));
        Assert.False(UpdateCheckService.IsPrereleaseVersion("v1.0.0"));
        Assert.False(UpdateCheckService.IsPrereleaseVersion("2.1.4"));

        // Current version evaluation (should not throw)
        bool currentIsPrerelease = UpdateCheckService.IsPrereleaseVersion();
        Assert.Equal(UpdateCheckService.GetCurrentVersionString().Contains('-'), currentIsPrerelease);
    }

    [Fact]
    public void IsVersionNewer_And_IsPrereleaseVersion_CoverSemVerEdgeCases()
    {
        Assert.False(UpdateCheckService.IsVersionNewer("1.0.0", ""));
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0", "a.b"));
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0", "1.0.x"));
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0", "1.0.1"));
        Assert.False(UpdateCheckService.IsVersionNewer("1.0.2", "1.0.1"));
        Assert.True(UpdateCheckService.IsVersionNewer("1.0.0+build1", "1.0.1+build2"));

        Assert.True(UpdateCheckService.IsPrereleaseVersion("custom-beta"));
        Assert.False(UpdateCheckService.IsPrereleaseVersion("custom"));
    }

    [Fact]
    public async Task CheckForUpdatesAsync_PopulatesOfficialReleaseAssets_AndFiltersUntrustedUrls()
    {
        string json = """
        [
          {
            "tag_name": "v99.0.0",
            "html_url": "https://github.com/Nicconike/LocalTelemetry/releases/tag/v99.0.0",
            "body": "Release notes",
            "published_at": "2026-08-15T00:00:00Z",
            "prerelease": false,
            "draft": false,
            "assets": [
              {
                "name": "LocalTelemetrySetup.exe",
                "browser_download_url": "https://github.com/Nicconike/LocalTelemetry/releases/download/v99.0.0/LocalTelemetrySetup.exe",
                "size": 123456
              },
              {
                "name": "LocalTelemetry-win-x64.zip",
                "browser_download_url": "https://evil.example.com/LocalTelemetry-win-x64.zip",
                "size": 654321
              },
              {
                "name": "checksums.txt",
                "browser_download_url": "https://github.com/Nicconike/LocalTelemetry/releases/download/v99.0.0/checksums.txt",
                "size": 256
              }
            ]
          }
        ]
        """;

        using HttpClient client = new(new MockHttpMessageHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
        }));

        UpdateCheckService service = new(new AppSettings(), client);
        UpdateCheckResult result = await service.CheckForUpdatesAsync(force: true);

        Assert.Equal("https://github.com/Nicconike/LocalTelemetry/releases/download/v99.0.0/LocalTelemetrySetup.exe", result.InstallerUrl);
        Assert.Equal(123456, result.InstallerSize);
        Assert.Equal(string.Empty, result.PortableZipUrl);
        Assert.Equal("https://github.com/Nicconike/LocalTelemetry/releases/download/v99.0.0/checksums.txt", result.ChecksumsUrl);
    }

    [Fact]
    public void ParseExpectedSha256_ParsesStandardFormats()
    {
        string expected = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        string checksums = $"""
            {expected} *./LocalTelemetrySetup.exe
            aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  LocalTelemetry-win-x64.zip
            """;

        Assert.Equal(expected, UpdateCheckService.ParseExpectedSha256(checksums, "LocalTelemetrySetup.exe"));
        Assert.Null(UpdateCheckService.ParseExpectedSha256(checksums, "missing.exe"));
        Assert.Null(UpdateCheckService.ParseExpectedSha256("invalid line", "LocalTelemetrySetup.exe"));
    }

    [Fact]
    public async Task DownloadAndVerifyUpdateAsync_VerifiesSha256_AndRejectsMismatch()
    {
        byte[] payloadBytes = "fake-installer-payload"u8.ToArray();
        string validHash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(payloadBytes));
        string assetUrl = "https://github.com/Nicconike/LocalTelemetry/releases/download/v99.0.0/LocalTelemetrySetup.exe";
        string checksumsUrl = "https://github.com/Nicconike/LocalTelemetry/releases/download/v99.0.0/checksums.txt";

        using HttpClient client = new(new MockHttpMessageHandler(req =>
        {
            string url = req.RequestUri?.ToString() ?? string.Empty;
            if (url == assetUrl)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(payloadBytes)
                };
            }
            if (url == checksumsUrl)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"{validHash}  LocalTelemetrySetup.exe")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }));

        string tempDir = Path.Combine(Path.GetTempPath(), $"lt_upd_test_{Guid.NewGuid():N}");
        try
        {
            UpdateCheckService service = new(new AppSettings(), client);
            string downloaded = await service.DownloadAndVerifyUpdateAsync(
                assetUrl,
                checksumsUrl,
                "LocalTelemetrySetup.exe",
                destinationDirectory: tempDir,
                cancellationToken: TestContext.Current.CancellationToken);

            Assert.True(File.Exists(downloaded));
            Assert.Equal(payloadBytes, await File.ReadAllBytesAsync(downloaded, TestContext.Current.CancellationToken));

            // Untrusted URL rejected
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.DownloadAndVerifyUpdateAsync(
                    "https://example.com/setup.exe",
                    null,
                    "setup.exe",
                    destinationDirectory: tempDir,
                    cancellationToken: TestContext.Current.CancellationToken));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task DownloadAndVerifyUpdateAsync_ThrowsOnHashMismatch_AndCleansPartFile()
    {
        byte[] payloadBytes = "corrupted-bytes"u8.ToArray();
        string wrongHash = new('0', 64);
        string assetUrl = "https://github.com/Nicconike/LocalTelemetry/releases/download/v99.0.0/LocalTelemetrySetup.exe";
        string checksumsUrl = "https://github.com/Nicconike/LocalTelemetry/releases/download/v99.0.0/checksums.txt";

        using HttpClient client = new(new MockHttpMessageHandler(req =>
        {
            string url = req.RequestUri?.ToString() ?? string.Empty;
            if (url == assetUrl)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(payloadBytes)
                };
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{wrongHash}  LocalTelemetrySetup.exe")
            };
        }));

        string tempDir = Path.Combine(Path.GetTempPath(), $"lt_upd_bad_{Guid.NewGuid():N}");
        try
        {
            UpdateCheckService service = new(new AppSettings(), client);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                service.DownloadAndVerifyUpdateAsync(
                    assetUrl,
                    checksumsUrl,
                    "LocalTelemetrySetup.exe",
                    destinationDirectory: tempDir,
                    cancellationToken: TestContext.Current.CancellationToken));

            Assert.False(File.Exists(Path.Combine(tempDir, "LocalTelemetrySetup.exe.part")));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void IsInstalledViaInnoSetup_And_StartInfoBuilders_WorkWithoutLaunchingProcesses()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"lt_inno_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            Assert.False(UpdateCheckService.IsInstalledViaInnoSetup(tempDir));
            File.WriteAllText(Path.Combine(tempDir, "unins000.exe"), string.Empty);
            Assert.True(UpdateCheckService.IsInstalledViaInnoSetup(tempDir));

            System.Diagnostics.ProcessStartInfo innoInfo = UpdateCheckService.BuildInstallerStartInfo(@"C:\Temp\LocalTelemetrySetup.exe");
            Assert.Contains("/SILENT", innoInfo.Arguments);
            Assert.Contains("/AUTOUPDATE", innoInfo.Arguments);
            Assert.Equal("runas", innoInfo.Verb);

            System.Diagnostics.ProcessStartInfo portableInfo = UpdateCheckService.BuildPortableUpdaterStartInfo(
                @"C:\Temp\LocalTelemetry-win-x64.zip",
                tempDir,
                currentProcessId: 99999,
                updateTempDir: tempDir);
            Assert.EndsWith("powershell.exe", portableInfo.FileName, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(Path.Combine(tempDir, "apply_portable_update.ps1")));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
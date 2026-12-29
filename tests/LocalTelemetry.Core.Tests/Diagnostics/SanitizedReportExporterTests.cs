using LocalTelemetry.Core.Diagnostics;
using Xunit;

namespace LocalTelemetry.Core.Tests.Diagnostics;

public class SanitizedReportExporterTests
{
    [Fact]
    public void SanitizeForUi_RedactsDrivePathsUncPathsAndIdentifiers()
    {
        string input = @"Failed to load 'F:\Software\Private\Project\wwwroot\index.html' or \\fileserver\share\secret.txt";
        string sanitized = SanitizedReportExporter.SanitizeForUi(input);

        Assert.DoesNotContain(@"F:\Software", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Private", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"\\fileserver", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<path-redacted>", sanitized);
    }

    [Fact]
    public void SanitizeForUi_RedactsUserProfilePathsWithSpaces()
    {
        string input = @"Could not find file 'C:\Program Files\LocalTelemetry\config.json' or C:\Users\alice\Documents\key.txt";
        string sanitized = SanitizedReportExporter.SanitizeForUi(input);

        Assert.DoesNotContain("Program Files", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("alice", sanitized, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<path-redacted>", sanitized);
    }

    [Fact]
    public void SanitizeForUi_HandlesNullAndWhitespace()
    {
        Assert.Equal(string.Empty, SanitizedReportExporter.SanitizeForUi(null));
        Assert.Equal(string.Empty, SanitizedReportExporter.SanitizeForUi("   "));
    }
}
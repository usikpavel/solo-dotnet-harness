using ExportGithub.Features.Export;
using ExportGithub.Features.Export.Dto;
using TUnit.Assertions;
using TUnit.Core;

namespace ExportGithub.Tests;

public sealed class ContentScannerTests
{
    [Test]
    public async Task Finds_Stoplist_Term_And_Secret()
    {
        var directory = Directory.CreateTempSubdirectory("export-github-scan-");
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(directory.FullName, "README.md"),
                "путь d:\\work\\private\npassword = \"supersecretvalue\"\n");

            var scanner = new ContentScanner(new ExportManifestDto());
            var findings = scanner.Scan(directory.FullName, new Stoplist { Terms = ["d:\\work\\private"] });

            await Assert.That(findings.Any(finding => finding.Rule == "stoplist")).IsTrue();
            await Assert.That(findings.Any(finding => finding.Rule == "secret-assignment")).IsTrue();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task Vendor_Path_Is_Not_Scanned()
    {
        var directory = Directory.CreateTempSubdirectory("export-github-vendor-");
        try
        {
            var vendor = Path.Combine(directory.FullName, "Tools", "serena-dotnet", "upstream");
            Directory.CreateDirectory(vendor);
            await File.WriteAllTextAsync(Path.Combine(vendor, "File.cs"), "// Copyright Test Vendor\n");

            var manifest = new ExportManifestDto { StoplistExcludePaths = ["Tools/serena-dotnet/upstream"] };
            var findings = new ContentScanner(manifest).Scan(
                directory.FullName, new Stoplist { Terms = ["Test Vendor"] });

            await Assert.That(findings.Count).IsEqualTo(0);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}

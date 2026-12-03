using Issues.Features.Status;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class IssueScannerTests
{
    [Test]
    public async Task Finds_Max_Across_Nested_Directories()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "112", "112.3"));
        File.WriteAllText(Path.Combine(root, "001. Task.md"), "");
        File.WriteAllText(Path.Combine(root, "112", "112.2. Sub.md"), "");
        File.WriteAllText(Path.Combine(root, "112", "112.3", "112.3.10. Sub.md"), "");
        File.WriteAllText(Path.Combine(root, "README.md"), "");
        try
        {
            await Assert.That(IssueScanner.FindMaxIssueNumber(root)).IsEqualTo(112);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Returns_Zero_For_Missing_Directory()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        await Assert.That(IssueScanner.FindMaxIssueNumber(root)).IsEqualTo(0);
    }
}

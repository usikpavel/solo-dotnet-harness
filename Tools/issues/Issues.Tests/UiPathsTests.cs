using Issues.Features.Index;
using Issues.Features.Ui;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

public sealed class UiPathsTests
{
    [Test]
    public async Task Opens_File_Outside_Issues_Inside_Tree()
    {
        using var repo = new TempRepo();
        repo.Write("Temp/acts/act-1.html", "<html/>");

        var result = UiPaths.ResolveOpen(Trees(repo.Root), "default", "Temp/acts/act-1.html");

        await Assert.That(result.IsOk).IsTrue();
        await Assert.That(result.RelativePath).IsEqualTo("Temp/acts/act-1.html");
    }

    [Test]
    public async Task Opens_Issue_File()
    {
        using var repo = new TempRepo();
        repo.Write("Issues/Review/221. Infra - example.md", "# 221\n");

        var result = UiPaths.ResolveOpen(Trees(repo.Root), "default", "Issues/Review/221. Infra - example.md");

        await Assert.That(result.IsOk).IsTrue();
    }

    [Test]
    public async Task Rejects_Path_Outside_Tree()
    {
        using var repo = new TempRepo();

        var result = UiPaths.ResolveOpen(Trees(repo.Root), "default", "../outside.md");

        await Assert.That(result.IsOk).IsFalse();
        await Assert.That(result.Error?.Contains("вне дерева") == true).IsTrue();
    }

    [Test]
    public async Task Rejects_Absolute_Path()
    {
        using var repo = new TempRepo();
        repo.Write("AGENTS.md", "# инструкции\n");

        var result = UiPaths.ResolveOpen(Trees(repo.Root), "default", Path.Combine(repo.Root, "AGENTS.md"));

        await Assert.That(result.IsOk).IsFalse();
    }

    [Test]
    public async Task Rejects_Missing_File()
    {
        using var repo = new TempRepo();

        var result = UiPaths.ResolveOpen(Trees(repo.Root), "default", "Temp/acts/missing.html");

        await Assert.That(result.IsOk).IsFalse();
        await Assert.That(result.Error).IsEqualTo("файл не найден");
    }

    [Test]
    public async Task Rejects_Executable_Extension()
    {
        using var repo = new TempRepo();
        repo.Write("Tools/setup.exe", "MZ");

        var result = UiPaths.ResolveOpen(Trees(repo.Root), "default", "Tools/setup.exe");

        await Assert.That(result.IsOk).IsFalse();
        await Assert.That(result.Error?.Contains("не открывается") == true).IsTrue();
    }

    static IReadOnlyList<IndexTree> Trees(string root)
        => [new IndexTree("default", root, "dev", true, [])];
}

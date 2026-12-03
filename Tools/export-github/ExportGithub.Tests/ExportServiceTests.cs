using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ExportGithub.Features.Export;
using Microsoft.Extensions.Logging.Abstractions;
using TUnit.Assertions;
using TUnit.Core;

namespace ExportGithub.Tests;

public sealed class ExportServiceTests
{
    [Test]
    public async Task Export_Produces_Clean_Tree_With_One_Commit()
    {
        using var fixture = new ExportFixture();
        var repository = await fixture.CreateRepositoryAsync();
        var outPath = Path.Combine(fixture.Root, "out");

        var result = await new ExportService(NullLogger.Instance)
            .RunAsync(fixture.Options(repository, outPath), CancellationToken.None);

        await Assert.That(result.Ok).IsTrue();
        await Assert.That(result.InitialCommit).IsNotNull();
        await Assert.That(Directory.Exists(Path.Combine(outPath, "Issues", "Backlog"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(outPath, "Issues", "Backlog", ".gitkeep"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(outPath, "Issues", "Backlog", "001. Test.md"))).IsFalse();

        var counter = await File.ReadAllTextAsync(Path.Combine(outPath, "Issues", "COUNTER.md"));
        await Assert.That(counter.TrimEnd()).EndsWith("0");

        await Assert.That(File.Exists(Path.Combine(outPath, "Docs", "Ценность и отличия.md"))).IsFalse();
        var docsIndex = await File.ReadAllTextAsync(Path.Combine(outPath, "Docs", "README.md"));
        await Assert.That(docsIndex).DoesNotContain("Ценность");
        await Assert.That(docsIndex).DoesNotContain("## О проекте");
        await Assert.That(docsIndex).Contains("## Разработка");

        await Assert.That(Directory.Exists(Path.Combine(outPath, "Temp"))).IsFalse();
        await Assert.That(Directory.Exists(Path.Combine(outPath, "Tools", "x", "bin"))).IsFalse();
        await Assert.That(File.Exists(result.ReportPath)).IsTrue();

        await Assert.That(await ExportFixture.GitAsync(outPath, "rev-list", "--count", "HEAD")).IsEqualTo("1");
        await Assert.That(await ExportFixture.GitAsync(outPath, "status", "--porcelain")).IsEqualTo(string.Empty);
        await Assert.That(await ExportFixture.GitAsync(outPath, "branch", "--show-current")).IsEqualTo("main");
    }

    [Test]
    public async Task Export_Refuses_Existing_Output_Without_Force()
    {
        using var fixture = new ExportFixture();
        var repository = await fixture.CreateRepositoryAsync();
        var outPath = Path.Combine(fixture.Root, "out");
        Directory.CreateDirectory(outPath);

        var threw = false;
        try
        {
            await new ExportService(NullLogger.Instance)
                .RunAsync(fixture.Options(repository, outPath), CancellationToken.None);
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        await Assert.That(threw).IsTrue();
    }

    [Test]
    public async Task Stoplist_Term_Blocks_Export()
    {
        using var fixture = new ExportFixture();
        var repository = await fixture.CreateRepositoryAsync(extraFile: ("Notes.md", "private-term\n"));
        var outPath = Path.Combine(fixture.Root, "out");

        var result = await new ExportService(NullLogger.Instance)
            .RunAsync(fixture.Options(repository, outPath, terms: ["private-term"]), CancellationToken.None);

        await Assert.That(result.Ok).IsFalse();
        await Assert.That(result.InitialCommit).IsNull();
        await Assert.That(result.Problems.Any(problem => problem.Contains("stoplist"))).IsTrue();
        await Assert.That(File.Exists(result.ReportPath)).IsTrue();
    }
}

/// <summary>Временный git-репозиторий с полным набором путей, которые фильтрует экспорт.</summary>
sealed class ExportFixture : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("export-github-export-").FullName;

    public async Task<string> CreateRepositoryAsync((string Name, string Content)? extraFile = null)
    {
        var repository = Path.Combine(Root, "repo");
        Directory.CreateDirectory(repository);
        await Write(repository, "AGENTS.md", "# Test\n");
        await Write(repository, "LICENSE", "MIT\n");
        await Write(repository, "onboarding.md", "# Onboarding\n");
        await Write(repository, "README.md", "# Test\n");
        await Write(repository, "MEMORY.md", "# Memory\n\n- [Ценность и отличия](x.md) — y\n");
        await Write(repository, "Docs/README.md",
            "# Docs\n\n## О проекте\n\n- [Ценность и отличия](<Ценность и отличия.md>) — чем\n  полезен.\n\n## Разработка\n\n- [Стиль](style.md)\n");
        await Write(repository, "Docs/Ценность и отличия.md", "text\n");
        await Write(repository, "Issues/Backlog/001. Test.md", "# Task\n");
        await Write(repository, "Issues/COUNTER.md", "5\n");
        await Write(repository, "Temp/x.txt", "temp\n");
        await Write(repository, "Tools/x/bin/a.dll", "binary\n");
        if (extraFile is { } extra)
            await Write(repository, extra.Name, extra.Content);

        await GitAsync(repository, "init", "-b", "dev");
        await GitAsync(repository, "config", "user.name", "Test");
        await GitAsync(repository, "config", "user.email", "test@example.com");
        await GitAsync(repository, "add", "-A");
        await GitAsync(repository, "commit", "-m", "initial");
        return repository;
    }

    public ExportOptions Options(string repository, string outPath, string[]? terms = null)
    {
        var manifest = Path.Combine(Root, "manifest.json");
        File.WriteAllText(manifest, """
            {
              "excludeDirectoryNames": ["bin", "obj", ".vs", ".serena", "RnD", "Temp", "TestResults"],
              "excludeFilePatterns": ["appsettings.*Local.json", ".env"],
              "excludePaths": ["Docs/Ценность и отличия.md"],
              "issueQueues": ["Backlog", "Done"],
              "indexFiles": ["Docs/README.md", "MEMORY.md"],
              "indexLineMarkers": ["Ценность и отличия"],
              "stoplistExcludePaths": [],
              "requiredFiles": ["AGENTS.md", "LICENSE", "onboarding.md"]
            }
            """);

        var stoplist = Path.Combine(Root, "stoplist.json");
        File.WriteAllText(stoplist, "{\"terms\": " + JsonSerializer.Serialize(terms ?? []) + "}");
        return new ExportOptions(
            repository,
            "dev",
            outPath,
            Force: false,
            Author: "Test Author <test@example.com>",
            manifest,
            stoplist,
            RunChecks: false);
    }

    public static async Task<string> GitAsync(string directory, params string[] arguments)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info)
            ?? throw new InvalidOperationException("git не запустился");
        var stdout = await process.StandardOutput.ReadToEndAsync();
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {stderr}");

        return stdout.Trim();
    }

    static async Task Write(string root, string relative, string content)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // каталог занят — не повод валить тест
        }
        catch (UnauthorizedAccessException)
        {
            // то же
        }
    }
}

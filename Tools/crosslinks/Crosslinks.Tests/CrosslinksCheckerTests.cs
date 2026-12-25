using System.Diagnostics;
using System.Text;
using Crosslinks.Features.Check;
using TUnit.Assertions;
using TUnit.Core;

namespace Crosslinks.Tests;

public sealed class CrosslinksCheckerTests
{
    const string HarnessUrl = "https://github.com/usikpavel/solo-dotnet-harness";
    const string IssuesUrl = "https://github.com/usikpavel/issues-mcp";

    [Test]
    public async Task Correct_cross_links_pass()
    {
        using var fixture = new CrosslinksFixture();
        await fixture.CreateAsync();

        var result = await CheckAsync(fixture);

        await Assert.That(result.Ok).IsTrue();
        await Assert.That(result.Findings.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Stale_badge_and_missing_backlink_are_reported()
    {
        using var fixture = new CrosslinksFixture();
        await fixture.CreateAsync();
        await fixture.WriteCurrentReadmeAsync("README.md", """
            [![issues-mcp](https://img.shields.io/badge/issues--mcp-0.1.2-blueviolet)](https://github.com/usikpavel/issues-mcp)

            Uses [issues-mcp](https://github.com/usikpavel/issues-mcp).
            """);
        await fixture.WriteDependencyReadmeAsync("README.md", """
            Repository: [Solo .NET Harness](https://github.com/usikpavel/solo-dotnet-harness).
            """);

        var result = await CheckAsync(fixture);

        await Assert.That(result.Ok).IsFalse();
        await Assert.That(result.Findings.Any(finding =>
            finding.Repository == "solo-dotnet-harness"
            && finding.File == "README.md"
            && finding.Line == 1
            && finding.Message.Contains("0.1.2"))).IsTrue();
        await Assert.That(result.Findings.Any(finding =>
            finding.Repository == "issues-mcp"
            && finding.File == "README.md"
            && finding.Message.Contains("Used by"))).IsTrue();
    }

    [Test]
    public async Task Dependency_consumer_badge_is_reported()
    {
        using var fixture = new CrosslinksFixture();
        await fixture.CreateAsync();
        await fixture.WriteDependencyReadmeAsync("README.md", """
            [![solo-dotnet-harness](https://img.shields.io/badge/solo--dotnet--harness-0.3.1-blueviolet)](https://github.com/usikpavel/solo-dotnet-harness)

            > **Used by [Solo .NET Harness](https://github.com/usikpavel/solo-dotnet-harness).**
            """);

        var result = await CheckAsync(fixture);

        await Assert.That(result.Ok).IsFalse();
        await Assert.That(result.Findings.Any(finding =>
            finding.Repository == "issues-mcp"
            && finding.File == "README.md"
            && finding.Line == 1
            && finding.Message.Contains("плашка solo-dotnet-harness"))).IsTrue();
    }

    [Test]
    public async Task Missing_second_readme_is_reported()
    {
        using var fixture = new CrosslinksFixture();
        await fixture.CreateAsync();
        File.Delete(Path.Combine(fixture.CurrentPath, "README.ru.md"));

        var result = await CheckAsync(fixture);

        await Assert.That(result.Ok).IsFalse();
        await Assert.That(result.Findings.Any(finding =>
            finding.Repository == "solo-dotnet-harness"
            && finding.Message.Contains("нужны два файла"))).IsTrue();
    }

    [Test]
    public async Task Missing_dependency_clone_is_rejected()
    {
        using var fixture = new CrosslinksFixture();
        await fixture.CreateAsync();
        fixture.DeleteDependency();

        var message = await ThrowsAsync(fixture);

        await Assert.That(message).Contains("не найден клон issues-mcp");
    }

    static Task<CrosslinksResult> CheckAsync(CrosslinksFixture fixture)
        => new CrosslinksChecker().CheckAsync(
            fixture.Registry(), fixture.CurrentPath, fixture.ClonesRoot, CancellationToken.None);

    static async Task<string> ThrowsAsync(CrosslinksFixture fixture)
    {
        try
        {
            await CheckAsync(fixture);
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }

        throw new InvalidOperationException("ожидался отказ");
    }

    sealed class CrosslinksFixture : IDisposable
    {
        public CrosslinksFixture()
        {
            Root = Directory.CreateTempSubdirectory("crosslinks-checker-").FullName;
        }

        public string Root { get; }

        public string CurrentPath => Path.Combine(Root, "solo-dotnet-harness");

        public string ClonesRoot => Path.Combine(Root, "clones");

        public string DependencyPath => Path.Combine(ClonesRoot, "issues-mcp");

        public CrosslinksRegistry Registry()
            => new(
                "solo-dotnet-harness",
                new Dictionary<string, string>
                {
                    ["solo-dotnet-harness"] = HarnessUrl,
                    ["issues-mcp"] = IssuesUrl,
                },
                [new RepositoryLink("solo-dotnet-harness", "issues-mcp")]);

        public async Task CreateAsync()
        {
            Directory.CreateDirectory(CurrentPath);
            await WriteCurrentReadmeAsync("README.md", """
                [![issues-mcp](https://img.shields.io/badge/issues--mcp-0.1.3-blueviolet)](https://github.com/usikpavel/issues-mcp)

                Uses [issues-mcp](https://github.com/usikpavel/issues-mcp).
                """);
            await WriteCurrentReadmeAsync("README.ru.md", """
                [![issues-mcp](https://img.shields.io/badge/issues--mcp-0.1.3-blueviolet)](https://github.com/usikpavel/issues-mcp)

                Использует [issues-mcp](https://github.com/usikpavel/issues-mcp).
                """);

            Directory.CreateDirectory(DependencyPath);
            await WriteDependencyReadmeAsync("README.md", """
                > **Used by [Solo .NET Harness](https://github.com/usikpavel/solo-dotnet-harness).**
                """);
            await WriteDependencyReadmeAsync("README.ru.md", """
                > **Используется в [Solo .NET Harness](https://github.com/usikpavel/solo-dotnet-harness).**
                """);

            await GitAsync(DependencyPath, "init", "-b", "main");
            await GitAsync(DependencyPath, "config", "user.name", "Test");
            await GitAsync(DependencyPath, "config", "user.email", "test@example.com");
            await GitAsync(DependencyPath, "add", "-A");
            await GitAsync(DependencyPath, "commit", "-m", "initial");
            await GitAsync(DependencyPath, "tag", "-a", "v0.1.3", "-m", "v0.1.3");
        }

        public void DeleteDependency()
            => DeleteTree(DependencyPath);

        public Task WriteCurrentReadmeAsync(string name, string content)
            => WriteAsync(CurrentPath, name, content);

        public Task WriteDependencyReadmeAsync(string name, string content)
            => WriteAsync(DependencyPath, name, content);

        static Task WriteAsync(string directory, string name, string content)
            => File.WriteAllTextAsync(Path.Combine(directory, name), content);

        public static async Task GitAsync(string directory, params string[] arguments)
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
                throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {stderr}{stdout}");
        }

        public void Dispose()
        {
            DeleteTree(Root);
        }

        static void DeleteTree(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                        File.SetAttributes(file, FileAttributes.Normal);
                }

                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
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
}

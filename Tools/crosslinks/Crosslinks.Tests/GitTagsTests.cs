using System.Diagnostics;
using System.Text;
using Crosslinks.Features.Check;
using TUnit.Assertions;
using TUnit.Core;

namespace Crosslinks.Tests;

public sealed class GitTagsTests
{
    [Test]
    public async Task Latest_tag_on_main_is_chosen_by_date_not_by_version()
    {
        using var repo = new GitRepository();
        await repo.InitAsync();
        await repo.CommitAsync("initial");
        await repo.TagAsync("v0.7.2", "2025-01-01T00:00:00+00:00");
        await repo.TagAsync("v0.1.3", "2026-01-01T00:00:00+00:00");

        var version = await GitTags.LatestVersionAsync(repo.Path, CancellationToken.None);

        await Assert.That(version).IsEqualTo("0.1.3");
    }

    [Test]
    public async Task Tag_outside_main_is_ignored()
    {
        using var repo = new GitRepository();
        await repo.InitAsync();
        await repo.CommitAsync("initial");
        await repo.TagAsync("v1.0.0", "2026-01-01T00:00:00+00:00");
        await repo.RunAsync(["checkout", "-b", "other"]);
        await repo.CommitAsync("other");
        await repo.TagAsync("v9.9.9", "2027-01-01T00:00:00+00:00");
        await repo.RunAsync(["checkout", "main"]);

        var version = await GitTags.LatestVersionAsync(repo.Path, CancellationToken.None);

        await Assert.That(version).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task Repository_without_tags_is_rejected()
    {
        using var repo = new GitRepository();
        await repo.InitAsync();
        await repo.CommitAsync("initial");

        var message = await ThrowsAsync(repo.Path);

        await Assert.That(message).Contains("нет тегов");
    }

    static async Task<string> ThrowsAsync(string repositoryPath)
    {
        try
        {
            await GitTags.LatestVersionAsync(repositoryPath, CancellationToken.None);
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }

        throw new InvalidOperationException("ожидался отказ");
    }

    sealed class GitRepository : IDisposable
    {
        public GitRepository()
        {
            Path = Directory.CreateTempSubdirectory("crosslinks-git-").FullName;
        }

        public string Path { get; }

        public async Task InitAsync()
        {
            await RunAsync(["init", "-b", "main"]);
            await RunAsync(["config", "user.name", "Test"]);
            await RunAsync(["config", "user.email", "test@example.com"]);
        }

        public async Task CommitAsync(string message)
        {
            await File.WriteAllTextAsync(System.IO.Path.Combine(Path, "file.txt"), message + "\n");
            await RunAsync(["add", "-A"]);
            await RunAsync(["commit", "-m", message]);
        }

        public Task TagAsync(string tag, string date)
            => RunAsync(["tag", "-a", tag, "-m", tag], date);

        public async Task RunAsync(string[] arguments, string? date = null)
        {
            var info = new ProcessStartInfo("git")
            {
                WorkingDirectory = Path,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var argument in arguments)
                info.ArgumentList.Add(argument);
            if (date is not null)
                info.Environment["GIT_COMMITTER_DATE"] = date;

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
            try
            {
                Directory.Delete(Path, recursive: true);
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

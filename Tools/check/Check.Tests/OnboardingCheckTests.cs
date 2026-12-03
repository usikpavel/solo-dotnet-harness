using Check.Features.Run;
using TUnit.Assertions;
using TUnit.Core;

namespace Check.Tests;

public sealed class OnboardingCheckTests
{
    [Test]
    public async Task Valid_onboarding_passes()
    {
        using var root = ValidRoot();

        var outcome = OnboardingCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsFalse();
    }

    [Test]
    public async Task Missing_tool_fails()
    {
        using var root = ValidRoot();
        File.Delete(Path.Combine(root.Path, "Tools", "worktree", "run.cmd"));

        var outcome = OnboardingCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("Tools/worktree/run.cmd");
    }

    [Test]
    public async Task Wrong_port_fails()
    {
        using var root = ValidRoot();
        root.Write(".comate/mcp.json", "{\"url\":\"http://localhost:9999/mcp\"}");

        var outcome = OnboardingCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("9181");
    }

    static TempRoot ValidRoot()
    {
        var root = new TempRoot();
        root.Write("onboarding.md", Onboarding());
        root.Write("Tools/worktree/run.cmd", "");
        root.Write("Tools/issues/run.cmd", "");
        root.Write("Docs/Разработка/Порты.md", "9180 9181 9182");
        root.Write(".comate/mcp.json", "{\"url\":\"http://localhost:9181/mcp\"}");
        root.Write(".vscode/tasks.json", "{\"args\":[\"9180\",\"9181\",\"9182\"]}");
        return root;
    }

    static string Onboarding() => string.Join('\n',
    [
        "`Tools\\worktree\\run.cmd`",
        "`Tools\\issues\\run.cmd ui --port 9180`",
        "`--transport http --port 9181`",
        "`--first-port 9182`",
        "`Docs/Разработка/Порты.md`",
    ]);

    sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("check-onboarding-").FullName;

        public void Write(string relative, string content)
        {
            var path = System.IO.Path.Combine(Path, relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path) ?? Path);
            File.WriteAllText(path, content);
        }

        public void Dispose()
        {
            Directory.Delete(Path, true);
        }
    }
}

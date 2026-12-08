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

    [Test]
    public async Task First_port_must_be_next()
    {
        using var root = ValidRoot();
        root.Write("onboarding.md", Onboarding().Replace("--first-port 9182", "--first-port 9183"));
        root.Write(".vscode/tasks.json", "{\"args\":[\"9180\",\"9181\",\"9183\"]}");

        var outcome = OnboardingCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("9182");
    }

    [Test]
    public async Task Proxy_port_outside_range_fails()
    {
        using var root = ValidRoot();
        root.Write("onboarding.md", Onboarding()
            .Replace("--port 9181", "--port 8080")
            .Replace("--first-port 9182", "--first-port 8081"));
        root.Write(".comate/mcp.json", "{\"url\":\"http://localhost:8080/mcp\"}");
        root.Write(".vscode/tasks.json", "{\"args\":[\"9180\",\"8080\",\"8081\"]}");

        var outcome = OnboardingCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("9100");
    }

    [Test]
    public async Task Ui_port_must_differ_from_proxy()
    {
        using var root = ValidRoot();
        root.Write("onboarding.md", Onboarding().Replace("ui --port 9180", "ui --port 9181"));
        root.Write(".vscode/tasks.json", "{\"args\":[\"9181\",\"9181\",\"9182\"]}");

        var outcome = OnboardingCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("совпадает");
    }

    static TempRoot ValidRoot()
    {
        var root = new TempRoot();
        root.Write("onboarding.md", Onboarding());
        root.Write("Tools/worktree/run.cmd", "");
        root.Write("Tools/issues/run.cmd", "");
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

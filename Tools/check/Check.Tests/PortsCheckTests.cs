using Check.Features.Run;
using TUnit.Assertions;
using TUnit.Core;

namespace Check.Tests;

public sealed class PortsCheckTests
{
    [Test]
    public async Task Valid_ports_pass()
    {
        using var root = ValidRoot();

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsFalse();
    }

    [Test]
    public async Task Missing_harness_fails()
    {
        using var root = new TempRoot();

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("harness.json");
    }

    [Test]
    public async Task Missing_ports_fails()
    {
        using var root = ValidRoot();
        root.Write(".solodotnetharness/harness.json", """{ "solution": "Source Code/Source Code.slnx" }""");

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("ports");
    }

    [Test]
    public async Task Mcp_port_mismatch_fails()
    {
        using var root = ValidRoot();
        root.Write(
            ".comate/mcp.json",
            """{ "mcpServers": { "serena": { "url": "http://localhost:9999/mcp" } } }""");

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("9181");
    }

    [Test]
    public async Task Mcp_loopback_url_passes()
    {
        using var root = ValidRoot();
        root.Write(
            ".comate/mcp.json",
            """{ "mcpServers": { "serena": { "url": "http://127.0.0.1:9181/mcp" } } }""");

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsFalse();
    }

    [Test]
    public async Task Proxy_task_port_mismatch_fails()
    {
        using var root = ValidRoot();
        root.Write(".vscode/tasks.json", Tasks(proxyPort: 9183));

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("serena-proxy");
    }

    [Test]
    public async Task Ui_task_port_mismatch_fails()
    {
        using var root = ValidRoot();
        root.Write(".vscode/tasks.json", Tasks(uiPort: 9184));

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("issues ui");
    }

    [Test]
    public async Task First_port_must_be_next()
    {
        using var root = ValidRoot();
        root.Write(".solodotnetharness/harness.json", Ports(first: 9183));

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("9182");
    }

    [Test]
    public async Task Proxy_port_outside_range_fails()
    {
        using var root = ValidRoot();
        root.Write(".solodotnetharness/harness.json", Ports(proxy: 8080, first: 8081));

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("9100");
    }

    [Test]
    public async Task Ui_port_must_differ_from_proxy()
    {
        using var root = ValidRoot();
        root.Write(".solodotnetharness/harness.json", Ports(ui: 9181));

        var outcome = PortsCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("совпадает");
    }

    static TempRoot ValidRoot()
    {
        var root = new TempRoot();
        root.Write(".solodotnetharness/harness.json", Ports());
        root.Write(
            ".comate/mcp.json",
            """{ "mcpServers": { "serena": { "url": "http://localhost:9181/mcp" } } }""");
        root.Write(".vscode/tasks.json", Tasks());
        return root;
    }

    static string Ports(int ui = 9180, int proxy = 9181, int first = 9182)
        => $$"""
           {
             "solution": "Source Code/Source Code.slnx",
             "ports": { "issuesUi": {{ui}}, "serenaProxy": {{proxy}}, "serenaFirst": {{first}} }
           }
           """;

    static string Tasks(int uiPort = 9180, int proxyPort = 9181, int firstPort = 9182)
        => $$"""
           {
             "tasks": [
               {
                 "command": "${workspaceFolder}\\Tools\\serena-proxy\\run.cmd",
                 "args": ["--transport", "http", "--port", "{{proxyPort}}", "--first-port", "{{firstPort}}"]
               },
               {
                 "command": "${workspaceFolder}\\Tools\\issues\\run.cmd",
                 "args": ["ui", "--port", "{{uiPort}}"]
               }
             ]
           }
           """;

    sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("check-ports-").FullName;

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

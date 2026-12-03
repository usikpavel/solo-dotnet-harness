using Check.Features.Run;
using TUnit.Assertions;
using TUnit.Core;

namespace Check.Tests;

public sealed class ScriptLanguageCheckTests
{
    [Test]
    public async Task CSharpAndRunCmd_Pass()
    {
        using var root = new TempRoot();
        root.Write("Tools/demo/run.cmd", "");
        root.Write("Tools/demo/SerenaProxy.Tests/run.cmd", "");
        root.Write("Tools/demo/Demo.csproj", "<Project />");
        root.Write("Tools/demo/Program.cs", "// code");
        root.Write("Temp/scratch.ps1", "");

        var outcome = ScriptLanguageCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsFalse();
    }

    [Test]
    public async Task NewPowerShellUnderTools_Fails()
    {
        using var root = new TempRoot();
        root.Write("Tools/demo/tests/foo.ps1", "");

        var outcome = ScriptLanguageCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("Tools/demo/tests/foo.ps1");
    }

    [Test]
    public async Task NewCmdAndPythonUnderTools_Fail()
    {
        using var root = new TempRoot();
        root.Write("Tools/demo/check.cmd", "");
        root.Write("Tools/demo/helper.py", "");

        var outcome = ScriptLanguageCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("Tools/demo/check.cmd");
        await Assert.That(outcome.Detail).Contains("Tools/demo/helper.py");
    }

    [Test]
    public async Task RepositoryToolsHaveNoForbiddenScripts()
    {
        var outcome = ScriptLanguageCheck.Run(FindRepoRoot());

        await Assert.That(outcome.Failed).IsFalse();
    }

    static string FindRepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
                return directory.FullName;
        }

        throw new InvalidOperationException($"не найден корень репозитория выше {AppContext.BaseDirectory}");
    }

    sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("check-scripts-").FullName;

        public void Write(string relative, string content)
        {
            var path = System.IO.Path.Combine(Path, relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path) ?? Path);
            File.WriteAllText(path, content);
        }

        public void Dispose()
            => Directory.Delete(Path, true);
    }
}

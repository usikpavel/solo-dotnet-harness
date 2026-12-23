using Crosslinks.Features.Check;
using TUnit.Assertions;
using TUnit.Core;

namespace Crosslinks.Tests;

public sealed class CrosslinksRegistryTests
{
    [Test]
    public async Task Valid_registry_is_loaded()
    {
        using var temp = new TempDirectory();
        var path = temp.Write("crosslinks.json", """
            {
              "current": "solo-dotnet-harness",
              "repositories": {
                "solo-dotnet-harness": { "url": "https://github.com/usikpavel/solo-dotnet-harness/" },
                "issues-mcp": { "url": "https://github.com/usikpavel/issues-mcp" }
              },
              "links": [
                { "consumer": "solo-dotnet-harness", "dependency": "issues-mcp" }
              ]
            }
            """);

        var registry = CrosslinksRegistry.Load(path);

        await Assert.That(registry.Current).IsEqualTo("solo-dotnet-harness");
        await Assert.That(registry.Url("issues-mcp")).IsEqualTo("https://github.com/usikpavel/issues-mcp");
        await Assert.That(registry.Links.Count).IsEqualTo(1);
        await Assert.That(registry.Links[0].Dependency).IsEqualTo("issues-mcp");
    }

    [Test]
    public async Task Unknown_dependency_is_rejected()
    {
        using var temp = new TempDirectory();
        var path = temp.Write("crosslinks.json", """
            {
              "current": "harness",
              "repositories": {
                "harness": { "url": "https://github.com/usikpavel/harness" }
              },
              "links": [
                { "consumer": "harness", "dependency": "missing" }
              ]
            }
            """);

        var message = Throws(() => CrosslinksRegistry.Load(path));

        await Assert.That(message).Contains("missing");
    }

    [Test]
    public async Task Unknown_current_is_rejected()
    {
        using var temp = new TempDirectory();
        var path = temp.Write("crosslinks.json", """
            {
              "current": "harness",
              "repositories": {
                "issues-mcp": { "url": "https://github.com/usikpavel/issues-mcp" }
              },
              "links": [
                { "consumer": "issues-mcp", "dependency": "issues-mcp" }
              ]
            }
            """);

        var message = Throws(() => CrosslinksRegistry.Load(path));

        await Assert.That(message).Contains("текущий репозиторий");
    }

    [Test]
    public async Task Url_must_end_with_repository_name()
    {
        using var temp = new TempDirectory();
        var path = temp.Write("crosslinks.json", """
            {
              "current": "harness",
              "repositories": {
                "harness": { "url": "https://github.com/usikpavel/other" }
              },
              "links": [
                { "consumer": "harness", "dependency": "harness" }
              ]
            }
            """);

        var message = Throws(() => CrosslinksRegistry.Load(path));

        await Assert.That(message).Contains("/harness");
    }

    static string Throws(Action action)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException exception)
        {
            return exception.Message;
        }

        throw new InvalidOperationException("ожидался отказ");
    }

    sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = Directory.CreateTempSubdirectory("crosslinks-registry-").FullName;
        }

        public string Path { get; }

        public string Write(string name, string content)
        {
            var full = System.IO.Path.Combine(Path, name);
            File.WriteAllText(full, content);
            return full;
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

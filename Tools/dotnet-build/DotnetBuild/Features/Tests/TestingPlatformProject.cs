using System.Xml.Linq;

namespace DotnetBuild.Features.Tests;

/// <summary>
/// Признак тестового проекта на Microsoft.Testing.Platform (MTP): `dotnet test` для такого проекта на .NET 10
/// падает до запуска тестов, запускать надо приложение тестов напрямую — `dotnet run`.
/// Признаки: пакет `TUnit`, `Microsoft.Testing.Platform*`, `MSTest.Sdk` или свойство `TestingPlatform* = true`.
/// </summary>
public static class TestingPlatformProject
{
    static readonly string[] Packages =
    [
        "TUnit",
        "Microsoft.Testing.Platform",
        "MSTest.Sdk",
    ];

    public static bool IsTestingPlatform(string projectPath, string repositoryRoot)
    {
        foreach (var file in BuildFiles(projectPath, repositoryRoot))
        {
            if (!File.Exists(file))
                continue;

            var document = XDocument.Load(file);
            if (HasTestingPlatformPackage(document) || HasTestingPlatformProperty(document))
                return true;
        }

        return false;
    }

    /// <summary>csproj и `Directory.Build.props`/`.targets` от проекта вверх до корня репозитория.</summary>
    static IEnumerable<string> BuildFiles(string projectPath, string repositoryRoot)
    {
        yield return projectPath;

        var root = Path.GetFullPath(repositoryRoot);
        var directory = Path.GetDirectoryName(Path.GetFullPath(projectPath));
        while (directory is not null)
        {
            yield return Path.Combine(directory, "Directory.Build.props");
            yield return Path.Combine(directory, "Directory.Build.targets");

            if (string.Equals(directory, root, StringComparison.OrdinalIgnoreCase))
                yield break;

            directory = Path.GetDirectoryName(directory);
        }
    }

    static bool HasTestingPlatformPackage(XDocument document)
    {
        var sdk = (string?)document.Root?.Attribute("Sdk");
        if (sdk is not null && sdk.Contains("MSTest.Sdk", StringComparison.OrdinalIgnoreCase))
            return true;

        return document.Descendants()
            .Where(element => element.Name.LocalName == "PackageReference")
            .Select(element => (string?)element.Attribute("Include"))
            .Any(include => include is not null
                && Packages.Any(package => include.StartsWith(package, StringComparison.OrdinalIgnoreCase)));
    }

    static bool HasTestingPlatformProperty(XDocument document) =>
        document.Descendants()
            .Where(element => element.Name.LocalName.StartsWith("TestingPlatform", StringComparison.OrdinalIgnoreCase))
            .Any(element => bool.TryParse(element.Value, out var value) && value);
}
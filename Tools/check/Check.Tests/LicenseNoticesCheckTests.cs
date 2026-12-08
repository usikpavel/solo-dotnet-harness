using Check.Features.Run;
using TUnit.Assertions;
using TUnit.Core;

namespace Check.Tests;

public sealed class LicenseNoticesCheckTests
{
    [Test]
    public async Task Valid_notices_pass()
    {
        using var root = ValidRoot();

        var outcome = LicenseNoticesCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsFalse();
    }

    [Test]
    public async Task Missing_notices_fail()
    {
        using var root = ValidRoot();
        File.Delete(Path.Combine(root.Path, LicenseNoticesCheck.FileName));

        var outcome = LicenseNoticesCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains(LicenseNoticesCheck.FileName);
    }

    [Test]
    public async Task Unlisted_transitive_package_fails()
    {
        using var root = ValidRoot();
        root.Write(LicenseNoticesCheck.FileName, Notices("Foo"));

        var outcome = LicenseNoticesCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("Bar");
    }

    [Test]
    public async Task Unlisted_direct_package_fails()
    {
        using var root = ValidRoot();
        root.Write(LicenseNoticesCheck.FileName, Notices("Bar"));

        var outcome = LicenseNoticesCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsTrue();
        await Assert.That(outcome.Detail).Contains("Foo");
    }

    [Test]
    public async Task Temp_projects_and_assets_are_ignored()
    {
        using var root = ValidRoot();
        root.Write("Temp/Scratch/Scratch.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Scratch.Package" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """);
        root.Write("Temp/Scratch/obj/project.assets.json", """
            {
              "libraries": {
                "Scratch.Transitive/1.0.0": { "type": "package" }
              }
            }
            """);

        var outcome = LicenseNoticesCheck.Run(root.Path);

        await Assert.That(outcome.Failed).IsFalse();
    }

    static TempRoot ValidRoot()
    {
        var root = new TempRoot();
        root.Write(LicenseNoticesCheck.FileName, Notices("Foo", "Bar"));
        root.Write("Tools/App/App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Foo" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """);
        root.Write("Tools/App/obj/project.assets.json", """
            {
              "libraries": {
                "Bar/2.0.0": { "type": "package" },
                "App/1.0.0": { "type": "project" }
              }
            }
            """);
        return root;
    }

    static string Notices(params string[] packages)
    {
        var rows = string.Join('\n', packages.Select(id => $"| {id} | 1.0.0 | MIT | runtime |"));
        return $"""
            # Third-Party Notices

            ## NuGet packages

            | Package | Version | License | Scope |
            |---|---|---|---|
            {rows}
            """;
    }

    sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("check-licenses-").FullName;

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

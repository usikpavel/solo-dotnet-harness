using DotnetBuild.Features.Tests;
using TUnit.Assertions;
using TUnit.Core;

namespace DotnetBuild.Tests;

public sealed class TestingPlatformProjectTests
{
    [Test]
    public async Task TUnit_Package_Is_Testing_Platform()
    {
        var root = TempTree();
        try
        {
            var project = CreateProject(root, "TUnit.Tests", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <PackageReference Include="TUnit" Version="1.75.0" />
                  </ItemGroup>
                </Project>
                """);

            await Assert.That(TestingPlatformProject.IsTestingPlatform(project, root)).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task NUnit_Project_Is_Not_Testing_Platform()
    {
        var root = TempTree();
        try
        {
            var project = CreateProject(root, "NUnit.Tests", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.11.0" />
                    <PackageReference Include="NUnit" Version="5.0.0" />
                  </ItemGroup>
                </Project>
                """);

            await Assert.That(TestingPlatformProject.IsTestingPlatform(project, root)).IsFalse();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Property_In_Directory_Build_Props_Is_Testing_Platform()
    {
        var root = TempTree();
        try
        {
            var source = Path.Combine(root, "Source Code");
            File.WriteAllText(Path.Combine(source, "Directory.Build.props"), """
                <Project>
                  <PropertyGroup>
                    <TestingPlatformDotnetTestSupport>true</TestingPlatformDotnetTestSupport>
                  </PropertyGroup>
                </Project>
                """);
            var project = CreateProject(root, "Props.Tests", """
                <Project Sdk="Microsoft.NET.Sdk" />
                """);

            await Assert.That(TestingPlatformProject.IsTestingPlatform(project, root)).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task MSTest_Sdk_Is_Testing_Platform()
    {
        var root = TempTree();
        try
        {
            var project = CreateProject(root, "MSTest.Tests", """
                <Project Sdk="MSTest.Sdk/4.0.2" />
                """);

            await Assert.That(TestingPlatformProject.IsTestingPlatform(project, root)).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static string TempTree()
    {
        var root = Directory.CreateTempSubdirectory("dotnet-build-mtp-").FullName;
        Directory.CreateDirectory(Path.Combine(root, "Source Code"));
        return root;
    }

    static string CreateProject(string root, string name, string content)
    {
        var directory = Path.Combine(root, "Source Code", name);
        Directory.CreateDirectory(directory);

        var project = Path.Combine(directory, name + ".csproj");
        File.WriteAllText(project, content);
        return project;
    }
}
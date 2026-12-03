using DotnetBuild.Common;
using DotnetBuild.Features.All;
using TUnit.Assertions;
using TUnit.Core;

namespace DotnetBuild.Tests;

[NotInParallel]
public sealed class AllCommandTests
{
    [Test]
    public async Task Fails_Clearly_When_Source_Root_Missing()
    {
        var root = Directory.CreateTempSubdirectory("dotnet-build-all-").FullName;
        try
        {
            var paths = new RepoPaths(
                Path.Combine(root, "Tools", "dotnet-build"),
                root,
                Path.Combine(root, "missing"));

            var message = string.Empty;
            try
            {
                AllCommand.Execute(paths, null, [], false, false, "Debug", 10);
            }
            catch (InvalidOperationException exception)
            {
                message = exception.Message;
            }

            await Assert.That(message).Contains("Нет каталога кода");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

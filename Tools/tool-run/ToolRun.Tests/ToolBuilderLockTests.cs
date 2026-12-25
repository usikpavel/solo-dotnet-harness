using TUnit.Assertions;
using TUnit.Core;
using ToolRun.Services;

namespace ToolRun.Tests;

/// <summary>Признак занятого exe: по нему запускатор сообщает явную ошибку вместо запуска старого бинарника (задача 49).</summary>
public sealed class ToolBuilderLockTests
{
  [Test]
  public async Task Locked_By_Retry_Warning()
  {
    const string output =
      "warning MSB3026: Could not copy \"Issues.Core.dll\" to \"bin\\Release\\net10.0\\Issues.Core.dll\". "
      + "Beginning retry 1 in 1000ms. The file is locked by: \"issues (2268)\"";

    await Assert.That(ToolBuilder.LockedFiles(output)).IsTrue();
  }

  [Test]
  public async Task Locked_By_Copy_Error()
  {
    const string output =
      "error MSB3021: Could not copy \"a.dll\" to \"b.dll\" because it is being used by another process.";

    await Assert.That(ToolBuilder.LockedFiles(output)).IsTrue();
  }

  [Test]
  public async Task Not_Locked_For_Compile_Error()
  {
    const string output = "Program.cs(7,9): error CS0103: The name 'foo' does not exist in the current context.";

    await Assert.That(ToolBuilder.LockedFiles(output)).IsFalse();
  }
}

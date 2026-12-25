using PlayDone.Features.Hook;
using TUnit.Assertions;
using TUnit.Core;

namespace PlayDone.Tests;

public sealed class HookModeTests
{
    [Test]
    public async Task ResolveWorkspace_PrefersEnvironmentVariable()
    {
        var result = HookMode.ResolveWorkspace(
            "{\"cwd\":\"/from/json\"}",
            "/from/env",
            "/fallback");

        await Assert.That(result).IsEqualTo("/from/env");
    }

    [Test]
    public async Task ResolveWorkspace_UsesJsonCwdWhenEnvironmentMissing()
    {
        var result = HookMode.ResolveWorkspace(
            "{\"cwd\":\"/from/json\"}",
            null,
            "/fallback");

        await Assert.That(result).IsEqualTo("/from/json");
    }

    [Test]
    public async Task ResolveWorkspace_FallsBackToDirectory()
    {
        var result = HookMode.ResolveWorkspace("not json", null, "/fallback");

        await Assert.That(result).IsEqualTo("/fallback");
    }

    [Test]
    public async Task TryConsumeMuteFlag_DeletesFlag()
    {
        var workspace = NewWorkspace();
        try
        {
            var flag = HookMode.MuteFlagPath(workspace);
            Directory.CreateDirectory(Path.GetDirectoryName(flag)!);
            await File.WriteAllTextAsync(flag, "1");

            var consumed = HookMode.TryConsumeMuteFlag(workspace);

            await Assert.That(consumed).IsTrue();
            await Assert.That(File.Exists(flag)).IsFalse();
        }
        finally
        {
            Directory.Delete(workspace, true);
        }
    }

    [Test]
    public async Task TryConsumeMuteFlag_ReturnsFalseWithoutFlag()
    {
        var workspace = NewWorkspace();
        try
        {
            var consumed = HookMode.TryConsumeMuteFlag(workspace);

            await Assert.That(consumed).IsFalse();
        }
        finally
        {
            Directory.Delete(workspace, true);
        }
    }

    [Test]
    public async Task ResolveSound_UsesExplicitFile()
    {
        var workspace = NewWorkspace();
        try
        {
            var sound = Path.Combine(workspace, "custom.mp3");
            await File.WriteAllBytesAsync(sound, []);

            var result = HookMode.ResolveSound(workspace, sound);

            await Assert.That(result).IsEqualTo(Path.GetFullPath(sound));
        }
        finally
        {
            Directory.Delete(workspace, true);
        }
    }

    [Test]
    public async Task ResolveSound_FallsBackToToolsDoneMp3()
    {
        var workspace = NewWorkspace();
        try
        {
            var sound = Path.Combine(workspace, "Tools", "Done.mp3");
            Directory.CreateDirectory(Path.GetDirectoryName(sound)!);
            await File.WriteAllBytesAsync(sound, []);

            var result = HookMode.ResolveSound(workspace, null);

            await Assert.That(result).IsEqualTo(sound);
        }
        finally
        {
            Directory.Delete(workspace, true);
        }
    }

    [Test]
    public async Task ResolveSound_ReturnsNullWhenFileMissing()
    {
        var workspace = NewWorkspace();
        try
        {
            var result = HookMode.ResolveSound(workspace, null);

            await Assert.That(result).IsNull();
        }
        finally
        {
            Directory.Delete(workspace, true);
        }
    }

    [Test]
    public async Task Run_ConsumesMuteFlagAndReturnsZero()
    {
        var workspace = NewWorkspace();
        try
        {
            var flag = HookMode.MuteFlagPath(workspace);
            Directory.CreateDirectory(Path.GetDirectoryName(flag)!);
            await File.WriteAllTextAsync(flag, "1");

            var code = HookMode.Run(null, null, workspace, workspace);

            await Assert.That(code).IsEqualTo(0);
            await Assert.That(File.Exists(flag)).IsFalse();
        }
        finally
        {
            Directory.Delete(workspace, true);
        }
    }

    [Test]
    public async Task Run_WithMissingSoundReturnsZero()
    {
        var workspace = NewWorkspace();
        try
        {
            var missing = Path.Combine(workspace, "missing.mp3");

            var code = HookMode.Run(missing, null, workspace, workspace);

            await Assert.That(code).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(workspace, true);
        }
    }

    [Test]
    public async Task CreatePlaybackStartInfo_PassesSoundArgument()
    {
        var info = HookMode.CreatePlaybackStartInfo("/tmp/done.mp3", "/tmp/workspace");

        await Assert.That(info.UseShellExecute).IsFalse();
        await Assert.That(info.CreateNoWindow).IsTrue();
        await Assert.That(info.ArgumentList.Contains("/tmp/done.mp3")).IsTrue();
    }

    static string NewWorkspace()
    {
        var path = Path.Combine(Path.GetTempPath(), "play-done-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}

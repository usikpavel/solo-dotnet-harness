using System.Diagnostics;
using System.Text.Json;

namespace PlayDone.Features.Hook;

/// <summary>
/// Режим Stop-хука Comate: не ждёт звук, проверяет флаг «без звука» и всегда возвращает 0.
/// </summary>
public static class HookMode
{
    public static int Run(
        string? soundPath,
        string? stdinJson = null,
        string? workspaceEnv = null,
        string? fallbackDirectory = null)
    {
        try
        {
            var workspace = ResolveWorkspace(stdinJson, workspaceEnv, fallbackDirectory);
            if (TryConsumeMuteFlag(workspace))
                return 0;

            var sound = ResolveSound(workspace, soundPath);
            if (sound is null)
                return 0;

            StartDetached(sound, workspace);
            return 0;
        }
        catch
        {
            // Stop-хук не должен блокировать ход и не должен возвращать код 2.
            return 0;
        }
    }

    public static string ResolveWorkspace(string? stdinJson, string? workspaceEnv, string? fallbackDirectory)
    {
        if (!string.IsNullOrWhiteSpace(workspaceEnv))
            return workspaceEnv;

        if (!string.IsNullOrWhiteSpace(stdinJson))
        {
            try
            {
                using var document = JsonDocument.Parse(stdinJson);
                if (document.RootElement.TryGetProperty("cwd", out var cwd)
                    && cwd.ValueKind == JsonValueKind.String)
                {
                    var value = cwd.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                        return value;
                }
            }
            catch (JsonException)
            {
                // Битый JSON не должен мешать: ниже возьмём запасной каталог.
            }
        }

        return string.IsNullOrWhiteSpace(fallbackDirectory)
            ? Environment.CurrentDirectory
            : fallbackDirectory;
    }

    public static string MuteFlagPath(string workspace)
        => Path.Combine(workspace, "Temp", "play-done.mute");

    public static bool TryConsumeMuteFlag(string workspace)
    {
        var flag = MuteFlagPath(workspace);
        if (!File.Exists(flag))
            return false;

        try
        {
            File.Delete(flag);
        }
        catch
        {
            // Флаг мог быть занят: звук всё равно пропускаем, чтобы не нарушать «без звука».
        }

        return true;
    }

    public static string? ResolveSound(string workspace, string? soundPath)
    {
        var path = string.IsNullOrWhiteSpace(soundPath)
            ? Path.Combine(workspace, "Tools", "Done.mp3")
            : Path.GetFullPath(soundPath, workspace);
        return File.Exists(path) ? path : null;
    }

    public static ProcessStartInfo CreatePlaybackStartInfo(string soundPath, string workspace)
    {
        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("не удалось определить путь к play-done");
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workspace,
        };

        if (string.Equals(
                Path.GetFileNameWithoutExtension(executable),
                "dotnet",
                StringComparison.OrdinalIgnoreCase))
        {
            startInfo.ArgumentList.Add(typeof(HookMode).Assembly.Location);
        }

        startInfo.ArgumentList.Add(soundPath);
        return startInfo;
    }

    static void StartDetached(string soundPath, string workspace)
    {
        using var process = Process.Start(CreatePlaybackStartInfo(soundPath, workspace));
    }
}

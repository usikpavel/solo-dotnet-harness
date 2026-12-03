using Microsoft.Extensions.Hosting;

namespace Issues.Features.Ui;

/// <summary>Запуск просмотрщика: `run.cmd ui [--port 9180] [--no-browser] [--repo <корень>]`.</summary>
public static class UiCommands
{
    public static async Task<int> RunAsync(string repoRoot, int port, bool noBrowser)
    {
        var app = UiHost.Build(repoRoot, port);
        await app.StartAsync();

        var url = $"http://127.0.0.1:{port}/";
        Console.WriteLine($"issues ui: {url}  (Ctrl+C — остановить)");
        if (!noBrowser)
        {
            UiLauncher.Open(url);
        }

        await app.WaitForShutdownAsync();
        return 0;
    }
}

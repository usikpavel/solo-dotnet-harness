using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Issues.Features.Mcp;

/// <summary>
/// MCP-сервер по stdio: клиент (Comate) запускает процесс `issues mcp` сам, порт не нужен.
/// Логи идут в stderr — stdout принадлежит протоколу.
/// </summary>
public static class McpCommands
{
    public static async Task<int> RunAsync(string repoRoot)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.AddSingleton(new IssuesMcpContext(repoRoot));
        builder.Services
            .AddMcpServer(options => options.ServerInfo = new Implementation
            {
                Name = "project",
                Version = "1.0.0",
            })
            .WithStdioServerTransport()
            .WithTools<IssuesTools>()
            .WithTools<ProjectTools>();

        var app = builder.Build();
        app.Services
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("issues")
            .LogInformation("issues mcp: stdio, repo={RepoRoot}", repoRoot);
        await app.RunAsync();
        return 0;
    }
}

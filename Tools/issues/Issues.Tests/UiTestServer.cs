using Issues.Features.Ui;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Issues.Tests;

/// <summary>Поднимает UI на свободном порту loopback: проверки HTTP-эндпоинтов без внешнего порта.</summary>
internal sealed class UiTestServer : IAsyncDisposable
{
    private readonly WebApplication app;

    private UiTestServer(WebApplication app, HttpClient client)
    {
        this.app = app;
        Client = client;
    }

    public HttpClient Client { get; }

    public static async Task<UiTestServer> StartAsync(string repoRoot)
    {
        var app = UiHost.Build(repoRoot, 0);
        await app.StartAsync();

        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()
            ?? throw new InvalidOperationException("Kestrel не сообщил адрес.");
        var client = new HttpClient { BaseAddress = new Uri(addresses.Addresses.First()) };
        return new UiTestServer(app, client);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
    }
}

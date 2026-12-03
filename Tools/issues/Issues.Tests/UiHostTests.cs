using System.Net;
using System.Text;
using System.Text.Json;
using Issues.Features.Ui;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

[NotInParallel]
public sealed class UiHostTests
{
    private const string Counter = "counter: 100\n\n100\n";

    [Test]
    public async Task Serves_Index_With_Etag_And_Returns_304()
    {
        using var repo = CreateRepo();
        await using var server = await UiTestServer.StartAsync(repo.Root);

        using var first = await server.Client.GetAsync("/api/index");

        await Assert.That(first.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(first.Headers.ETag).IsNotNull();

        using var document = JsonDocument.Parse(await first.Content.ReadAsStringAsync());
        var issues = document.RootElement.GetProperty("issues");
        await Assert.That(issues.GetArrayLength()).IsEqualTo(2);
        await Assert.That(issues.EnumerateArray().Any(item => item.GetProperty("id").GetString() == "100")).IsTrue();
        await Assert.That(document.RootElement.GetProperty("counter").GetInt32()).IsEqualTo(100);
        await Assert.That(document.RootElement.GetProperty("project").GetString())
            .IsEqualTo(new DirectoryInfo(repo.Root).Name);
        await Assert.That(document.RootElement.GetProperty("repoPath").GetString())
            .IsEqualTo(Path.GetFullPath(repo.Root));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/index");
        request.Headers.TryAddWithoutValidation("If-None-Match", first.Headers.ETag!.Tag);
        using var second = await server.Client.SendAsync(request);

        await Assert.That(second.StatusCode).IsEqualTo(HttpStatusCode.NotModified);
    }

    [Test]
    public async Task Reads_File_Inside_Issues()
    {
        using var repo = CreateRepo();
        await using var server = await UiTestServer.StartAsync(repo.Root);

        using var response = await server.Client.GetAsync(
            "/api/file?tree=default&path=" + Uri.EscapeDataString("Issues/Backlog/100. Feat - example.md"));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        await Assert.That(document.RootElement.GetProperty("tree").GetString()).IsEqualTo("default");
        await Assert.That(document.RootElement.GetProperty("path").GetString())
            .IsEqualTo("Issues/Backlog/100. Feat - example.md");
        await Assert.That(document.RootElement.GetProperty("content").GetString()!.Contains("100. Feat")).IsTrue();
        await Assert.That(document.RootElement.GetProperty("hash").GetString()!.Length).IsEqualTo(64);
    }

    [Test]
    public async Task Rejects_File_Outside_Issues()
    {
        using var repo = CreateRepo();
        await using var server = await UiTestServer.StartAsync(repo.Root);

        using var outside = await server.Client.GetAsync("/api/file?tree=default&path=AGENTS.md");
        using var escape = await server.Client.GetAsync(
            "/api/file?tree=default&path=" + Uri.EscapeDataString("../outside.md"));

        await Assert.That(outside.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(escape.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Open_Without_Marker_Returns_403()
    {
        using var repo = CreateRepo();
        await using var server = await UiTestServer.StartAsync(repo.Root);

        using var response = await server.Client.PostAsync(
            "/api/open",
            Json("""{"tree":"default","path":"Issues/Backlog/100. Feat - example.md"}"""));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Open_With_Marker_And_Escaping_Path_Returns_400()
    {
        using var repo = CreateRepo();
        await using var server = await UiTestServer.StartAsync(repo.Root);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/open")
        {
            Content = Json("""{"tree":"default","path":"../outside.md"}"""),
        };
        request.Headers.Add("X-Issues-Ui", "1");
        using var response = await server.Client.SendAsync(request);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Guard_Requires_Marker_And_Local_Origin()
    {
        await Assert.That(UiGuard.IsLocalMutation(null, null, 9130)).IsFalse();
        await Assert.That(UiGuard.IsLocalMutation("1", null, 9130)).IsTrue();
        await Assert.That(UiGuard.IsLocalMutation("1", "http://127.0.0.1:9130", 9130)).IsTrue();
        await Assert.That(UiGuard.IsLocalMutation("1", "http://localhost:9130", 9130)).IsTrue();
        await Assert.That(UiGuard.IsLocalMutation("1", "http://example.com:9130", 9130)).IsFalse();
        await Assert.That(UiGuard.IsLocalMutation("1", "http://127.0.0.1:9131", 9130)).IsFalse();
    }

    [Test]
    public async Task Serves_Highlight_Assets_Locally()
    {
        using var repo = CreateRepo();
        await using var server = await UiTestServer.StartAsync(repo.Root);

        using var page = await server.Client.GetAsync("/");
        var html = await page.Content.ReadAsStringAsync();
        using var script = await server.Client.GetAsync("/highlight/highlight.min.js");
        using var theme = await server.Client.GetAsync("/highlight/github-dark.min.css");

        await Assert.That(page.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(html.Contains("highlight/highlight.min.js")).IsTrue();
        await Assert.That(html.Contains("highlight/github-dark.min.css")).IsTrue();
        await Assert.That(script.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(theme.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await script.Content.ReadAsStringAsync()).Length).IsGreaterThan(100_000);
    }

    [Test]
    public async Task WebRoot_Prefers_Source_Wwwroot_Over_Build_Copy()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var project = Path.Combine(root, "Issues");
        var bin = Path.Combine(project, "bin", "Release", "net10.0");
        Directory.CreateDirectory(Path.Combine(project, "wwwroot"));
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(project, "Issues.csproj"), "<Project />");
        try
        {
            await Assert.That(UiHost.ResolveWebRoot(bin)).IsEqualTo(Path.Combine(project, "wwwroot"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task WebRoot_Falls_Back_To_Base_Directory()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        // Имя проекта уникально: в предках такого файла заведомо нет, откат детерминирован.
        var projectFileName = $"{Guid.NewGuid():N}.csproj";
        try
        {
            await Assert.That(UiHost.ResolveWebRoot(root, projectFileName)).IsEqualTo(Path.Combine(root, "wwwroot"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");


    private static TempGitRepo CreateRepo()
    {
        var repo = new TempGitRepo();
        repo.Write("Issues/COUNTER.md", Counter);
        repo.Write("Issues/Backlog/100. Feat - example.md", "# 100. Feat — example\n\nтекст\n");
        repo.Write("Issues/Backlog/101. Feat - other.md", "# 101. Feat — other\n");
        repo.Write("AGENTS.md", "# инструкции\n");
        repo.Commit("init");
        return repo;
    }
}

using System.Diagnostics;
using System.Net;
using Issues.Core.Features.Locate;
using Issues.Features.Index;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tools.Common.Text;

namespace Issues.Features.Ui;

/// <summary>Содержимое файла задачи для правой панели: исходный текст, шапка и разделы.</summary>
public sealed record UiFileContent(
    string Tree,
    string Path,
    string Hash,
    DateTime ModifiedAt,
    string Content,
    string HeaderHtml,
    IReadOnlyList<MarkdownSection> Sections);

/// <summary>Запрос UI «открыть файл в приложении по умолчанию».</summary>
public sealed record UiOpenRequest(string? Tree, string? Path);

/// <summary>Счётчик номеров задач — отдельный эндпоинт верхней панели.</summary>
public sealed record UiCounter(int Counter, int MaxNumber);

/// <summary>Отказ API в виде JSON, чтобы страница показала причину.</summary>
public sealed record UiError(string Error);

/// <summary>
/// Хост просмотрщика задач: Kestrel только на 127.0.0.1, статика из `wwwroot`, чтение индекса и файлов.
/// Просмотрщик ничего не пишет в `Issues/`: единственное действие наружу — открыть файл в редакторе.
/// </summary>
public static class UiHost
{
    public const int DefaultPort = 9180;

    public static WebApplication Build(string repoRoot, int port)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            EnvironmentName = Environments.Production,
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port));

        var app = builder.Build();
        var cache = new UiIndexCache();
        var webRoot = new PhysicalFileProvider(ResolveWebRoot(AppContext.BaseDirectory));

        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = webRoot });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = webRoot });

        app.MapGet("/api/index", (HttpContext context) => Index(context, repoRoot, cache));
        app.MapGet("/api/counter", () => Counter(repoRoot));
        app.MapGet("/api/file", (string? tree, string? path) => FileContent(repoRoot, tree, path));
        app.MapPost("/api/open", (HttpContext context, UiOpenRequest request) =>
            Open(context, repoRoot, port, request));

        return app;
    }

    /// <summary>Каталог статики для сборки: исходный `wwwroot` рядом с `Issues.csproj`, иначе — рядом с exe.</summary>
    internal static string ResolveWebRoot(string baseDirectory)
        => ResolveWebRoot(baseDirectory, "Issues.csproj");

    /// <summary>
    /// Каталог статики: исходный `wwwroot` рядом с файлом проекта, а не его копия в `bin`.
    /// Копия обновляется только сборкой, поэтому правка `view-model.js` иначе не доезжает до
    /// браузера, пока UI не остановят, пересоберут и запустят заново.
    /// </summary>
    internal static string ResolveWebRoot(string baseDirectory, string projectFileName)
    {
        for (var dir = new DirectoryInfo(baseDirectory); dir is not null; dir = dir.Parent)
        {
            var webRoot = Path.Combine(dir.FullName, "wwwroot");
            var project = Path.Combine(dir.FullName, projectFileName);
            if (File.Exists(project) && Directory.Exists(webRoot))
            {
                return webRoot;
            }
        }

        return Path.Combine(baseDirectory, "wwwroot");
    }


    static IResult Index(HttpContext context, string repoRoot, UiIndexCache cache)
    {
        var (payload, etag) = cache.Get(repoRoot);
        context.Response.Headers.ETag = etag;

        var ifNoneMatch = context.Request.Headers.IfNoneMatch.ToString();
        if (ifNoneMatch.Length > 0
            && ifNoneMatch.Split(',').Any(value => string.Equals(value.Trim(), etag, StringComparison.Ordinal)))
        {
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }

        return Results.Bytes(payload, "application/json; charset=utf-8");
    }

    static IResult Counter(string repoRoot)
    {
        var index = IssueIndexBuilder.Build(repoRoot);
        return Results.Json(new UiCounter(index.Counter, index.MaxNumber));
    }

    static IResult FileContent(string repoRoot, string? tree, string? path)
    {
        var resolved = UiPaths.Resolve(WorktreeReader.Read(repoRoot), tree, path);
        if (resolved.FullPath is null)
        {
            return Results.BadRequest(new UiError(resolved.Error ?? "не удалось разобрать путь"));
        }

        var bytes = File.ReadAllBytes(resolved.FullPath);
        var text = Utf8TextFile.Read(resolved.FullPath).Text;
        var document = MarkdownRenderer.RenderDocument(text, Path.GetDirectoryName(resolved.FullPath));
        return Results.Json(new UiFileContent(
            resolved.TreeId!,
            resolved.RelativePath!,
            IssueFileHash.OfBytes(bytes),
            File.GetLastWriteTimeUtc(resolved.FullPath),
            text,
            document.HeaderHtml,
            document.Sections));
    }

    static IResult Open(HttpContext context, string repoRoot, int port, UiOpenRequest request)
    {
        var header = context.Request.Headers[UiGuard.HeaderName].ToString();
        var origin = context.Request.Headers.Origin.ToString();
        if (!UiGuard.IsLocalMutation(header, origin, port))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var resolved = UiPaths.ResolveOpen(WorktreeReader.Read(repoRoot), request.Tree, request.Path);
        if (resolved.FullPath is null)
        {
            return Results.BadRequest(new UiError(resolved.Error ?? "не удалось разобрать путь"));
        }

        UiLauncher.Open(resolved.FullPath);
        return Results.NoContent();
    }
}

/// <summary>Открытие пути (файла или адреса) приложением, сопоставленным в Windows.</summary>
public static class UiLauncher
{
    public static void Open(string target)
    {
        using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
    }
}

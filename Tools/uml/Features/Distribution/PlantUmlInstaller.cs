using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;

namespace Uml.Features.Distribution;

/// <summary>
/// Ставит закреплённую native-сборку PlantUML в общий кэш пользователя и проверяет её целостность.
/// Кэш общий на все рабочие деревья: архив распаковывается в ~130 МБ, дублировать его в каждом дереве
/// незачем.
/// </summary>
public sealed class PlantUmlInstaller
{
    const string ExecutableName = "plantuml.exe";
    const string StampFileName = "sha256.txt";

    static readonly HttpClient HttpClient = CreateHttpClient();

    readonly ILogger<PlantUmlInstaller> logger;

    public PlantUmlInstaller(PlantUmlRelease release, ILogger<PlantUmlInstaller> logger)
    {
        Release = release;
        this.logger = logger;

        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (localApplicationData.Length == 0)
            throw new InvalidOperationException("не найден каталог LocalApplicationData для кэша PlantUML");

        VersionDirectory = Path.Combine(localApplicationData, "solo-dotnet-harness", "uml", release.Version);
    }

    public PlantUmlRelease Release { get; }

    public string VersionDirectory { get; }

    /// <summary>Путь к exe: качает и проверяет сборку, если её ещё нет.</summary>
    public async Task<string> EnsureAsync(CancellationToken cancellationToken)
    {
        if (IsFresh())
        {
            logger.LogInformation("Сборка {Version} уже установлена: {Directory}", Release.Version, VersionDirectory);
            return LocateExecutable();
        }

        logger.LogInformation(
            "Скачивание PlantUML {Version}: {Url}",
            Release.Version,
            Release.Url);

        var directory = Path.GetDirectoryName(VersionDirectory)!;
        Directory.CreateDirectory(directory);
        var archive = Path.Combine(Path.GetTempPath(), $"plantuml-{Release.Version}-{Environment.ProcessId}.zip");

        try
        {
            await DownloadAsync(archive, cancellationToken);

            var actual = await ComputeSha256Async(archive, cancellationToken);
            if (!string.Equals(actual, Release.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"SHA-256 не совпал: ожидали {Release.Sha256}, получили {actual}. "
                    + "Архив не распакован — проверьте plantuml.version.");
            }

            var staging = Path.Combine(directory, $".staging-{Guid.NewGuid():N}");
            Directory.CreateDirectory(staging);
            try
            {
                ZipFile.ExtractToDirectory(archive, staging);
                if (Directory.Exists(VersionDirectory))
                    Directory.Delete(VersionDirectory, recursive: true);
                Directory.Move(staging, VersionDirectory);
            }
            catch
            {
                if (Directory.Exists(staging))
                    Directory.Delete(staging, recursive: true);
                throw;
            }

            await File.WriteAllTextAsync(
                Path.Combine(VersionDirectory, StampFileName),
                Release.Sha256,
                cancellationToken);

            var executable = LocateExecutable();
            logger.LogInformation("Установлено: {Executable}", executable);
            return executable;
        }
        finally
        {
            if (File.Exists(archive))
                File.Delete(archive);
        }
    }

    bool IsFresh()
    {
        var stamp = Path.Combine(VersionDirectory, StampFileName);
        return TryLocateExecutable() is not null
            && File.Exists(stamp)
            && string.Equals(File.ReadAllText(stamp).Trim(), Release.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    string LocateExecutable()
        => TryLocateExecutable() ?? throw new InvalidOperationException(
            $"в {VersionDirectory} нет {ExecutableName} — удалите каталог и повторите ensure");

    string? TryLocateExecutable()
        => Directory.Exists(VersionDirectory)
            ? Directory.EnumerateFiles(VersionDirectory, ExecutableName, SearchOption.AllDirectories).FirstOrDefault()
            : null;

    async Task DownloadAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await HttpClient.GetAsync(
            Release.Url,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var target = File.Create(path);
        await source.CopyToAsync(target, cancellationToken);
    }

    static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("solo-dotnet-harness-uml/1.0");
        return client;
    }
}

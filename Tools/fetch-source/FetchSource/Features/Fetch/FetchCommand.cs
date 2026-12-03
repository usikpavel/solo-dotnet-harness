using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FetchSource.Common;
using FetchSource.Features.Charset;
using FetchSource.Features.Text;

namespace FetchSource.Features.Fetch;

/// <summary>
/// Загрузка: HttpClient (распаковка gzip/deflate — вручную по сигнатуре, как в прежней версии),
/// определение кодировки, по умолчанию HTML превращается в текст. Отчёт — только ASCII.
/// </summary>
public static class FetchCommand
{
    const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120 Safari/537.36";

    static readonly HttpClient Client = CreateClient();
    static readonly Regex UnsafeName = new(@"[^\w.\-]+", RegexOptions.Compiled);

    public static int Execute(
        OutputPaths paths,
        IReadOnlyList<string> urls,
        string? outPath,
        string? charset,
        string? profile,
        bool raw,
        bool keepHtml,
        int timeoutSeconds)
    {
        var single = urls.Count == 1;
        var targets = new List<string>();

        if (single && outPath is not null && Path.GetExtension(outPath).Length > 0)
        {
            targets.Add(Path.GetFullPath(outPath));
            Directory.CreateDirectory(Path.GetDirectoryName(targets[0])!);
        }
        else
        {
            var directory = outPath is null ? paths.OutDir : Path.GetFullPath(outPath);
            Directory.CreateDirectory(directory);
            targets.AddRange(urls.Select(url => Path.Combine(directory, Slug(url) + (raw ? ".raw" : ".txt"))));
        }

        var exitCode = 0;

        for (var index = 0; index < urls.Count; index++)
        {
            var url = urls[index];
            var target = targets[index];

            byte[] response;
            try
            {
                response = Fetch(url, timeoutSeconds);
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or WebException)
            {
                Console.WriteLine($"ERR  url={url} error={exception.GetType().Name}");
                exitCode = 1;
                continue;
            }

            var (data, how) = Decompress(response);

            if (raw)
            {
                File.WriteAllBytes(target, data);
                Console.WriteLine($"OK   enc=raw decompress={how} bytes={data.Length} out={target}");
                continue;
            }

            DecodedPage page;
            try
            {
                page = PageDecoder.Decode(data, charset, profile);
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                Console.WriteLine($"ERR  url={url} error={exception.Message}");
                exitCode = 1;
                continue;
            }

            var text = keepHtml ? page.Text : HtmlToText.Convert(page.Text);
            File.WriteAllText(target, text, new UTF8Encoding(false));

            var flag = page.Trusted ? string.Empty : "  [!] encoding guessed";
            Console.WriteLine(
                $"OK   enc={page.Charset} score={page.Score} decompress={how} bytes={data.Length} chars={text.Length} out={target}{flag}");
        }

        return exitCode;
    }

    /// <summary>gzip/deflate → байты; возвращает (bytes, как распаковали).</summary>
    public static (byte[] Data, string How) Decompress(byte[] raw)
    {
        if (raw.Length >= 2 && raw[0] == 0x1F && raw[1] == 0x8B)
            return (Decompress(raw, new GZipStream(new MemoryStream(raw), CompressionMode.Decompress)), "gzip");

        if (raw.Length >= 1 && raw[0] == 0x78)
        {
            try
            {
                return (Decompress(raw, new ZLibStream(new MemoryStream(raw), CompressionMode.Decompress)), "deflate");
            }
            catch (InvalidDataException)
            {
                // не deflate — оставляем как есть
            }
        }

        return (raw, "none");
    }

    /// <summary>Имя файла из URL: безопасные символы + короткий хеш (разные URL не перетирают друг друга).</summary>
    public static string Slug(string url)
    {
        var baseName = Regex.Replace(url, "^https?://", string.Empty);
        baseName = UnsafeName.Replace(baseName, "_")[..Math.Min(UnsafeName.Replace(baseName, "_").Length, 80)].Trim('_');
        if (baseName.Length == 0)
            baseName = "page";

        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url)))[..8].ToLowerInvariant();
        return $"{baseName}_{hash}";
    }

    static byte[] Fetch(string url, int timeoutSeconds)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        using var response = Client.Send(request, HttpCompletionOption.ResponseContentRead, timeout.Token);
        response.EnsureSuccessStatusCode();

        using var stream = response.Content.ReadAsStream(timeout.Token);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    static byte[] Decompress(byte[] raw, Stream decompressor)
    {
        using var stream = decompressor;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "ru-RU,ru;q=0.9");
        client.Timeout = TimeSpan.FromMinutes(5);
        return client;
    }
}

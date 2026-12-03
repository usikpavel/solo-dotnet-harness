using System.Text;
using FetchSource.Features.Charset;
using FetchSource.Features.Text;
using TUnit.Assertions;
using TUnit.Core;

namespace FetchSource.Tests;

public sealed class DecoderTests
{
    static DecoderTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Test]
    public async Task Utf8_Cyrillic_Is_Trusted()
    {
        var raw = Encoding.UTF8.GetBytes("<html><body>Проверка кодировки</body></html>");

        var page = PageDecoder.Decode(raw, null);

        await Assert.That(page.Charset).IsEqualTo("utf-8");
        await Assert.That(page.Trusted).IsTrue();
    }

    [Test]
    public async Task Utf8_Bom_Is_Stripped()
    {
        var raw = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("Статья 217"))
            .ToArray();

        var page = PageDecoder.Decode(raw, null);

        await Assert.That(page.Text.StartsWith("Статья", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Cp1251_Is_Recognized_Without_Meta()
    {
        var raw = Encoding.GetEncoding(1251).GetBytes("<html><body>Проверка кодировки</body></html>");

        var page = PageDecoder.Decode(raw, null);

        await Assert.That(page.Charset).IsEqualTo("cp1251");
    }

    [Test]
    public async Task Meta_Charset_Makes_Result_Trusted()
    {
        const string html = "<html><head><meta charset=\"windows-1251\"></head><body>Проверка кодировки</body></html>";
        var raw = Encoding.GetEncoding(1251).GetBytes(html);

        var page = PageDecoder.Decode(raw, null);

        await Assert.That(page.Charset).IsEqualTo("windows-1251");
        await Assert.That(page.Trusted).IsTrue();
    }

    [Test]
    public async Task Forced_Charset_Wins()
    {
        var raw = Encoding.GetEncoding(1251).GetBytes("Проверка кодировки");

        var page = PageDecoder.Decode(raw, "cp1251");

        await Assert.That(page.Charset).IsEqualTo("cp1251");
        await Assert.That(page.Trusted).IsTrue();
    }

    [Test]
    public async Task Html_Becomes_Text()
    {
        const string html = "<html><head><style>p{}</style></head><body><h1>Заголовок</h1><p>Первый&nbsp;абзац</p><p>Второй</p></body></html>";

        var text = HtmlToText.Convert(html);

        await Assert.That(text.Contains("Заголовок")).IsTrue();
        await Assert.That(text.Contains("Первый абзац")).IsTrue();
        await Assert.That(text.Contains('<')).IsFalse();
        await Assert.That(text.Contains("p{}")).IsFalse();
    }

    [Test]
    public async Task Slug_Is_Safe_And_Stable()
    {
        const string url = "https://www.consultant.ru/document/cons_doc_LAW_480697/b004fed0/?a=1";

        var slug = FetchSource.Features.Fetch.FetchCommand.Slug(url);

        await Assert.That(slug.Any(symbol => "<>:\"/\\|?*".Contains(symbol))).IsFalse();
        await Assert.That(FetchSource.Features.Fetch.FetchCommand.Slug(url)).IsEqualTo(slug);
    }

    [Test]
    public async Task Shift_Jis_Meta_Is_Trusted_Without_Cyrillic()
    {
        const string html = "<html><head><meta charset=shift_jis></head><body>日本語のページ</body></html>";
        var raw = Encoding.GetEncoding(932).GetBytes(html);

        var page = PageDecoder.Decode(raw, null);

        await Assert.That(page.Charset).IsEqualTo("shift_jis");
        await Assert.That(page.Trusted).IsTrue();
        await Assert.That(page.Text.Contains("日本語", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task Forced_Shift_Jis_Is_Trusted_Without_Cyrillic()
    {
        var raw = Encoding.GetEncoding(932).GetBytes("日本語のページ");

        var page = PageDecoder.Decode(raw, "shift_jis");

        await Assert.That(page.Charset).IsEqualTo("shift_jis");
        await Assert.That(page.Trusted).IsTrue();
        await Assert.That(page.Text.Contains("日本語", StringComparison.Ordinal)).IsTrue();
    }
}

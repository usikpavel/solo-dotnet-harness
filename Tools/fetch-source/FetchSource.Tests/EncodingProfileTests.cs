using System.Text;
using System.Text.RegularExpressions;
using FetchSource.Features.Charset;
using TUnit.Assertions;
using TUnit.Core;

namespace FetchSource.Tests;

/// <summary>
/// Автодетект кодировок не-кириллических семейств на байтах реальных страниц (`TestSamples`).
/// Фикстуры — первые 16 КБ архивных страниц; `meta` в них есть, для проверки детекта он вырезается.
/// </summary>
public sealed class EncodingProfileTests
{
	static EncodingProfileTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

	[Test]
	public async Task ShiftJis_Page_Is_Detected_Without_Meta()
	{
		var page = PageDecoder.Decode(WithoutMeta(Sample("ShiftJisPage")), null);

		await Assert.That(page.Charset).IsEqualTo("shift_jis");
		await Assert.That(page.Trusted).IsFalse();
		await Assert.That(page.Text.Contains("首相官邸", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task Gbk_Page_Is_Detected_Without_Meta()
	{
		var page = PageDecoder.Decode(WithoutMeta(Sample("GbkPage")), null);

		await Assert.That(page.Charset).IsEqualTo("gbk");
		await Assert.That(page.Trusted).IsFalse();
		await Assert.That(page.Text.Contains("人民网", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task Big5_Page_Is_Detected_Without_Meta()
	{
		var page = PageDecoder.Decode(WithoutMeta(Sample("Big5Page")), null);

		await Assert.That(page.Charset).IsEqualTo("big5");
		await Assert.That(page.Trusted).IsFalse();
		await Assert.That(page.Text.Contains("開運鑑定團", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task EucKr_Page_Is_Detected_Without_Meta()
	{
		var page = PageDecoder.Decode(WithoutMeta(Sample("EucKrPage")), null);

		await Assert.That(page.Charset).IsEqualTo("euc-kr");
		await Assert.That(page.Trusted).IsFalse();
		await Assert.That(page.Text.Contains("동아닷컴", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task Cp1256_Page_Is_Detected_Without_Meta()
	{
		var page = PageDecoder.Decode(WithoutMeta(Sample("Cp1256Page")), null);

		await Assert.That(page.Charset).IsEqualTo("cp1256");
		await Assert.That(page.Trusted).IsFalse();
		await Assert.That(page.Text.Contains("جريدة الرياض", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task Cp1250_Page_Is_Detected_Without_Meta()
	{
		var page = PageDecoder.Decode(WithoutMeta(Sample("Cp1250Page")), null);

		await Assert.That(page.Charset).IsEqualTo("cp1250");
		await Assert.That(page.Trusted).IsFalse();
		await Assert.That(page.Text.Contains("nejdůvěryhodnější", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task Meta_Charset_Of_Each_Page_Is_Trusted()
	{
		var pages = new (string Directory, string Charset)[]
		{
			("ShiftJisPage", "shift_jis"),
			("GbkPage", "gb2312"),
			("Big5Page", "big5"),
			("EucKrPage", "euc-kr"),
			("Cp1256Page", "windows-1256"),
			("Cp1250Page", "windows-1250"),
		};

		foreach (var (directory, charset) in pages)
		{
			var page = PageDecoder.Decode(Sample(directory), null);

			await Assert.That(page.Charset).IsEqualTo(charset);
			await Assert.That(page.Trusted).IsTrue();
		}
	}

	[Test]
	public async Task Forced_Profile_Japanese_Detects_Shift_Jis()
	{
		var page = PageDecoder.Decode(WithoutMeta(Sample("ShiftJisPage")), null, "japanese");

		await Assert.That(page.Charset).IsEqualTo("shift_jis");
		await Assert.That(page.Trusted).IsFalse();
	}

	[Test]
	public async Task Forced_Profile_Chinese_Detects_Big5()
	{
		var page = PageDecoder.Decode(WithoutMeta(Sample("Big5Page")), null, "chinese");

		await Assert.That(page.Charset).IsEqualTo("big5");
	}

	[Test]
	public async Task Forced_Profile_That_Does_Not_Match_Page_Reports_Error()
	{
		await Assert.That(() => PageDecoder.Decode(WithoutMeta(Sample("ShiftJisPage")), null, "cyrillic"))
			.Throws<InvalidOperationException>();
	}

	[Test]
	public async Task Unknown_Profile_Is_Rejected()
	{
		await Assert.That(() => PageDecoder.Decode(Sample("ShiftJisPage"), null, "klingon"))
			.Throws<ArgumentException>();
	}

	static byte[] Sample(string directory)
	{
		var path = Path.Combine(
			RepositoryRoot(), "Tools", "fetch-source", "FetchSource.Tests", "TestSamples", directory, "page.raw");
		return File.ReadAllBytes(path);
	}

	static byte[] WithoutMeta(byte[] raw)
	{
		var head = Encoding.ASCII.GetString(raw, 0, Math.Min(raw.Length, 16384));
		var match = Regex.Match(head, "<meta[^>]*charset[^>]*>", RegexOptions.IgnoreCase);
		return match.Success
			? [.. raw[..match.Index], .. raw[(match.Index + match.Length)..]]
			: raw;
	}

	static string RepositoryRoot()
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
				return directory.FullName;
		}

		throw new InvalidOperationException($"repository root not found above {AppContext.BaseDirectory}");
	}
}

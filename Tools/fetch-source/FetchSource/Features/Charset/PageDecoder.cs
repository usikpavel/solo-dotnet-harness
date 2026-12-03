using System.Text;
using System.Text.RegularExpressions;
using UtfUnknown;

namespace FetchSource.Features.Charset;

/// <summary>Результат определения кодировки: текст, кодировка, оценка и доверяем ли мы ей.</summary>
public sealed record DecodedPage(string Text, string Charset, int Score, bool Trusted);

/// <summary>
/// Определение кодировки первоисточника. Порядок: BOM, принудительная кодировка, принудительный
/// профиль, `meta charset`, строгий UTF-8, затем статистический детектор `UTF.Unknown` с профилями
/// (диапазоны Unicode и кодировки-кандидаты). Без `meta` и `--charset` кодировка считается подобранной.
/// **`iso-8859-5` в кандидатах нет**: она декодирует любой байт в кириллицу и обманывает оценку.
/// </summary>
public static class PageDecoder
{
	static readonly Regex Mojibake = new("[\\u2500-\\u259F\\uFFFD]", RegexOptions.Compiled);
	static readonly Regex MetaCharsetPattern = new("charset=[\"']?([\\w-]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public static string? MetaCharset(byte[] raw)
	{
		var head = Encoding.ASCII.GetString(raw, 0, Math.Min(raw.Length, 16384));
		var match = MetaCharsetPattern.Match(head);
		return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
	}

	public static DecodedPage Decode(byte[] raw, string? forced, string? profileName = null)
	{
		if (raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF)
			raw = raw[3..];
		else if (raw.Length >= 2 && ((raw[0] == 0xFF && raw[1] == 0xFE) || (raw[0] == 0xFE && raw[1] == 0xFF)))
			forced ??= "utf-16";

		if (!string.IsNullOrEmpty(forced))
			return DecodeWith(raw, forced, trusted: true);

		if (!string.IsNullOrEmpty(profileName))
		{
			var profile = LanguageProfiles.Find(profileName)
				?? throw new ArgumentException(
					$"unknown profile: {profileName}; available: {string.Join(", ", LanguageProfiles.All.Select(item => item.Name))}");
			return Detect(raw, profile);
		}

		var meta = MetaCharset(raw);
		if (meta is not null)
		{
			var text = TryDecode(raw, meta);
			if (text is not null && !Mojibake.IsMatch(text))
				return new DecodedPage(text, meta, Score(text, ProfileFor(meta)), true);
		}

		var utf8 = TryDecodeStrict(raw, 65001);
		if (utf8 is not null)
			return new DecodedPage(utf8, "utf-8", Score(utf8), meta is null);

		return Detect(raw, null);
	}

	/// <summary>
	/// Доля не-ASCII букв в ожидаемых диапазонах профиля (в процентах) минус штраф за `U+FFFD`,
	/// символы рамок CP866 и непечатные. ASCII-разметка в знаменатель не входит.
	/// Без профиля ожидаемыми считаются диапазоны всех профилей.
	/// </summary>
	public static int Score(string text, LanguageProfile? profile = null)
	{
		var letters = 0;
		var expected = 0;
		var junk = 0;
		foreach (var symbol in text)
		{
			if (!char.IsLetter(symbol) || symbol < 0x80)
			{
				if (IsJunk(symbol))
					junk++;
				continue;
			}

			letters++;
			if (profile?.Contains(symbol) ?? LanguageProfiles.IsExpected(symbol))
				expected++;
		}

		var share = letters == 0 ? 0 : (int)Math.Round(100.0 * expected / letters);
		return share - 8 * junk;
	}

	static DecodedPage DecodeWith(byte[] raw, string charset, bool trusted)
	{
		var text = TryDecode(raw, charset)
			?? throw new ArgumentException($"unknown encoding: {charset}");
		return new DecodedPage(text, charset, Score(text, ProfileFor(charset)), trusted);
	}

	/// <summary>
	/// Статистический детектор `UTF.Unknown`; профиль (если задан) ограничивает кодировки-кандидаты.
	/// Без профиля берётся ответ детектора как есть — он знает больше кодировок, чем описано профилями.
	/// </summary>
	static DecodedPage Detect(byte[] raw, LanguageProfile? profile)
	{
		var result = CharsetDetector.DetectFromBytes(raw);
		var details = result.Details.Where(detail => detail.Encoding is not null);
		var matching = profile is null
			? details
			: details.Where(detail => detail.Encoding is { } encoding && profile.ContainsCodePage(encoding.CodePage));
		var chosen = matching.OrderByDescending(detail => detail.Confidence).FirstOrDefault();

		if (chosen?.Encoding is { } detected)
		{
			var (charset, encoding) = Normalize(raw, detected);
			var text = encoding.GetString(raw);
			return new DecodedPage(text, charset, Score(text, profile ?? LanguageProfiles.FindByCodePage(encoding.CodePage)), false);
		}

		if (profile is not null)
			throw new InvalidOperationException($"profile {profile.Name}: encoding not detected");

		return new DecodedPage(Encoding.UTF8.GetString(raw), "utf-8/replace", -1, false);
	}

	/// <summary>
	/// Ответ детектора → кодировка из профиля. `gb18030` — надмножество GBK, `ks_c_5601-1987` —
	/// надмножество EUC-KR: если байты декодируются узкой кодировкой, возвращаем её.
	/// </summary>
	static (string Charset, Encoding Encoding) Normalize(byte[] raw, Encoding detected)
	{
		if (detected.CodePage == 54936 && TryDecodeStrict(raw, 936) is not null)
			return ("gbk", Encoding.GetEncoding(936));

		if (detected.CodePage == 949 && TryDecodeStrict(raw, 51949) is not null)
			return ("euc-kr", Encoding.GetEncoding(51949));

		return (CanonicalName(detected.CodePage, detected.WebName), detected);
	}

	static LanguageProfile? ProfileFor(string charset) =>
		LanguageProfiles.FindByCodePage(Resolve(charset).CodePage);

	static bool IsJunk(char symbol) =>
		symbol == '\uFFFD'
		|| (symbol is >= '\u2500' and <= '\u259F')
		|| (char.IsControl(symbol) && symbol is not ('\r' or '\n' or '\t'));

	static string CanonicalName(int codePage, string fallback) => codePage switch
	{
		65001 => "utf-8",
		1200 => "utf-16",
		1250 => "cp1250",
		1251 => "cp1251",
		1252 => "cp1252",
		1255 => "cp1255",
		1256 => "cp1256",
		20866 => "koi8-r",
		866 => "cp866",
		932 => "shift_jis",
		51932 => "euc-jp",
		936 => "gbk",
		54936 => "gb18030",
		950 => "big5",
		51949 => "euc-kr",
		949 => "ks_c_5601-1987",
		28605 => "iso-8859-15",
		_ => fallback.ToLowerInvariant(),
	};

	/// <summary>
	/// Имя кодировки → объект. .NET знает кодовые страницы не по всем привычным именам
	/// (`cp1251` там `windows-1251`, `cp866` — `ibm866`), поэтому имена с картой переводим в номера.
	/// </summary>
	static Encoding Resolve(string charset) => charset.ToLowerInvariant() switch
	{
		"utf-8" or "utf8" => Encoding.UTF8,
		"utf-16" or "utf-16le" => Encoding.Unicode,
		"utf-16be" => Encoding.BigEndianUnicode,
		"cp1250" or "windows-1250" => Encoding.GetEncoding(1250),
		"cp1251" or "windows-1251" => Encoding.GetEncoding(1251),
		"cp1252" or "windows-1252" => Encoding.GetEncoding(1252),
		"cp1255" or "windows-1255" => Encoding.GetEncoding(1255),
		"cp1256" or "windows-1256" => Encoding.GetEncoding(1256),
		"koi8-r" or "koi8r" => Encoding.GetEncoding(20866),
		"cp866" or "ibm866" => Encoding.GetEncoding(866),
		"shift_jis" or "shift-jis" or "sjis" or "x-sjis" => Encoding.GetEncoding(932),
		"euc-jp" or "x-euc-jp" => Encoding.GetEncoding(51932),
		"gbk" or "gb2312" or "gb_2312-80" or "x-gbk" => Encoding.GetEncoding(936),
		"gb18030" => Encoding.GetEncoding(54936),
		"big5" or "big-5" or "x-x-big5" => Encoding.GetEncoding(950),
		"euc-kr" or "euckr" => Encoding.GetEncoding(51949),
		"ks_c_5601-1987" or "cp949" or "uhc" => Encoding.GetEncoding(949),
		"iso-8859-15" or "iso8859-15" or "latin9" => Encoding.GetEncoding(28605),
		"iso-8859-1" or "iso8859-1" or "latin1" => Encoding.GetEncoding(28591),
		_ => Encoding.GetEncoding(charset),
	};

	static string? TryDecode(byte[] raw, string charset)
	{
		try
		{
			return Resolve(charset).GetString(raw);
		}
		catch (Exception exception) when (exception is ArgumentException or DecoderFallbackException or NotSupportedException)
		{
			return null;
		}
	}

	static string? TryDecodeStrict(byte[] raw, int codePage)
	{
		try
		{
			var encoding = codePage == 65001
				? new UTF8Encoding(false, true)
				: Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
			return encoding.GetString(raw);
		}
		catch (Exception exception) when (exception is ArgumentException or DecoderFallbackException or NotSupportedException)
		{
			return null;
		}
	}
}

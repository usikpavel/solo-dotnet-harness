namespace FetchSource.Features.Charset;

/// <summary>Диапазон Unicode, в котором профиль ожидает осмысленные символы.</summary>
public sealed record UnicodeRange(int From, int To)
{
	public bool Contains(char symbol) => symbol >= From && symbol <= To;
}

/// <summary>
/// Языковой профиль: кодировки-кандидаты и диапазоны Unicode, в которых профиль ожидает буквы.
/// Профиль задаёт, какие кодировки рассматривает `--profile` и что считается осмысленным текстом
/// при оценке; сам выбор кодировки делает статистический детектор.
/// </summary>
public sealed record LanguageProfile(string Name, int[] CodePages, UnicodeRange[] Ranges)
{
	public bool ContainsCodePage(int codePage) => CodePages.Contains(codePage);

	public bool Contains(char symbol) => Ranges.Any(range => range.Contains(symbol));
}

/// <summary>
/// Профили языков и письменностей: кириллица, японский (кана + иероглифы), китайский,
/// корейский, арабский, иврит, латиница. Кодировки-кандидаты — те, что встречаются на страницах
/// этих письменностей; `iso-8859-5` в кириллице нет — она декодирует любой байт в кириллицу.
/// </summary>
public static class LanguageProfiles
{
	public static readonly LanguageProfile Cyrillic = new(
		"cyrillic", [1251, 20866, 866], [new UnicodeRange(0x0400, 0x052F)]);

	public static readonly LanguageProfile Japanese = new(
		"japanese", [932, 51932],
		[
			new UnicodeRange(0x3040, 0x309F), // хирагана
			new UnicodeRange(0x30A0, 0x30FF), // катакана
			new UnicodeRange(0x31F0, 0x31FF), // катакана, расширение
			new UnicodeRange(0x3400, 0x4DBF), // CJK, расширение A
			new UnicodeRange(0x4E00, 0x9FFF), // CJK
			new UnicodeRange(0xF900, 0xFAFF), // CJK, совместимость
			new UnicodeRange(0xFF61, 0xFF9F), // полуширинная катакана
		]);

	public static readonly LanguageProfile Chinese = new(
		"chinese", [936, 54936, 950],
		[
			new UnicodeRange(0x3400, 0x4DBF), // CJK, расширение A
			new UnicodeRange(0x4E00, 0x9FFF), // CJK
			new UnicodeRange(0xF900, 0xFAFF), // CJK, совместимость
		]);

	public static readonly LanguageProfile Korean = new(
		"korean", [51949, 949],
		[
			new UnicodeRange(0x1100, 0x11FF), // хангыль, чамо
			new UnicodeRange(0x3130, 0x318F), // хангыль, совместимость
			new UnicodeRange(0xAC00, 0xD7A3), // слоги хангыль
			new UnicodeRange(0xFFA0, 0xFFDC), // полуширинный хангыль
		]);

	public static readonly LanguageProfile Arabic = new(
		"arabic", [1256],
		[
			new UnicodeRange(0x0600, 0x06FF),
			new UnicodeRange(0x0750, 0x077F),
			new UnicodeRange(0x08A0, 0x08FF),
			new UnicodeRange(0xFB50, 0xFDFF), // формы представления A
			new UnicodeRange(0xFE70, 0xFEFF), // формы представления B
		]);

	public static readonly LanguageProfile Hebrew = new(
		"hebrew", [1255],
		[
			new UnicodeRange(0x0590, 0x05FF),
			new UnicodeRange(0xFB1D, 0xFB4F), // формы представления
		]);

	public static readonly LanguageProfile Latin = new(
		"latin", [1250, 1252, 28605],
		[
			new UnicodeRange(0x00C0, 0x00FF), // Latin-1, буквы
			new UnicodeRange(0x0100, 0x017F), // Latin Extended-A
			new UnicodeRange(0x0180, 0x024F), // Latin Extended-B
		]);

	public static readonly IReadOnlyList<LanguageProfile> All =
		[Cyrillic, Japanese, Chinese, Korean, Arabic, Hebrew, Latin];

	public static LanguageProfile? Find(string name) =>
		All.FirstOrDefault(profile => profile.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

	public static LanguageProfile? FindByCodePage(int codePage) =>
		All.FirstOrDefault(profile => profile.ContainsCodePage(codePage));

	public static bool IsExpected(char symbol) => All.Any(profile => profile.Contains(symbol));
}

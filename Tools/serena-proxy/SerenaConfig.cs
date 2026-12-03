using System.Text;

namespace SerenaProxy;

/// <summary>
/// Запись списка `projects:` в `serena_config.yml`: её строки в файле (свёрнутая запись занимает
/// несколько) и сам путь.
/// </summary>
readonly record struct ProjectEntry(int FirstLine, int LineCount, string Root);

/// <summary>
/// Чтение и правка `~/.serena/serena_config.yml` — файла, которым владеет Serena. Пишет его сама Serena
/// через `yaml.dump`, а тот сворачивает длинные значения на несколько строк (ширина около 80 символов):
/// при переносе YAML заменяет перевод строки пробелом, поэтому продолжения склеиваем через пробел, а не
/// читаем первую строку записи как весь путь. Правим построчно и только список `projects:` — пересборка
/// YAML целиком потеряла бы остальные настройки.
/// </summary>
static class SerenaConfig
{
	/// <summary>Файл Serena по умолчанию; `prune --config` подменяет его своим путём.</summary>
	public static string DefaultPath => System.IO.Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".serena", "serena_config.yml");

	/// <summary>Файл как текст; признак BOM запоминаем, чтобы вернуть его на место при записи.</summary>
	public static (string Text, bool HasBom) Read(string path)
	{
		var bytes = File.ReadAllBytes(path);
		var hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

		return (Encoding.UTF8.GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0)), hasBom);
	}

	public static void Write(string path, string text, bool hasBom) =>
		File.WriteAllText(path, text, new UTF8Encoding(hasBom));

	/// <summary>Записи списка `projects:` в порядке появления; список кончается на первом другом ключе.</summary>
	public static List<ProjectEntry> Entries(string text)
	{
		var lines = text.Split('\n');
		var entries = new List<ProjectEntry>();

		var start = Array.FindIndex(lines, line => line.TrimEnd('\r') == "projects:");
		if (start < 0) { return entries; }

		for (var index = start + 1; index < lines.Count(); index++)
		{
			var value = lines[index].TrimEnd('\r');
			if (!value.StartsWith("- ", StringComparison.Ordinal))
			{
				// строка с отступом без своего `- ` — продолжение свёрнутого пути предыдущей записи
				if (value.StartsWith(' ') && value.Trim().Length > 0 && entries.Count > 0)
				{
					var last = entries[^1];
					entries[^1] = last with { LineCount = last.LineCount + 1, Root = last.Root + " " + value.Trim() };
					continue;
				}

				break;
			}

			entries.Add(new ProjectEntry(index, 1, value[2..].Trim().Trim('"')));
		}

		return entries;
	}

	/// <summary>Текст без указанных записей — вместе с их строками-продолжениями.</summary>
	public static string Without(string text, IReadOnlyList<ProjectEntry> entries)
	{
		var lines = text.Split('\n').ToList();

		foreach (var entry in entries.OrderByDescending(item => item.FirstLine))
			lines.RemoveRange(entry.FirstLine, entry.LineCount);

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Страховка перед записью чужого файла: в правке должны остаться ровно те записи, которые мы не
	/// убирали. Ловит ошибку разбора (например, свёрнутый путь, принятый за целую запись), из-за которой
	/// в файле осталась бы осиротевшая строка-продолжение.
	/// </summary>
	public static void AssertEntries(string text, IEnumerable<string> expectedRoots)
	{
		if (!Entries(text).Select(entry => entry.Root).SequenceEqual(expectedRoots))
			throw new SerenaException("список `projects:` после правки не сошёлся — файл не тронут");
	}
}

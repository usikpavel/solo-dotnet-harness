using System.Text.RegularExpressions;

namespace UpdateUpstream;

/// <summary>
/// Обновление вендоренного `upstream/`: пин из `UPSTREAM.md` → клон базы → наложение нашего дерева →
/// дельта (`git diff --cached`) → клон нового ref → `git apply` → зеркальная синхронизация. Конфликт
/// дельты оставляет `upstream/` нетронутым: дельта кладётся в `.out/update-conflict.patch`.
/// </summary>
public static class Updater
{
	static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
	{
		"bin", "obj", ".out", ".git",
	};

	static readonly Regex PinPattern = new(@"commit:\s*`?([0-9a-f]{7,40})`?", RegexOptions.IgnoreCase);

	public static void Run(UpdateOptions options, TextWriter output)
	{
		var root = Path.GetFullPath(options.Root);
		var upstream = Path.Combine(root, "upstream");
		var upstreamMd = Path.Combine(root, "UPSTREAM.md");
		var work = Path.Combine(root, ".tmp-update");

		if (!Directory.Exists(upstream)) { throw new UpdateException($"нет каталога upstream: {upstream}"); }
		if (!File.Exists(upstreamMd)) { throw new UpdateException($"нет UPSTREAM.md: {upstreamMd}"); }

		var pin = ReadPin(upstreamMd);
		output.WriteLine($"база: upstream@{pin}");

		if (Directory.Exists(work)) { DeleteDirectory(work); }
		Directory.CreateDirectory(work);

		var baseDir = Path.Combine(work, "base");
		Git.Clone(options.Url, baseDir, work);
		Git.Checkout(baseDir, pin);
		DeleteDirectory(Path.Combine(baseDir, ".git"));
		Git.Init(baseDir);
		Git.AddAll(baseDir);
		Git.Commit(baseDir, "base");

		output.WriteLine("дельта: наше дерево против базы");
		Mirror(upstream, baseDir);
		Git.AddAll(baseDir);

		var delta = Path.Combine(work, "delta.patch");
		Git.DiffCached(baseDir, delta);

		var deltaText = File.ReadAllText(delta);
		var files = deltaText.Split('\n').Count(line => line.StartsWith("diff --git ", StringComparison.Ordinal));
		output.WriteLine($"дельта: {files} файлов, {new FileInfo(delta).Length:N0} байт");

		foreach (var line in deltaText.Split('\n').Where(line => line.StartsWith("diff --git ", StringComparison.Ordinal)))
		{
			var name = line["diff --git a/".Length..];
			var separator = name.IndexOf(" b/", StringComparison.Ordinal);
			output.WriteLine("  " + (separator >= 0 ? name[..separator] : name));
		}

		if (options.DryRun)
		{
			output.WriteLine("DryRun: ничего не менял.");
			DeleteDirectory(work);
			return;
		}

		if (string.IsNullOrWhiteSpace(options.Ref))
			throw new UpdateException("нужен --ref: коммит, тег или ветка upstream");

		output.WriteLine($"новый upstream: {options.Ref}");
		var newDir = Path.Combine(work, "new");
		Git.Clone(options.Url, newDir, work);
		Git.Checkout(newDir, options.Ref!);
		DeleteDirectory(Path.Combine(newDir, ".git"));
		Git.Init(newDir);
		Git.AddAll(newDir);
		Git.Commit(newDir, "upstream");

		var apply = Git.Apply(newDir, delta);
		if (apply.Code != 0)
		{
			var conflictDelta = Path.Combine(root, ".out", "update-conflict.patch");
			Directory.CreateDirectory(Path.GetDirectoryName(conflictDelta)!);
			File.Copy(delta, conflictDelta, true);
			DeleteDirectory(work);

			throw new UpdateException(
				$"дельта не легла на {options.Ref} — upstream изменил те же места; upstream/ не тронут. "
				+ $"Дельта сохранена: {conflictDelta}. {apply.Output}");
		}

		DeleteDirectory(Path.Combine(newDir, ".git"));
		output.WriteLine($"синхронизация в {upstream}");
		Mirror(newDir, upstream);
		DeleteDirectory(work);

		output.WriteLine("OK: дерево обновлено");
		output.WriteLine(
			$"Дальше: Tools\\serena-dotnet\\run.cmd build; run.cmd test; run.cmd selftest; "
			+ $"обновить пин в UPSTREAM.md на {options.Ref}");
	}

	public static string DefaultRoot()
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
				return Path.Combine(directory.FullName, "Tools", "serena-dotnet");
		}

		throw new UpdateException($"не найден корень репозитория выше {AppContext.BaseDirectory}");
	}

	static string ReadPin(string upstreamMd)
	{
		var match = PinPattern.Match(File.ReadAllText(upstreamMd));
		return match.Success
			? match.Groups[1].Value
			: throw new UpdateException($"не нашёл пин-коммит в {upstreamMd}");
	}

	static void Mirror(string source, string target)
	{
		Directory.CreateDirectory(target);

		foreach (var entry in Directory.EnumerateFileSystemEntries(target).ToList())
		{
			var name = Path.GetFileName(entry);
			if (Excluded.Contains(name)) { continue; }

			var sourceEntry = Path.Combine(source, name);
			if (!File.Exists(sourceEntry) && !Directory.Exists(sourceEntry)) { DeleteEntry(entry); }
		}

		foreach (var entry in Directory.EnumerateFileSystemEntries(source).ToList())
		{
			var name = Path.GetFileName(entry);
			if (Excluded.Contains(name)) { continue; }

			var targetEntry = Path.Combine(target, name);
			if (Directory.Exists(entry))
			{
				if (File.Exists(targetEntry)) { File.Delete(targetEntry); }
				Mirror(entry, targetEntry);
				continue;
			}

			if (Directory.Exists(targetEntry)) { Directory.Delete(targetEntry, true); }
			Directory.CreateDirectory(Path.GetDirectoryName(targetEntry)!);
			File.Copy(entry, targetEntry, true);
		}
	}

	static void DeleteEntry(string path)
	{
		if (Directory.Exists(path)) { DeleteDirectory(path); }
		else if (File.Exists(path)) { File.Delete(path); }
	}

	static void DeleteDirectory(string path)
	{
		if (!Directory.Exists(path)) { return; }

		foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
			File.SetAttributes(file, FileAttributes.Normal);

		Directory.Delete(path, true);
	}
}

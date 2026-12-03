using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Tools.Common.Text;

namespace Md.Services;

/// <summary>
/// Проверка и починка markdown-документации: относительные ссылки на `.md`, которые не разрешаются,
/// и `%20` в путях (URL-кодирование, попавшее в имена файлов).
/// </summary>
internal sealed partial class MarkdownTools(ILogger<MarkdownTools> logger)
{
  static readonly string[] IgnoredDirs = [".git", "bin", "obj", "node_modules", "TestResults"];
  static readonly string[] Archive = ["Issues/Done", "Issues/Backlog", "Issues/Declined", "Issues/Delayed", "RnD/", "Temp/"];

  /// <summary>Проверить документацию: 0 — чисто, 1 — есть находки. changed — только эти файлы.</summary>
  public int Check(string root, bool includeArchive, IReadOnlySet<string>? changed = null)
  {
    var issues = 0;
    foreach (var relative in Collect(root, includeArchive))
    {
      if (changed is not null && !changed.Contains(Full(root, relative)))
        continue;

      var text = Read(root, relative);
      foreach (var target in LinkTargets(text))
      {
        var path = target.Split('#')[0].Trim().Trim('<', '>');
        if (!path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || path.StartsWith("http", StringComparison.OrdinalIgnoreCase))
          continue;
        if (File.Exists(Resolve(root, relative, path)))
          continue;
        issues++;
        logger.LogWarning("битая ссылка: {File} -> {Target}", relative, target);
      }

      foreach (var fragment in Percent20Fragments(text))
      {
        issues++;
        logger.LogWarning("%20 в пути: {File} -> {Fragment}", relative, fragment);
      }
    }

    logger.LogInformation(issues == 0 ? "Проблем нет." : "Находок: {Count}.", issues);
    return issues == 0 ? 0 : 1;
  }

  /// <summary>Раскодировать `%20` в путях (настоящие URL не трогаем).</summary>
  public int Fix(string root, bool includeArchive)
  {
    var changed = 0;
    foreach (var relative in Collect(root, includeArchive))
    {
      var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
      var (text, hasBom) = Utf8TextFile.Read(path);
      var updated = Decode(text);
      if (updated == text)
        continue;
      Utf8TextFile.Write(path, updated, hasBom);
      changed++;
      logger.LogInformation("починено: {File}", relative);
    }

    logger.LogInformation("Файлов изменено: {Count}.", changed);
    return 0;
  }

  IReadOnlyList<string> Collect(string root, bool includeArchive)
  {
    var result = new List<string>();
    foreach (var file in Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories))
    {
      var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
      if (relative.Split('/').Any(segment => IgnoredDirs.Contains(segment)))
        continue;
      if (!includeArchive && Archive.Any(prefix => relative.StartsWith(prefix, StringComparison.Ordinal)))
        continue;
      result.Add(relative);
    }

    result.Sort(StringComparer.Ordinal);
    return result;
  }

  static string Read(string root, string relative) =>
    Utf8TextFile.Read(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar))).Text;

  static string Full(string root, string relative) =>
    Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));

  static string Resolve(string root, string relative, string target)
  {
    var directory = Path.GetDirectoryName(relative) ?? "";
    return Path.GetFullPath(Path.Combine(root, directory, target.Replace('/', Path.DirectorySeparatorChar)));
  }

  /// <summary>Цели markdown-ссылок `](…)`; скобки внутри пути учитываются.</summary>
  static IEnumerable<string> LinkTargets(string text)
  {
    for (var i = 0; i + 1 < text.Length; i++)
    {
      if (text[i] != ']' || text[i + 1] != '(')
        continue;

      var depth = 0;
      var j = i + 2;
      for (; j < text.Length; j++)
      {
        if (text[j] == '(')
          depth++;
        else if (text[j] == ')')
        {
          if (depth == 0)
            break;
          depth--;
        }
      }

      if (j < text.Length)
        yield return text[(i + 2)..j];
      i = j;
    }
  }

  /// <summary>Слова-пути с `%20` вне настоящих URL (в URL это кодирование, в прозе — упоминание).</summary>
  static IEnumerable<string> Percent20Fragments(string text)
  {
    var last = 0;
    foreach (Match match in Url().Matches(text))
    {
      foreach (var fragment in Fragments(text[last..match.Index]))
        yield return fragment;
      last = match.Index + match.Value.Length;
    }

    foreach (var fragment in Fragments(text[last..]))
      yield return fragment;

    static IEnumerable<string> Fragments(string segment)
    {
      foreach (Match match in Percent20Word().Matches(segment))
      {
        if (IsPathWord(match.Value))
          yield return match.Value;
      }
    }
  }

  static string Decode(string text)
  {
    var result = new StringBuilder();
    var last = 0;
    foreach (Match match in Url().Matches(text))
    {
      result.Append(DecodeSegment(text[last..match.Index]));
      result.Append(match.Value);
      last = match.Index + match.Value.Length;
    }

    result.Append(DecodeSegment(text[last..]));
    return result.ToString();
  }

  /// <summary>`%20` → пробел только внутри слов-путей: в прозе `%20` — упоминание, его не трогаем.</summary>
  static string DecodeSegment(string segment) =>
    Percent20Word().Replace(segment, match => IsPathWord(match.Value)
      ? match.Value.Replace("%20", " ", StringComparison.Ordinal)
      : match.Value);

  /// <summary>Слово-путь: с разделителем каталогов или с расширением `.md` (иначе это упоминание в прозе).</summary>
  static bool IsPathWord(string word) =>
    word.Contains('/') || word.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

  [GeneratedRegex(@"https?://[^\s`)\]]+")]
  private static partial Regex Url();

  [GeneratedRegex(@"[^\s`()\[\]<>]*%20[^\s`()\[\]<>]*")]
  private static partial Regex Percent20Word();
}

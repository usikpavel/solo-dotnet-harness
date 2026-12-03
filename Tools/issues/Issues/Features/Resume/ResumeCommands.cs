using System.Text.Encodings.Web;
using System.Text.Json;
using Issues.Core.Features.Locate;
using Issues.Features.Index;
using Tools.Common.Text;

namespace Issues.Features.Resume;

/// <summary>
/// Команда `resume`: паспорт задачи без текста задачи. Коды возврата: 0 — паспорт, 1 — неверный вход,
/// 2 — задачи нет ни в одном дереве.
/// </summary>
public static class ResumeCommands
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static int Print(string repoRoot, string number, bool json, bool full)
    {
        IssueId id;
        try
        {
            id = IssueId.Parse(number);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"issues: {ex.Message}");
            return 1;
        }

        IssueIndex index;
        try
        {
            index = IssueIndexBuilder.Build(repoRoot);
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"issues: {ex.Message}");
            return 1;
        }

        var passport = TaskPassportBuilder.Build(index, id, full);
        if (passport is null)
        {
            Console.Error.WriteLine($"issues: задача {id.Normalized} не найдена ни в одном дереве");
            return 2;
        }

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(passport, JsonOptions));
            return 0;
        }

        ConsoleOutput.Write(ConsoleOutput.Lines(Lines(passport)));

        return 0;
    }

    private static IEnumerable<string> Lines(TaskPassport passport)
    {
        yield return $"{passport.Id} · {passport.Category} — {ShortTitle(passport)}";
        yield return $"дерево: {passport.Tree ?? "—"} · ветка: {passport.Branch ?? "не создана"} · "
            + $"{AheadBehind(passport)} · правки Issues/: {(passport.HasDirtyIssueFiles ? "да" : "нет")}";
        yield return $"вхождения: {Join(passport.Occurrences.Select(item => $"{item.Queue} ({item.TreeId})"))}";
        yield return $"подзадачи: {Join(passport.Subtasks.Select(item => $"{item.Id} ({item.Queue})"))} · "
            + $"материалов: {passport.Materials.Count}";
        yield return "коммиты:";

        if (passport.Commits.Count == 0)
        {
            yield return "  —";
        }
        else
        {
            foreach (var commit in passport.Commits)
            {
                yield return $"  {commit.Hash} {commit.Subject}";
            }
        }

        yield return $"счётчик: {passport.Counter} · предупреждений по задаче: {passport.Warnings.Count}";

        if (passport.DiffStat is { Count: > 0 } diffStat)
        {
            yield return "diff:";
            foreach (var line in diffStat)
            {
                yield return $"  {line}";
            }
        }

        yield return $"файл: {passport.Path}";
    }

    private static string AheadBehind(TaskPassport passport)
        => passport.Ahead is null
            ? "к dev: —"
            : $"+{passport.Ahead}/−{passport.Behind} к dev";

    private static string Join(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count == 0 ? "—" : string.Join(", ", list);
    }

    /// <summary>Название без номера и категории: `191.2. Infra — паспорт` → `паспорт`.</summary>
    private static string ShortTitle(TaskPassport passport)
    {
        var title = passport.Title;
        var prefix = $"{passport.Id}.";
        if (title.StartsWith(prefix, StringComparison.Ordinal))
        {
            title = title[prefix.Length..].TrimStart();
        }

        var dash = title.IndexOf(" — ", StringComparison.Ordinal);
        if (dash < 0)
        {
            dash = title.IndexOf(" - ", StringComparison.Ordinal);
        }

        return dash < 0 ? title : title[(dash + 3)..].Trim();
    }
}

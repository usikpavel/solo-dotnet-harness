using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using Issues.Features.Counter;
using Issues.Features.Index;
using Issues.Features.Move;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

namespace Issues.Features.Mcp;

/// <summary>MCP-инструменты чтения: все деревья сразу, без указания дерева в каждом вызове.</summary>
[McpServerToolType]
public sealed class IssuesTools(IssuesMcpContext context, ILogger<IssuesTools> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [McpServerTool(Name = "issues_trees")]
    [Description("Рабочие деревья задач: путь, ветка, изменённые файлы задач.")]
    public string Trees()
    {
        logger.LogInformation("issues_trees: start");
        var trees = IssueIndexBuilder.Build(context.RepoRoot).Trees;
        logger.LogInformation("issues_trees: done, trees={Count}", trees.Count);
        return Json(trees);
    }

    [McpServerTool(Name = "issues_list")]
    [Description("Задачи из всех рабочих деревьев одной задачей на номер, с вхождениями (дерево + очередь).")]
    public string List(
        [Description("Идентификатор дерева: default или имя каталога worktree.")] string? tree = null,
        [Description("Очередь: Backlog, In Progress, Review, Done и т. п.")] string? queue = null,
        [Description("Номер задачи или подзадачи; подзадачи возвращаются вместе с задачей.")] string? number = null,
        [Description("Подстрока заголовка или номера.")] string? text = null,
        [Description("Категория: Bug, Feat, Refactor, Arch, Infra, Docs, Test, Research, Report, Other.")] string? category = null)
    {
        logger.LogInformation("issues_list: start, number={Number}", number);
        var index = IssueIndexBuilder.Build(context.RepoRoot);
        logger.LogInformation("issues_list: index built, issues={Count}", index.Issues.Count);
        var issues = IssueQueries.List(index, new IssueListFilter(tree, queue, number, text, category));
        logger.LogInformation("issues_list: done, matched={Count}", issues.Count);
        return Json(issues);
    }

    [McpServerTool(Name = "issues_show")]
    [Description("Прочитать файл задачи. Если номер есть в нескольких деревьях, нужен tree.")]
    public string Show(
        [Description("Номер задачи или подзадачи: 189, 112.3.")] string number,
        [Description("Идентификатор дерева: default или имя каталога worktree.")] string? tree = null)
    {
        logger.LogInformation("issues_show: start, number={Number}, tree={Tree}", number, tree);
        var index = IssueIndexBuilder.Build(context.RepoRoot);
        logger.LogInformation("issues_show: index built, issues={Count}", index.Issues.Count);
        var result = IssueQueries.Show(index, number, tree);
        logger.LogInformation("issues_show: done, hasContent={HasContent}", result.Content is not null);
        return Json(result);
    }

    [McpServerTool(Name = "issues_check")]
    [Description("Проблемы индекса: дубль номера в одной очереди, номер больше счётчика, расхождение очередей.")]
    public string Check()
    {
        logger.LogInformation("issues_check: start");
        var index = IssueIndexBuilder.Build(context.RepoRoot);
        logger.LogInformation("issues_check: done, warnings={Count}", index.Warnings.Count);
        return Json(new IssueCheckResult(index.Counter, index.MaxNumber, index.Warnings));
    }

    [McpServerTool(Name = "issues_counter")]
    [Description(
        "Счётчик номеров задач: get — текущий, максимум и следующий номер; reserve — атомарно выдать следующий "
        + "номер (запись и коммит COUNTER.md в dev); sync — поднять счётчик до максимума номеров по всем деревьям.")]
    public string Counter(
        [Description("Действие: get, reserve или sync.")] string action = "get")
    {
        logger.LogInformation("issues_counter: start, action={Action}", action);
        try
        {
            switch (action.Trim().ToLowerInvariant())
            {
                case "get":
                    return Json(CounterReserver.State(context.RepoRoot));
                case "reserve":
                    return Json(CounterReserver.Reserve(context.RepoRoot));
                case "sync":
                    return Json(CounterReserver.Sync(context.RepoRoot));
                default:
                    return Json(new CounterError($"неизвестное действие «{action}»: ожидается get, reserve или sync"));
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            logger.LogWarning("issues_counter: {Message}", ex.Message);
            return Json(new CounterError(ex.Message));
        }
    }

    [McpServerTool(Name = "issues_move")]
    [Description(
        "Перенести файл задачи в другую очередь одного дерева: git mv и один коммит. Нужны tree и to; "
        + "expectedHash обязателен для изменённого файла (несовпадение — отказ 409), force снимает проверку.")]
    public string Move(
        [Description("Номер задачи или подзадачи: 189, 112.3.")] string number,
        [Description("Идентификатор дерева: default или имя каталога worktree.")] string tree,
        [Description("Целевая очередь: Backlog, In Progress, Review, Done и т. п.")] string to,
        [Description("Хеш содержимого файла, который видел вызывающий (sha256, hex); для чистого файла не нужен.")]
        string? expectedHash = null,
        [Description("Коммитить перемещение (по умолчанию true).")] bool commit = true,
        [Description("Перенести изменённый файл без проверки хеша.")] bool force = false)
    {
        logger.LogInformation("issues_move: start, number={Number}, tree={Tree}, to={To}", number, tree, to);
        try
        {
            return Json(IssueMover.Move(
                context.RepoRoot,
                new MoveRequest(number, tree, to, expectedHash, commit, force)));
        }
        catch (IssueMoveException ex)
        {
            logger.LogWarning("issues_move: {Message}", ex.Message);
            return Json(new MoveFailure(ex.Message, ex.Variants));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("issues_move: {Message}", ex.Message);
            return Json(new MoveFailure(ex.Message, []));
        }
    }

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);
}

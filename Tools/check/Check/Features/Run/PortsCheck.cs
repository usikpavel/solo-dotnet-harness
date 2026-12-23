using System.Text.Json;
using Tools.Common.Repo;

namespace Check.Features.Run;

/// <summary>
/// Проверка портов: источник истины — поле `ports` в `.solodotnetharness/harness.json`; `.comate/mcp.json` и
/// `.vscode/tasks.json` должны с ним совпадать. Ловит расхождение до запуска сервисов.
/// </summary>
public static class PortsCheck
{
    const int MaxReported = 10;
    const int MinPort = 9100;
    const int MaxPort = 9199;

    public static CheckOutcome Run(string repoRoot)
    {
        if (!File.Exists(HarnessSettings.ConfigPath(repoRoot)))
            return new CheckOutcome("ports", true, $"{HarnessSettings.RelativePath} не найден");

        HarnessPorts? ports;
        try
        {
            ports = HarnessSettings.Load(repoRoot).Ports;
        }
        catch (InvalidOperationException exception)
        {
            return new CheckOutcome("ports", true, exception.Message);
        }

        if (ports is null)
            return new CheckOutcome("ports", true, "harness.json: поле ports не задано");

        var problems = new List<string>();
        problems.AddRange(Validate(ports));
        problems.AddRange(McpProblems(repoRoot, ports.SerenaProxy));
        problems.AddRange(TaskProblems(repoRoot, ports));

        if (problems.Count == 0)
            return new CheckOutcome("ports", false, "порты совпадают");

        var shown = problems.Distinct(StringComparer.Ordinal).Take(MaxReported).ToArray();
        var tail = problems.Count > shown.Length ? $"; и ещё {problems.Count - shown.Length}" : string.Empty;
        return new CheckOutcome("ports", true, string.Join("; ", shown) + tail);
    }

    static IEnumerable<string> Validate(HarnessPorts ports)
    {
        foreach (var (name, value) in new[]
                 {
                     ("issuesUi", ports.IssuesUi),
                     ("serenaProxy", ports.SerenaProxy),
                     ("serenaFirst", ports.SerenaFirst),
                 })
        {
            if (value is < MinPort or > MaxPort)
                yield return $"{HarnessSettings.RelativePath}: {name}={value} вне диапазона {MinPort}–{MaxPort}";
        }

        if (ports.IssuesUi == ports.SerenaProxy)
            yield return $"{HarnessSettings.RelativePath}: issuesUi совпадает с serenaProxy";
        if (ports.SerenaFirst != ports.SerenaProxy + 1)
            yield return $"{HarnessSettings.RelativePath}: serenaFirst должен быть {ports.SerenaProxy + 1}";
    }

    static IEnumerable<string> McpProblems(string repoRoot, int proxyPort)
    {
        var path = Path.Combine(repoRoot, ".comate", "mcp.json");
        if (!File.Exists(path))
        {
            yield return "нет .comate/mcp.json";
            yield break;
        }

        JsonDocument? document = null;
        string? jsonProblem = null;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(path));
        }
        catch (JsonException exception)
        {
            jsonProblem = $".comate/mcp.json: некорректный JSON — {exception.Message}";
        }

        if (jsonProblem is not null)
        {
            yield return jsonProblem;
            yield break;
        }

        using (document!)
        {
            var expected = $"http://localhost:{proxyPort}/mcp";
            var expectedLoopback = $"http://127.0.0.1:{proxyPort}/mcp";
            if (!TryGetSerenaUrl(document!.RootElement, out var url))
            {
                yield return ".comate/mcp.json: нет mcpServers.serena.url";
                yield break;
            }

            if (!string.Equals(url, expected, StringComparison.Ordinal)
                && !string.Equals(url, expectedLoopback, StringComparison.Ordinal))
                yield return $".comate/mcp.json: url {url} вместо {expected} или {expectedLoopback}";
        }
    }

    static bool TryGetSerenaUrl(JsonElement root, out string? url)
    {
        url = null;
        if (!root.TryGetProperty("mcpServers", out var servers)
            || !servers.TryGetProperty("serena", out var serena)
            || !serena.TryGetProperty("url", out var value)
            || value.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        url = value.GetString();
        return true;
    }

    static IEnumerable<string> TaskProblems(string repoRoot, HarnessPorts ports)
    {
        var path = Path.Combine(repoRoot, ".vscode", "tasks.json");
        if (!File.Exists(path))
        {
            yield return "нет .vscode/tasks.json";
            yield break;
        }

        JsonDocument? document = null;
        string? jsonProblem = null;
        try
        {
            document = JsonDocument.Parse(File.ReadAllText(path));
        }
        catch (JsonException exception)
        {
            jsonProblem = $".vscode/tasks.json: некорректный JSON — {exception.Message}";
        }

        if (jsonProblem is not null)
        {
            yield return jsonProblem;
            yield break;
        }

        using (document!)
        {
            if (!document!.RootElement.TryGetProperty("tasks", out var tasks)
                || tasks.ValueKind != JsonValueKind.Array)
            {
                yield return ".vscode/tasks.json: нет массива tasks";
                yield break;
            }

            if (!TryFindProxyTask(tasks, ports, out var proxyProblem))
                yield return proxyProblem;

            if (!TryFindUiTask(tasks, ports.IssuesUi, out var uiProblem))
                yield return uiProblem;
        }
    }

    static bool TryFindProxyTask(JsonElement tasks, HarnessPorts ports, out string problem)
    {
        foreach (var task in tasks.EnumerateArray())
        {
            if (!CommandContains(task, "serena-proxy"))
                continue;

            if (!HasOption(task, "--port", ports.SerenaProxy.ToString()))
                return Fail($"serena-proxy: --port {ports.SerenaProxy}", out problem);
            if (!HasOption(task, "--first-port", ports.SerenaFirst.ToString()))
                return Fail($"serena-proxy: --first-port {ports.SerenaFirst}", out problem);

            problem = string.Empty;
            return true;
        }

        return Fail("serena-proxy: задача не найдена", out problem);
    }

    static bool TryFindUiTask(JsonElement tasks, int uiPort, out string problem)
    {
        foreach (var task in tasks.EnumerateArray())
        {
            if (!CommandContains(task, "issues") || !HasArgument(task, "ui"))
                continue;

            if (!HasOption(task, "--port", uiPort.ToString()))
                return Fail($"issues ui: --port {uiPort}", out problem);

            problem = string.Empty;
            return true;
        }

        return Fail("issues ui: задача не найдена", out problem);
    }

    static bool Fail(string message, out string problem)
    {
        problem = $".vscode/tasks.json: {message}";
        return false;
    }

    static bool CommandContains(JsonElement task, string value)
        => task.TryGetProperty("command", out var command)
           && command.ValueKind == JsonValueKind.String
           && command.GetString()?.Contains(value, StringComparison.OrdinalIgnoreCase) == true;

    static bool HasArgument(JsonElement task, string value)
        => Arguments(task).Any(argument => string.Equals(argument, value, StringComparison.OrdinalIgnoreCase));

    static bool HasOption(JsonElement task, string option, string value)
    {
        var arguments = Arguments(task).ToArray();
        for (var index = 0; index < arguments.Length - 1; index++)
        {
            if (string.Equals(arguments[index], option, StringComparison.Ordinal)
                && string.Equals(arguments[index + 1], value, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    static IEnumerable<string> Arguments(JsonElement task)
    {
        if (!task.TryGetProperty("args", out var args) || args.ValueKind != JsonValueKind.Array)
            yield break;

        foreach (var argument in args.EnumerateArray())
        {
            if (argument.ValueKind == JsonValueKind.String)
                yield return argument.GetString() ?? string.Empty;
        }
    }
}

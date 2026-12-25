using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HarnessUpdate.Features.Update;

/// <summary>Настраивает звук завершения ответа по полю sound: хук Comate или правило в AGENTS.md.</summary>
public static class SoundSetup
{
    public const string HookRelativePath = ".comate/hooks.json";
    public const string AgentsRelativePath = "AGENTS.md";
    public const string ExampleRelativePath = "Tools/play-done/hooks.example.json";

    public const string OldAgentsLine = "- Звук завершения — `play-done` последним действием.";
    public const string NewAgentsLine = "- Звук завершения — по полю `sound` в `.solodotnetharness/harness.json`: `hook` — Stop-хук Comate, `agent` — агент вызывает `play-done` последним действием, `off` — выключен. Подробности — `Tools/play-done/README.md`.";

    static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = false };
    static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
    static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static IReadOnlyList<SoundAction> Plan(string sourceRoot, string projectRoot, ProjectConfig config)
    {
        var actions = new List<SoundAction>();
        if (config.ExcludeRules.Contains("play-done-sound.mdr")
            || config.ExcludeRules.Contains("play-done-sound"))
        {
            return actions;
        }

        var mode = HarnessConfig.Load(projectRoot).Sound;
        if (mode is null)
        {
            actions.Add(new SoundAction(
                SoundActionKind.FollowUp,
                ".solodotnetharness/harness.json",
                "звук завершения не настроен: спросите пользователя (hook/agent/off) и запишите sound в .solodotnetharness/harness.json; см. onboarding.md, «Звук завершения ответа»"));
            return actions;
        }

        var hookState = ReadHookState(Path.Combine(projectRoot, Planner.ToSystem(HookRelativePath)));

        if (mode == SoundMode.Hook)
        {
            var example = ReadExample(sourceRoot);
            if (example is null)
            {
                actions.Add(new SoundAction(
                    SoundActionKind.FollowUp,
                    HookRelativePath,
                    "нет Tools/play-done/hooks.example.json в снимке — добавьте Stop-хук play-done вручную"));
            }
            else if (hookState == HookState.Invalid)
            {
                actions.Add(new SoundAction(
                    SoundActionKind.FollowUp,
                    HookRelativePath,
                    "не удалось разобрать .comate/hooks.json — добавьте Stop-хук play-done вручную (Tools/play-done/hooks.example.json)"));
            }
            else if (hookState != HookState.PresentWithHook)
            {
                actions.Add(new SoundAction(SoundActionKind.InstallHook, HookRelativePath));
            }

            var agentsPath = Path.Combine(projectRoot, Planner.ToSystem(AgentsRelativePath));
            if (!File.Exists(agentsPath))
            {
                actions.Add(new SoundAction(
                    SoundActionKind.FollowUp,
                    AgentsRelativePath,
                    "нет AGENTS.md — добавьте строку про sound вручную"));
            }
            else
            {
                var text = File.ReadAllText(agentsPath);
                if (text.Contains(OldAgentsLine))
                {
                    actions.Add(new SoundAction(SoundActionKind.UpdateAgents, AgentsRelativePath));
                }
                else if (!text.Contains("sound") || !text.Contains(".solodotnetharness/harness.json"))
                {
                    actions.Add(new SoundAction(
                        SoundActionKind.FollowUp,
                        AgentsRelativePath,
                        "в AGENTS.md нет строки про sound — поправьте правило звука вручную"));
                }
            }
        }
        else
        {
            if (hookState == HookState.PresentWithHook)
                actions.Add(new SoundAction(SoundActionKind.RemoveHook, HookRelativePath));
            if (hookState == HookState.Invalid)
            {
                actions.Add(new SoundAction(
                    SoundActionKind.FollowUp,
                    HookRelativePath,
                    "не удалось разобрать .comate/hooks.json — проверьте Stop-хук play-done вручную"));
            }
        }

        return actions;
    }

    public static void Apply(string sourceRoot, string projectRoot, IReadOnlyList<SoundAction> actions)
    {
        foreach (var action in actions)
        {
            switch (action.Kind)
            {
                case SoundActionKind.InstallHook:
                    InstallHook(sourceRoot, projectRoot);
                    break;
                case SoundActionKind.RemoveHook:
                    RemoveHook(projectRoot);
                    break;
                case SoundActionKind.UpdateAgents:
                    UpdateAgents(projectRoot);
                    break;
            }
        }
    }

    static JsonObject? ReadExample(string sourceRoot)
    {
        var path = Path.Combine(sourceRoot, Planner.ToSystem(ExampleRelativePath));
        if (!File.Exists(path))
            return null;
        try
        {
            return JsonNode.Parse(File.ReadAllText(path), NodeOptions, DocumentOptions) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static HookState ReadHookState(string path)
    {
        if (!File.Exists(path))
            return HookState.Missing;
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(path), NodeOptions, DocumentOptions) as JsonObject;
            if (root is null)
                return HookState.Invalid;
            if (!root.TryGetPropertyValue("hooks", out var hooksNode))
                return HookState.PresentWithoutHook;
            if (hooksNode is not JsonObject hooks)
                return HookState.Invalid;
            if (!hooks.TryGetPropertyValue("Stop", out var stopNode))
                return HookState.PresentWithoutHook;
            if (stopNode is not JsonArray stop)
                return HookState.Invalid;
            return HasPlayDoneHook(stop) ? HookState.PresentWithHook : HookState.PresentWithoutHook;
        }
        catch (JsonException)
        {
            return HookState.Invalid;
        }
    }

    static bool HasPlayDoneHook(JsonArray stop)
    {
        foreach (var entry in stop)
        {
            if (entry is not JsonObject entryObject || entryObject["hooks"] is not JsonArray hooks)
                continue;
            foreach (var hook in hooks)
            {
                if (IsPlayDoneHook(hook))
                    return true;
            }
        }
        return false;
    }

    static bool IsPlayDoneHook(JsonNode? node)
    {
        if (node is not JsonObject hook)
            return false;
        if (hook["command"] is not JsonValue value || !value.TryGetValue<string>(out var command))
            return false;
        return command.Contains("play-done", StringComparison.OrdinalIgnoreCase)
            && command.Contains("--hook", StringComparison.OrdinalIgnoreCase);
    }

    static void InstallHook(string sourceRoot, string projectRoot)
    {
        var example = ReadExample(sourceRoot);
        if (example is null)
            return;

        var targetPath = Path.Combine(projectRoot, Planner.ToSystem(HookRelativePath));
        JsonObject target;
        if (File.Exists(targetPath))
        {
            target = JsonNode.Parse(File.ReadAllText(targetPath), NodeOptions, DocumentOptions) as JsonObject ?? new JsonObject();
        }
        else
        {
            target = new JsonObject();
        }

        MergeHooks(target, example);
        WriteJson(targetPath, target);
    }

    static void MergeHooks(JsonObject target, JsonObject example)
    {
        if (target["hooks"] is not JsonObject targetHooks)
        {
            targetHooks = new JsonObject();
            target["hooks"] = targetHooks;
        }
        if (example["hooks"] is not JsonObject exampleHooks)
            return;

        foreach (var (eventName, eventValue) in exampleHooks)
        {
            if (eventValue is not JsonArray exampleEntries)
                continue;
            if (targetHooks[eventName] is not JsonArray targetEntries)
            {
                targetEntries = new JsonArray();
                targetHooks[eventName] = targetEntries;
            }
            foreach (var entry in exampleEntries)
                targetEntries.Add(entry?.DeepClone());
        }
    }

    static void RemoveHook(string projectRoot)
    {
        var path = Path.Combine(projectRoot, Planner.ToSystem(HookRelativePath));
        if (!File.Exists(path))
            return;
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(File.ReadAllText(path), NodeOptions, DocumentOptions) as JsonObject;
        }
        catch (JsonException)
        {
            return;
        }
        if (root?["hooks"] is not JsonObject hooks || hooks["Stop"] is not JsonArray stop)
            return;

        var removed = false;
        for (var i = stop.Count - 1; i >= 0; i--)
        {
            if (stop[i] is not JsonObject entry || entry["hooks"] is not JsonArray inner)
                continue;
            for (var j = inner.Count - 1; j >= 0; j--)
            {
                if (!IsPlayDoneHook(inner[j]))
                    continue;
                inner.RemoveAt(j);
                removed = true;
            }
            if (inner.Count == 0)
                stop.RemoveAt(i);
        }

        if (!removed)
            return;
        if (stop.Count == 0)
            hooks.Remove("Stop");
        if (hooks.Count == 0)
            root.Remove("hooks");
        WriteJson(path, root);
    }

    static void UpdateAgents(string projectRoot)
    {
        var path = Path.Combine(projectRoot, Planner.ToSystem(AgentsRelativePath));
        if (!File.Exists(path))
            return;
        var text = File.ReadAllText(path);
        if (!text.Contains(OldAgentsLine))
            return;
        File.WriteAllText(path, text.Replace(OldAgentsLine, NewAgentsLine), new UTF8Encoding(false));
    }

    static void WriteJson(string path, JsonNode node)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = node.ToJsonString(WriteOptions)
            .Replace("\r\n", "\n")
            .Replace("\n", Environment.NewLine)
            + Environment.NewLine;
        File.WriteAllText(path, json, new UTF8Encoding(false));
    }

    enum HookState
    {
        Missing,
        Invalid,
        PresentWithHook,
        PresentWithoutHook,
    }
}

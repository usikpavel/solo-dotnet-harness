using System.CommandLine;
using System.Text.Json;
using HarnessUpdate.Features.Update;

var sourceOption = new Option<string>("--source")
{
    Description = "Каталог или zip-архив снимка харнесса: публичный экспорт или рабочее дерево.",
    Required = true,
};
var projectOption = new Option<string?>("--project")
{
    Description = "Корень проекта (по умолчанию — текущий каталог).",
};
var allowDirtyOption = new Option<bool>("--allow-dirty")
{
    Description = "Разрешить грязное дерево git (для отладки).",
};

var root = new RootCommand("harness-update — обновление копии харнесса в проекте");

var plan = new Command("plan", "Показать план без записи.");
plan.Options.Add(sourceOption);
plan.Options.Add(projectOption);
plan.SetAction(parse => Run(
    parse.GetValue(sourceOption)!,
    parse.GetValue(projectOption),
    apply: false,
    allowDirty: false));

var apply = new Command("apply", "Применить план.");
apply.Options.Add(sourceOption);
apply.Options.Add(projectOption);
apply.Options.Add(allowDirtyOption);
apply.SetAction(parse => Run(
    parse.GetValue(sourceOption)!,
    parse.GetValue(projectOption),
    apply: true,
    parse.GetValue(allowDirtyOption)));

root.Subcommands.Add(plan);
root.Subcommands.Add(apply);

var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
try
{
    return await root.Parse(args).InvokeAsync(invocation, CancellationToken.None);
}
catch (Exception exception)
{
    Console.Error.WriteLine($"harness-update: {exception.Message}");
    return 1;
}

static int Run(string source, string? project, bool apply, bool allowDirty)
{
    var projectRoot = Path.GetFullPath(project ?? Directory.GetCurrentDirectory());

    if (!Directory.Exists(projectRoot))
    {
        Console.Error.WriteLine($"harness-update: нет каталога project: {projectRoot}");
        return 1;
    }

    try
    {
        using var snapshot = SourceSnapshot.Open(source);
        var config = ProjectConfig.Load(projectRoot);
        var updatePlan = Planner.Build(snapshot.Root, projectRoot, config);
        Print(updatePlan, snapshot.Origin, projectRoot, apply);

        if (!apply)
            return 0;

        if (!allowDirty)
        {
            var dirty = GitGuard.DirtyPaths(projectRoot);
            if (dirty.Count > 0)
            {
                Console.Error.WriteLine("harness-update: дерево проекта не чистое — закоммитьте правки или используйте --allow-dirty:");
                foreach (var path in dirty.Take(10))
                    Console.Error.WriteLine($"  {path}");
                return 2;
            }
        }

        if (updatePlan.IsEmpty)
        {
            Console.WriteLine("harness-update: изменений нет");
            return 0;
        }

        Applier.Apply(snapshot.Root, snapshot.Origin, projectRoot, updatePlan, config);
        Console.WriteLine("harness-update: применено; проверьте git diff и закоммитьте изменения");
        return 0;
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
    {
        Console.Error.WriteLine($"harness-update: {exception.Message}");
        return 1;
    }
}

static void Print(UpdatePlan plan, string source, string projectRoot, bool apply)
{
    Console.WriteLine($"{(apply ? "apply" : "plan")}: source={source}");
    Console.WriteLine($"project={projectRoot}");
    Console.WriteLine(
        $"components: tools={Count(plan, ComponentKind.Tool)}, skills={Count(plan, ComponentKind.Skill)}, rules={Count(plan, ComponentKind.Rule)}");
    Console.WriteLine($"changes: add={plan.AddCount}, update={plan.UpdateCount}, delete={plan.DeleteCount}");

    foreach (var componentPlan in plan.Components.Where(item => item.Changes.Count > 0))
    {
        Console.WriteLine($"[{Kind(componentPlan.Component.Kind)}] {componentPlan.Component.Name}");
        foreach (var change in componentPlan.Changes.Take(20))
            Console.WriteLine($"  {change.Kind,-6} {change.RelativePath}");
        if (componentPlan.Changes.Count > 20)
            Console.WriteLine($"  ... ещё {componentPlan.Changes.Count - 20}");
    }

    foreach (var action in plan.SoundChanges)
        Console.WriteLine($"[sound] {SoundKind(action.Kind)} {action.RelativePath}");

    foreach (var followUp in plan.FollowUps)
        Console.WriteLine($"agent-followup: {followUp}");

    if (plan.Excluded.Count > 0)
        Console.WriteLine($"excluded: {string.Join(", ", plan.Excluded)}");

    if (plan.MigrationRemovals.Count > 0)
        Console.WriteLine($"migration: {string.Join(", ", plan.MigrationRemovals)}");
}

static int Count(UpdatePlan plan, ComponentKind kind)
    => plan.Components.Count(item => item.Component.Kind == kind);

static string Kind(ComponentKind kind) => kind switch
{
    ComponentKind.Tool => "tool",
    ComponentKind.Skill => "skill",
    ComponentKind.Rule => "rule",
    _ => kind.ToString(),
};

static string SoundKind(SoundActionKind kind) => kind switch
{
    SoundActionKind.InstallHook => "install-hook",
    SoundActionKind.RemoveHook => "remove-hook",
    SoundActionKind.UpdateAgents => "update-agents",
    SoundActionKind.FollowUp => "follow-up",
    _ => kind.ToString(),
};

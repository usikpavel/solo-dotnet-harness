using System.CommandLine;

namespace DotnetBuild.Features.Cli;

/// <summary>
/// Общие опции подкоманд. У каждой есть длинное имя (`--kebab-case`) и прежнее имя PS-версии
/// (`-PascalCase`), чтобы уже написанные в документации команды работали без правки.
/// </summary>
public static class CliOptions
{
    public static readonly string[] Configurations = ["Debug", "Release", "Tests"];

    public static Option<string> Configuration() => new("--configuration", "-c", "-Configuration")
    {
        Description = "Debug (по умолчанию), Release или Tests.",
        DefaultValueFactory = _ => "Debug",
    };

    public static Option<bool> Warnings() => new("--warnings", "-Warnings")
    {
        Description = "Показывать предупреждения, а не только ошибки.",
    };

    public static Option<int> MaxLines(int defaultMaxLines) => new("--max-lines", "-MaxLines")
    {
        Description = $"Сколько строк выводить (по умолчанию {defaultMaxLines}).",
        DefaultValueFactory = _ => defaultMaxLines,
    };

    public static Option<bool> NoRestore() => new("--no-restore", "-NoRestore")
    {
        Description = "Не восстанавливать пакеты.",
    };

    public static Option<bool> NoBuildRefs() => new("--no-buildrefs", "-NoBuildRefs")
    {
        Description = "Собирать только сам проект: ссылки берутся уже собранными (обход COM).",
    };

    public static Option<bool> NoStaleCheck() => new("--no-stale-check", "-NoStaleCheck")
    {
        Description = "Не проверять свежесть зависимостей при --no-buildrefs.",
    };

    public static Option<bool> Force() => new("--force", "-Force")
    {
        Description = "Собрать проект под Tools/ здесь же — разовая диагностика (обычно нужен его run.cmd).",
    };

    /// <summary>Проверка значения конфигурации: `-c Saas` должен падать с понятным текстом, а не молча.</summary>
    public static string ParseConfiguration(string value) =>
        Configurations.Contains(value, StringComparer.OrdinalIgnoreCase)
            ? value
            : throw new InvalidOperationException($"Unknown configuration '{value}': expected Debug, Release or Tests");
}

using System.Text.Json;

namespace Tools.Common.Repo;

/// <summary>
/// Настройки харнесса из `harness.json` в корне репозитория: путь главного solution и порты проекта.
/// По умолчанию solution — `Source Code/Source Code.slnx`. Файла нет — канонический default: так
/// инструменты работают в старых деревьях и тестовых репозиториях; файл есть — он источник истины,
/// пустое поле и битый JSON — ошибка. Порты необязательны: их проверяет `Tools/check`.
/// </summary>
public sealed record HarnessSettings(string Solution, HarnessPorts? Ports = null)
{
    public const string FileName = "harness.json";

    public static string DefaultSolution => Path.Combine("Source Code", "Source Code.slnx");

    public static HarnessSettings Load(string repoRoot)
    {
        var file = Path.Combine(repoRoot, FileName);
        if (!File.Exists(file))
        {
            return new HarnessSettings(DefaultSolution);
        }

        HarnessSettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize<HarnessSettings>(
                File.ReadAllText(file),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"{FileName}: некорректный JSON — {exception.Message}", exception);
        }

        if (settings is null || string.IsNullOrWhiteSpace(settings.Solution))
        {
            throw new InvalidOperationException($"{FileName}: поле solution не задано");
        }

        return settings;
    }

    /// <summary>Абсолютный путь главного solution: относительный — от корня репозитория.</summary>
    public static string SolutionPath(string repoRoot)
    {
        var solution = Load(repoRoot).Solution;
        var resolved = Path.IsPathRooted(solution)
            ? Path.GetFullPath(solution)
            : Path.GetFullPath(Path.Combine(repoRoot, solution));

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repoRoot));
        if (!resolved.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"{FileName}: solution должен быть внутри репозитория — {resolved}");
        }

        return resolved;
    }

    /// <summary>Корень кода — каталог главного solution; solution обязан быть внутри репозитория.</summary>
    public static string SourceRootPath(string repoRoot)
        => Path.GetDirectoryName(SolutionPath(repoRoot))
           ?? throw new InvalidOperationException($"{FileName}: не удалось определить каталог solution");
}

/// <summary>Порты проекта: просмотрщик задач, точка входа прокси и первый порт пула инстансов.</summary>
public sealed record HarnessPorts(int IssuesUi, int SerenaProxy, int SerenaFirst);

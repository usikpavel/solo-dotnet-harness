using System.Text.Json;
using Microsoft.Extensions.Logging;
using Tools.Common.Repo;

namespace Ctx.Features.Context.Cli;

/// <summary>
/// Строит замер постоянного контекста и печатает его текстом или JSON.
/// Код возврата: 0 — успех (при `--check` — ядро в бюджете), 1 — ошибка входа или превышен бюджет.
/// </summary>
public static class ReportCommand
{
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static int Run(
        string? repo,
        long budget,
        double bytesPerToken,
        bool json,
        bool check,
        int maxDuplicates,
        ILogger logger)
    {
        if (bytesPerToken <= 0)
        {
            logger.LogError("--bytes-per-token должен быть больше нуля.");
            return 1;
        }

        var root = repo ?? RepoLocator.FindFromExe();
        if (root is null)
        {
            logger.LogError("Не найден корень репозитория (AGENTS.md). Укажите --repo.");
            return 1;
        }

        var measurement = ContextMeasurementFactory.Measure(root, bytesPerToken, budget, maxDuplicates);

        if (json)
            Console.WriteLine(JsonSerializer.Serialize(ReportDto.From(measurement), JsonOptions));
        else
            ReportWriter.WriteText(Console.Out, measurement);

        if (!check || measurement.WithinBudget)
            return 0;

        logger.LogError(
            "Ядро контекста {Core} Б больше бюджета {Budget} Б.",
            measurement.CoreBytes,
            measurement.BudgetBytes);
        return 1;
    }
}

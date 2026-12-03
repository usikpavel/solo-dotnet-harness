using System.Globalization;

namespace Ctx.Features.Context;

/// <summary>Печать отчёта человеку: таблица источников, бюджет и дубли строк.</summary>
public static class ReportWriter
{
    const int LabelWidth = 34;
    const int FilesWidth = 8;
    const int BytesWidth = 12;
    const int TokensWidth = 11;

    public static void WriteText(TextWriter writer, ContextMeasurement measurement)
    {
        writer.WriteLine("ctx — постоянный контекст агента");
        writer.WriteLine($"repo: {measurement.Repo}");
        writer.WriteLine();

        WriteHeader(writer);
        WriteSource(writer, measurement, measurement.Agents);
        WriteSource(writer, measurement, measurement.Rules);
        WriteSource(writer, measurement, measurement.Skills);
        WriteSource(writer, measurement, measurement.Memory);
        writer.WriteLine();
        WriteRow(writer, "ядро (AGENTS + .mdr)", measurement.Agents.Files + measurement.Rules.Files,
            measurement.CoreBytes, measurement.Tokens(measurement.CoreBytes));
        WriteRow(writer, "всего (ядро + MEMORY.md)", measurement.Agents.Files + measurement.Rules.Files
            + measurement.Memory.Files, measurement.TotalBytes,
            measurement.Tokens(measurement.TotalBytes));
        WriteRow(writer, "по требованию (skills)", measurement.Skills.Files, measurement.OnDemandBytes,
            measurement.Tokens(measurement.OnDemandBytes));
        writer.WriteLine();

        var verdict = measurement.WithinBudget
            ? "в пределах"
            : $"превышен на {measurement.CoreBytes - measurement.BudgetBytes} Б";
        writer.WriteLine(
            $"бюджет ядра {measurement.BudgetBytes} Б: ядро {measurement.CoreBytes} Б — {verdict}");
        writer.WriteLine($"оценка токенов: {measurement.BytesPerToken.ToString("0.##", CultureInfo.InvariantCulture)} Б на токен");

        if (measurement.Duplicates.Total == 0)
        {
            writer.WriteLine("дубли строк: нет");
            return;
        }

        writer.WriteLine($"дубли строк: {measurement.Duplicates.Total}");
        foreach (var duplicate in measurement.Duplicates.Examples)
            writer.WriteLine($"  {string.Join(", ", duplicate.Locations)} — {duplicate.Text}");
    }

    static void WriteSource(TextWriter writer, ContextMeasurement measurement, ContextSource source)
        => WriteRow(writer, source.Label, source.Files, source.Bytes, measurement.Tokens(source.Bytes));

    static void WriteHeader(TextWriter writer)
        => writer.WriteLine(
            $"{Fit("источник", LabelWidth)} {"файлов".PadLeft(FilesWidth)} "
            + $"{"байт".PadLeft(BytesWidth)} {"~токенов".PadLeft(TokensWidth)}");

    static void WriteRow(TextWriter writer, string label, int files, long bytes, int tokens)
        => writer.WriteLine(
            $"{Fit(label, LabelWidth)} {files.ToString(CultureInfo.InvariantCulture).PadLeft(FilesWidth)} "
            + $"{bytes.ToString(CultureInfo.InvariantCulture).PadLeft(BytesWidth)} "
            + $"{tokens.ToString(CultureInfo.InvariantCulture).PadLeft(TokensWidth)}");

    static string Fit(string text, int width)
        => text.Length <= width ? text.PadRight(width) : text[..width];
}

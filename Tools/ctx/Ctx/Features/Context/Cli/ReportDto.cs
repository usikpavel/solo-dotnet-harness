namespace Ctx.Features.Context.Cli;

/// <summary>Источник контекста в машинном формате.</summary>
public sealed record SourceDto(string Label, int Files, long Bytes, int Tokens);

/// <summary>Дубль строки в машинном формате.</summary>
public sealed record DuplicateDto(string Text, IReadOnlyList<string> Locations);

/// <summary>Отчёт в машинном формате: те же числа, что в тексте.</summary>
public sealed record ReportDto(
    string Repo,
    double BytesPerToken,
    long BudgetBytes,
    SourceDto Agents,
    SourceDto Rules,
    SourceDto Skills,
    SourceDto Memory,
    long CoreBytes,
    int CoreTokens,
    long OnDemandBytes,
    int OnDemandTokens,
    long TotalBytes,
    int TotalTokens,
    bool WithinBudget,
    int DuplicateCount,
    IReadOnlyList<DuplicateDto> Duplicates)
{
    public static ReportDto From(ContextMeasurement measurement)
        => new(
            measurement.Repo,
            measurement.BytesPerToken,
            measurement.BudgetBytes,
            ToDto(measurement, measurement.Agents),
            ToDto(measurement, measurement.Rules),
            ToDto(measurement, measurement.Skills),
            ToDto(measurement, measurement.Memory),
            measurement.CoreBytes,
            measurement.Tokens(measurement.CoreBytes),
            measurement.OnDemandBytes,
            measurement.Tokens(measurement.OnDemandBytes),
            measurement.TotalBytes,
            measurement.Tokens(measurement.TotalBytes),
            measurement.WithinBudget,
            measurement.Duplicates.Total,
            measurement.Duplicates.Examples
                .Select(line => new DuplicateDto(line.Text, line.Locations))
                .ToArray());

    static SourceDto ToDto(ContextMeasurement measurement, ContextSource source)
        => new(source.Label, source.Files, source.Bytes, measurement.Tokens(source.Bytes));
}

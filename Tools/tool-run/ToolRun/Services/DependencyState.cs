namespace ToolRun.Services;

/// <summary>Состояние объявленной зависимости: её exe и свежесть проекта.</summary>
internal sealed record DependencyState(ToolProject Project, string? Executable, FreshnessReport? Freshness)
{
  public bool Stale => Freshness?.Stale != false;
}

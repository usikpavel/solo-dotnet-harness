namespace Crosslinks.Features.Check;

/// <summary>Связь «потребитель → зависимость»: оба репозитория публичные.</summary>
public sealed record RepositoryLink(string Consumer, string Dependency);

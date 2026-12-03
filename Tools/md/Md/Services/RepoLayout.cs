namespace Md.Services;

/// <summary>Корень репозитория: ищем вверх по `AGENTS.md`, поэтому инструмент работает из любого каталога.</summary>
internal static class RepoLayout
{
  public static string Resolve(string? requested)
  {
    if (!string.IsNullOrWhiteSpace(requested))
    {
      var full = Path.GetFullPath(requested);
      if (!Directory.Exists(full))
        throw new InvalidOperationException("Каталог не найден: " + full);
      return full;
    }

    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
      if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
        return directory.FullName;
      directory = directory.Parent;
    }

    throw new InvalidOperationException("Не найден корень репозитория (AGENTS.md) выше " + AppContext.BaseDirectory);
  }
}

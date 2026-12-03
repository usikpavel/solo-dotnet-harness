using System.CommandLine;
using Tools.Common.Repo;
using Md.Services;
using Microsoft.Extensions.DependencyInjection;
using Tools.Common.Text;

namespace Md.Cli;

/// <summary>Команды инструмента: `links` — ссылки в markdown.</summary>
internal static class Root
{
  public static System.CommandLine.RootCommand Build(IServiceProvider services)
  {
    var command = new System.CommandLine.RootCommand("md — работа с markdown-документацией: links (ссылки)");
    command.Subcommands.Add(Links(services));
    return command;
  }

  static Command Links(IServiceProvider services)
  {
    var rootOption = new Option<string>("--root")
    {
      Description = "Каталог репозитория (по умолчанию — вверх до AGENTS.md).",
    };
    var archiveOption = new Option<bool>("--archive")
    {
      Description = "Включать архив (Issues/Done, Backlog, Declined, Delayed, RnD, Temp).",
    };
    var logOption = new Option<string>("--log")
    {
      Description = "Писать лог в файл (UTF-8). Обрабатывается при старте, здесь — чтобы разбор аргументов его принимал.",
    };

    var changedOption = new Option<string?>("--changed")
    {
      Description = "Проверять только файлы, изменённые относительно базы (например, dev).",
    };

    var check = new Command("check", "Найти битые относительные ссылки на .md и %20 в путях");
    check.Options.Add(rootOption);
    check.Options.Add(archiveOption);
    check.Options.Add(changedOption);
    check.Options.Add(logOption);
    check.SetAction(parse =>
    {
      var root = RepoLayout.Resolve(parse.GetValue(rootOption));
      try
      {
        var changed = parse.GetValue(changedOption) is { } baseBranch
          ? GitChanges.ChangedFilesAsync(root, baseBranch, CancellationToken.None).GetAwaiter().GetResult()
            .ToHashSet(StringComparer.OrdinalIgnoreCase)
          : null;

        return services.GetRequiredService<MarkdownTools>().Check(root, parse.GetValue(archiveOption), changed);
      }
      catch (TextEncodingException exception)
      {
        Console.Error.WriteLine(exception.Message);
        return 1;
      }
    });

    var fix = new Command("fix", "Раскодировать %20 в путях (настоящие URL не трогаем)");
    fix.Options.Add(rootOption);
    fix.Options.Add(archiveOption);
    fix.Options.Add(logOption);
    fix.SetAction(parse =>
    {
      var root = RepoLayout.Resolve(parse.GetValue(rootOption));
      try
      {
        return services.GetRequiredService<MarkdownTools>().Fix(root, parse.GetValue(archiveOption));
      }
      catch (TextEncodingException exception)
      {
        Console.Error.WriteLine(exception.Message);
        return 1;
      }
    });

    var links = new Command("links", "Проверка markdown-документации: относительные ссылки и кодирование путей");
    links.Subcommands.Add(check);
    links.Subcommands.Add(fix);
    return links;
  }
}

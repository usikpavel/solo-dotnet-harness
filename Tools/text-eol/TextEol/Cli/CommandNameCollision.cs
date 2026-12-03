namespace TextEol.Cli;

/// <summary>
/// System.CommandLine считает первый токен именем команды, если имя файла в нём совпадает
/// с именем root-команды: аргумент <c>Tools\text-eol</c> съедается как «команда text-eol»,
/// и позиционный путь теряется («Required argument missing»). Метод возвращает такой токен,
/// чтобы вызывающий взял его как путь.
/// </summary>
public static class CommandNameCollision
{
    public static string? PathTakenAsCommandName(string[] args, string commandName)
        => args.Length > 0 && string.Equals(Path.GetFileName(args[0]), commandName, StringComparison.OrdinalIgnoreCase)
            ? args[0]
            : null;
}

namespace PsUtf8Bom.Cli;

/// <summary>
/// System.CommandLine считает первый токен именем команды, если имя файла в нём совпадает
/// с именем root-команды: аргумент <c>Tools\ps-utf8-bom</c> съедается как «команда ps-utf8-bom»,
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

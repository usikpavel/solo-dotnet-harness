using System.Text;

namespace ConsoleUtf8.Features.Capture.Cli;

/// <summary>
/// Сборка командной строки для `cmd.exe` из аргументов процесса: пробел внутри аргумента не рвёт его.
/// </summary>
internal static class CommandLine
{
    // cmd.exe разбирает строку сам и считает пробел разделителем аргументов вне кавычек.
    static readonly char[] SpecialChars = [' ', '\t', '"', '&', '|', '<', '>', '^', '(', ')'];

    public static string Join(IReadOnlyList<string> arguments)
        => string.Join(' ', arguments.Select(Quote));

    // Правила CommandLineToArgvW: `"` внутри аргумента экранируется, хвостовые `\` удваиваются,
    // иначе закрывающая кавычка вместе с последним слэшем превращается в экранированную кавычку.
    static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny(SpecialChars) < 0)
            return argument;

        var builder = new StringBuilder(argument.Length + 2);
        builder.Append('"');
        var backslashes = 0;
        foreach (var ch in argument)
        {
            if (ch == '\\')
            {
                backslashes++;
                continue;
            }

            if (ch == '"')
            {
                builder.Append('\\', backslashes * 2 + 1);
                builder.Append('"');
            }
            else
            {
                builder.Append('\\', backslashes);
                builder.Append(ch);
            }

            backslashes = 0;
        }

        builder.Append('\\', backslashes * 2);
        builder.Append('"');
        return builder.ToString();
    }
}

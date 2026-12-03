namespace Tools.Common.Text;

/// <summary>
/// Достаёт JSON из вывода инструмента: `run.cmd` через `tool-run` печатает строку сборки перед JSON,
/// поэтому прямой разбор вывода ломается на первом символе. Начало — первый `{`/`[`, за которым идёт
/// структура (кавычка, скобка), конец — по балансу скобок с учётом строк и экранирования.
/// Понимает и компактный однострочный JSON, и отформатированный.
/// </summary>
public static class JsonPayload
{
    public static string? Extract(string output)
    {
        var start = FindStart(output);
        if (start < 0)
            return null;

        var end = FindEnd(output, start);
        return end < 0 ? null : output[start..(end + 1)];
    }

    static int FindStart(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] is not ('{' or '['))
                continue;

            var next = NextNonSpace(text, index + 1);
            if (next < text.Length && text[next] is '"' or '{' or '[' or '}' or ']')
                return index;
        }

        return -1;
    }

    static int FindEnd(string text, int start)
    {
        var depth = 0;
        var inString = false;
        var escaped = false;

        for (var index = start; index < text.Length; index++)
        {
            var symbol = text[index];

            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (symbol == '\\')
                {
                    escaped = true;
                }
                else if (symbol == '"')
                {
                    inString = false;
                }

                continue;
            }

            switch (symbol)
            {
                case '"':
                    inString = true;
                    break;
                case '{' or '[':
                    depth++;
                    break;
                case '}' or ']':
                    depth--;
                    if (depth == 0)
                        return index;
                    break;
            }
        }

        return -1;
    }

    static int NextNonSpace(string text, int index)
    {
        while (index < text.Length && char.IsWhiteSpace(text[index]))
            index++;
        return index;
    }
}

using System.CommandLine;
using ConsoleUtf8.Features.Capture;

namespace ConsoleUtf8.Features.Suspect.Cli;

/// <summary>
/// suspect: ищет в файле строки с признаками порчи кодировки и кладёт их в `.out/suspect.txt`.
/// Профиль ожидаемого текста — `.console-utf8.json` в корне репозитория; файла нет — кириллица.
/// Код возврата: 0 — мусора нет, 1 — есть строки-подозрения или кодировка не ожидалась.
/// </summary>
public static class SuspectCommand
{
    public static int Run(string[] args)
    {
        var fileArgument = new Argument<string>("file") { Description = "Файл для проверки (обычно .out/stdout.txt)." };

        var root = new RootCommand("suspect — найти строки с признаками испорченной кодировки");
        root.Arguments.Add(fileArgument);
        root.SetAction(parse =>
        {
            var input = Path.GetFullPath(parse.GetValue(fileArgument)!);
            var bytes = File.ReadAllBytes(input);
            var encoding = Encodings.Detect(bytes);
            var text = Encodings.ByName(encoding).GetString(bytes);
            var profile = SuspectProfile.Load(OutputPaths.Profile);
            var encodingMismatch = profile.Encoding is { Length: > 0 } expected && !Matches(expected, encoding);

            var suspects = new List<string>();
            var lines = 0;
            foreach (var line in text.Split('\n'))
            {
                lines++;
                if (encodingMismatch || MojibakeDetector.IsSuspect(line, profile))
                    suspects.Add($"{lines}: {line.TrimEnd('\r')}");
            }

            if (encodingMismatch && suspects.Count == 0)
                suspects.Add($"1: encoding={encoding}, expected={profile.Encoding}");

            var path = OutputWriter.WriteText(OutputPaths.Suspect, string.Join(Environment.NewLine, suspects));
            Console.WriteLine($"suspect: profile={profile.Name} enc={encoding} in={input} lines={lines} suspects={suspects.Count} out={path}");

            return suspects.Count > 0 ? 1 : 0;
        });

        var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
        return root.Parse(args).Invoke(invocation);
    }

    static bool Matches(string expected, string detected)
    {
        var normalized = expected.Replace("-", string.Empty).ToLowerInvariant();
        return normalized switch
        {
            "utf8" => detected is "utf8" or "utf8bom",
            "utf16" => detected is "utf16" or "utf16be",
            _ => normalized == detected,
        };
    }
}

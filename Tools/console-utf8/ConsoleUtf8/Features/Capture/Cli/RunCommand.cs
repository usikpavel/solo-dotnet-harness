using System.Text;

namespace ConsoleUtf8.Features.Capture.Cli;

/// <summary>
/// Запуск чужой команды: своим разбором забираем только `--enc` и `@файл`, остальное — её командная строка.
/// </summary>
public static class RunCommand
{
    public static int Execute(string[] args)
    {
        string? encoding = null;
        var start = 0;
        if (args.Length >= 2 && args[0] == "--enc")
        {
            encoding = args[1];
            start = 2;
        }

        var parts = args[start..];
        if (parts.Length == 0)
        {
            Console.WriteLine("error: no command given");
            return 2;
        }

        // `@файл` — готовая командная строка с кавычками и операторами; остальные аргументы собираем
        // заново, иначе пробел внутри аргумента (путь worktree) рвёт его на части.
        var commandLine = parts[0].StartsWith('@')
            ? File.ReadAllText(Path.GetFullPath(parts[0][1..]), Encoding.UTF8).Trim()
            : CommandLine.Join(parts);

        var capture = ProcessCapture.Run(commandLine);
        var outEncoding = encoding ?? Encodings.Detect(capture.StandardOutput);
        var errEncoding = encoding ?? Encodings.Detect(capture.StandardError);
        var stdoutPath = OutputWriter.Write(OutputPaths.Stdout, capture.StandardOutput, outEncoding);
        var stderrPath = OutputWriter.Write(OutputPaths.Stderr, capture.StandardError, errEncoding);

        Console.WriteLine(
            $"run: exit={capture.ExitCode} enc={outEncoding} out={stdoutPath} outbytes={capture.StandardOutput.Length} err={stderrPath} errbytes={capture.StandardError.Length}");

        return capture.ExitCode;
    }
}

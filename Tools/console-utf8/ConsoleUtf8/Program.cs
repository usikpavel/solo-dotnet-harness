using System.Text;
using ConsoleUtf8.Features.Capture;
using ConsoleUtf8.Features.Capture.Cli;
using ConsoleUtf8.Features.Suspect.Cli;

// `decode` и `suspect` — свои команды; всё остальное — чужая командная строка, её нельзя отдавать
// System.CommandLine: он примет `-5`, `--oneline` и прочие чужие ключи за свои и упадёт.
var mode = args.Length > 0 ? args[0] : "help";

try
{
    return mode switch
    {
        "decode" => DecodeCommand.Run(args[1..]),
        "suspect" => SuspectCommand.Run(args[1..]),
        "help" or "--help" or "-h" => Help(),
        _ => RunCommand.Execute(args),
    };
}
catch (Exception exception)
{
    // Текст ошибки может содержать кириллицу — кладём его файлом, в консоль печатаем только ASCII.
    var path = OutputWriter.WriteText(OutputPaths.Stderr, exception.ToString());
    Console.WriteLine($"error: {exception.GetType().Name} see {path}");
    return 2;
}

static int Help()
{
    Console.WriteLine("console-utf8 - captures command output to UTF-8 files (see README.md)");
    Console.WriteLine("usage: run.cmd [--enc <enc>] <command...>");
    Console.WriteLine("       run.cmd @<cmd-file-utf8>");
    Console.WriteLine("       run.cmd decode <file> [enc] [out]");
    Console.WriteLine("       run.cmd suspect <file>");
    return 0;
}

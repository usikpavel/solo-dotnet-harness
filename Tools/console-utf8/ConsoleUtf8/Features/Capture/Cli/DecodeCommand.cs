using System.CommandLine;

namespace ConsoleUtf8.Features.Capture.Cli;

/// <summary>decode: перекодировать файл в UTF-8, чтобы прочитать его встроенным чтением.</summary>
public static class DecodeCommand
{
    public static int Run(string[] args)
    {
        var fileArgument = new Argument<string>("file") { Description = "Файл для перекодирования." };
        var encodingArgument = new Argument<string?>("encoding")
        {
            Description = "Кодировка входа (utf8, utf8bom, cp1251, cp866, cp936, utf16, utf16be); по умолчанию определяется.",
            Arity = ArgumentArity.ZeroOrOne,
        };
        var outputArgument = new Argument<string?>("output")
        {
            Description = "Куда писать UTF-8 (по умолчанию .out/stdout.txt).",
            Arity = ArgumentArity.ZeroOrOne,
        };

        var root = new RootCommand("decode — перекодировать файл в UTF-8");
        root.Arguments.Add(fileArgument);
        root.Arguments.Add(encodingArgument);
        root.Arguments.Add(outputArgument);
        root.SetAction(parse =>
        {
            var input = Path.GetFullPath(parse.GetValue(fileArgument)!);
            var bytes = File.ReadAllBytes(input);
            var encoding = parse.GetValue(encodingArgument) ?? Encodings.Detect(bytes);
            var output = parse.GetValue(outputArgument);
            var path = OutputWriter.Write(output is null ? OutputPaths.Stdout : Path.GetFullPath(output), bytes, encoding);

            Console.WriteLine($"decode: enc={encoding} in={input} bytes={bytes.Length} out={path}");
            return 0;
        });

        var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
        return root.Parse(args).Invoke(invocation);
    }
}

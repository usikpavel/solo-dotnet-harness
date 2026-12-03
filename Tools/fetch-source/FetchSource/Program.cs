using System.CommandLine;
using System.Text;
using FetchSource.Common;
using FetchSource.Features.Fetch;
using Tools.Common.Text;

// Кодировки первоисточников (cp1251, koi8-r, cp866) — кодовые страницы: без провайдера .NET их не знает.
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
ConsoleOutput.Utf8();

var urlsArgument = new Argument<string[]>("url")
{
    Description = "URL первоисточника (можно несколько).",
    Arity = ArgumentArity.OneOrMore,
};
var outOption = new Option<string?>("--out", "-o") { Description = "Файл (для одного URL) или каталог." };
var charsetOption = new Option<string?>("--charset") { Description = "Принудительная кодировка." };
var profileOption = new Option<string?>("--profile")
{
    Description = "Принудительный языковой профиль: cyrillic, japanese, chinese, korean, arabic, hebrew, latin.",
};
var rawOption = new Option<bool>("--raw") { Description = "Сохранить байты (после распаковки, без декодирования)." };
var htmlOption = new Option<bool>("--html") { Description = "Не вырезать HTML: оставить разметку." };
var timeoutOption = new Option<int>("--timeout")
{
    Description = "Таймаут запроса в секундах (по умолчанию 60).",
    DefaultValueFactory = _ => 60,
};

var root = new RootCommand("fetch-source — загрузка первоисточников с корректной кодировкой");
root.Arguments.Add(urlsArgument);
root.Options.Add(outOption);
root.Options.Add(charsetOption);
root.Options.Add(profileOption);
root.Options.Add(rawOption);
root.Options.Add(htmlOption);
root.Options.Add(timeoutOption);
root.SetAction(parse => FetchCommand.Execute(
    OutputPaths.Resolve(),
    parse.GetValue(urlsArgument) ?? [],
    parse.GetValue(outOption),
    parse.GetValue(charsetOption),
    parse.GetValue(profileOption),
    parse.GetValue(rawOption),
    parse.GetValue(htmlOption),
    parse.GetValue(timeoutOption)));

try
{
    var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
    return await root.Parse(args).InvokeAsync(invocation, CancellationToken.None);
}
catch (Exception exception)
{
    Console.WriteLine($"error: {exception.GetType().Name}: {exception.Message}");
    return 1;
}

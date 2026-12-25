using System.CommandLine;
using NAudio.Wave;
using PlayDone.Features.Hook;
using Tools.Common.Text;

ConsoleOutput.Utf8();

var soundArgument = new Argument<FileInfo>("sound")
{
    Description = "Путь к mp3-файлу (обычно Tools/Done.mp3).",
    Arity = ArgumentArity.ZeroOrOne,
};
var hookOption = new Option<bool>("--hook")
{
    Description = "Режим Stop-хука Comate: без ожидания звука и с проверкой Temp/play-done.mute.",
};

var root = new RootCommand("play-done — проиграть звук завершения ответа агента.");
root.Arguments.Add(soundArgument);
root.Options.Add(hookOption);
root.SetAction(parseResult =>
{
    var file = parseResult.GetValue(soundArgument);
    if (parseResult.GetValue(hookOption))
    {
        string? stdin = null;
        if (Console.IsInputRedirected)
        {
            try
            {
                stdin = Console.In.ReadToEnd();
            }
            catch
            {
                // Битый или закрытый stdin не должен ломать Stop-хук.
            }
        }

        return HookMode.Run(file?.FullName, stdin);
    }

    if (file is null || !file.Exists)
    {
        Console.Error.WriteLine($"sound file not found: {file?.FullName ?? "(не задан)"}");
        return 2;
    }

    // Именно Mp3FileReader: AudioFileReader на mp3 уходит в MediaFoundationReader,
    // которому нужен COM, а он в file-based/усечённых окружениях бывает выключен.
    using var reader = new Mp3FileReader(file.FullName);
    using var output = new WaveOutEvent();
    output.Init(reader);
    output.Play();

    while (output.PlaybackState == PlaybackState.Playing)
    {
        Thread.Sleep(50);
    }

    Console.WriteLine($"OK: {file.Name}, {reader.TotalTime.TotalMilliseconds:0} ms");
    return 0;
});

var invocation = new InvocationConfiguration { EnableDefaultExceptionHandler = false };
try
{
    return root.Parse(args).Invoke(invocation);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"play-done: {ex.Message}");
    return 1;
}

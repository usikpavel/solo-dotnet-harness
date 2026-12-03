using System.CommandLine;
using System.Text;
using NAudio.Wave;
using Tools.Common.Text;

    ConsoleOutput.Utf8();

var soundArgument = new Argument<FileInfo>("sound")
{
    Description = "Путь к mp3-файлу (обычно Tools/Done.mp3).",
};

var root = new RootCommand("play-done — проиграть звук завершения ответа агента.");
root.Arguments.Add(soundArgument);
root.SetAction(parseResult =>
{
    var file = parseResult.GetValue(soundArgument);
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

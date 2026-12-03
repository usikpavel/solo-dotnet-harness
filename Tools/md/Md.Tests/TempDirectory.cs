namespace Md.Tests;

/// <summary>Временный каталог теста: удаляется после прогона.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "md-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            //  каталог занят — не повод валить тест
        }
        catch (UnauthorizedAccessException)
        {
            //  то же
        }
    }
}

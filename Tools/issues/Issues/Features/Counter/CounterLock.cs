using System.Security.Cryptography;
using System.Text;

namespace Issues.Features.Counter;

/// <summary>
/// Межпроцессная блокировка счётчика: lock-файл в %TEMP%, ключ — путь основного рабочего дерева.
/// Два агента, резервирующих номер одновременно, проходят критическую секцию по очереди.
/// </summary>
public sealed class CounterLock : IDisposable
{
    private readonly FileStream stream;

    private CounterLock(FileStream stream) => this.stream = stream;

    public static CounterLock Acquire(string key, TimeSpan timeout)
    {
        var name = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.ToLowerInvariant())))[..16];
        var path = Path.Combine(Path.GetTempPath(), $"issues-counter-{name}.lock");
        var deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        while (true)
        {
            try
            {
                return new CounterLock(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
            }
            catch (IOException) when (Environment.TickCount64 < deadline)
            {
                Thread.Sleep(25);
            }
            catch (IOException ex)
            {
                throw new TimeoutException(
                    $"счётчик занят другим процессом дольше {timeout.TotalSeconds:0} с (lock-файл {path})",
                    ex);
            }
        }
    }

    public void Dispose() => stream.Dispose();
}

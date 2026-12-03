using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Tools.Common.Processes;

/// <summary>
/// Контейнер процессов — job object Windows с `KILL_ON_JOB_CLOSE` (задача 204). Применения:
/// контейнер дерева `Local\myl-build-&lt;hash&gt;` — в него вступают сборки; контейнер окна
/// `Local\myl-proxy` — его держат прокси, туда `Tools/dotnet-build` забирает общий компилятор Roslyn;
/// анонимный — в него кладёт себя прокси, чтобы инстансы Serena умирали вместе с ним.
///
/// Почему не «гасить процессы с мёртвым родителем»: такие узлы переиспользует следующая сборка, отличить
/// их от нужных нельзя. Контейнер знает границу сам: закрылся последний дескриптор — умерло всё содержимое.
/// </summary>
public sealed class TreeJob : IDisposable
{
    const int ExtendedLimitInformation = 9;
    const uint KillOnJobClose = 0x2000;

    /// <summary>Право job object: погасить содержимое (`JOB_OBJECT_TERMINATE`).</summary>
    const uint JobObjectTerminate = 0x0008;

    /// <summary>Права job object: положить в него процесс и спросить его состояние.</summary>
    const uint JobObjectAssignProcess = 0x0001;
    const uint JobObjectQuery = 0x0004;

    const uint ProcessTerminate = 0x0001;
    const uint ProcessSetQuota = 0x0100;

    readonly IntPtr _handle;
    readonly string? _name;

    TreeJob(string? root, string? name, IntPtr handle)
    {
        Root = root;
        _name = name;
        _handle = handle;
    }

    /// <summary>Корень дерева; `null` — контейнер окна или анонимный.</summary>
    public string? Root { get; }

    /// <summary>Имя контейнера для сообщений: имя job'а или «анонимный».</summary>
    public string Description => _name ?? "анонимный";

    /// <summary>
    /// Имя контейнера дерева: `Local\myl-build-&lt;16 hex от полного пути&gt;`. `Local` — на сеанс
    /// пользователя, поэтому две сессии (консоль и RDP) друг другу не мешают.
    /// </summary>
    public static string NameFor(string root)
    {
        var normalized = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
        return $"Local\\myl-build-{hash}";
    }

    /// <summary>
    /// Имя контейнера окна: общий для всех прокси пользователя. Компилятор Roslyn тоже общий, поэтому его
    /// контейнер — окно: закрытие дерева не должно гасить компилятор, которым пользуется другая сборка.
    /// </summary>
    public static string WindowName => @"Local\myl-proxy";

    /// <summary>Создать контейнер дерева (или открыть существующий) и держать его, не вступая в него.</summary>
    public static TreeJob? TryHold(string? root, out string? error)
        => Connect(root, root is null ? null : NameFor(root), assignSelf: false, create: true, out error);

    /// <summary>
    /// Вступить в контейнер дерева: текущий процесс и всё, что он запустит, окажутся внутри. Контейнера
    /// нет — создаётся; тогда его содержимое умрёт вместе с этим процессом.
    /// </summary>
    public static TreeJob? TryJoin(string? root, out string? error)
        => Connect(root, root is null ? null : NameFor(root), assignSelf: true, create: true, out error);

    /// <summary>Создать именованный контейнер (или открыть существующий) и держать его.</summary>
    public static TreeJob? TryHoldNamed(string name, out string? error)
        => Connect(null, name, assignSelf: false, create: true, out error);

    /// <summary>Открыть существующий именованный контейнер; `null` без ошибки — контейнера нет.</summary>
    public static TreeJob? TryOpenNamed(string name, out string? error)
        => Connect(null, name, assignSelf: false, create: false, out error);

    /// <summary>
    /// Погасить содержимое контейнера дерева, не закрывая его: так `serena-proxy stop` освобождает узлы
    /// дерева сразу. `true` — контейнер был и содержимое погашено; `false` без ошибки — его нет.
    /// </summary>
    public static bool TryTerminate(string root, out string? error)
    {
        var name = NameFor(root);
        var handle = OpenJobObject(JobObjectTerminate, false, name);
        if (handle == IntPtr.Zero)
        {
            error = null;
            return false;
        }

        try
        {
            if (!TerminateJobObject(handle, 1))
            {
                error = $"контейнер {name} не погашен: {LastError()}";
                return false;
            }

            error = null;
            return true;
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>Перевести уже запущенный процесс в контейнер — нужен диагностике и тестам.</summary>
    public bool TryAssign(int processId, out string? error)
    {
        var process = OpenProcess(ProcessTerminate | ProcessSetQuota, false, processId);
        if (process == IntPtr.Zero)
        {
            error = $"процесс {processId} не открыт: {LastError()}";
            return false;
        }

        try
        {
            if (!AssignProcessToJobObject(_handle, process))
            {
                error = $"процесс {processId} не попал в контейнер {Description}: {LastError()}";
                return false;
            }

            error = null;
            return true;
        }
        finally { CloseHandle(process); }
    }

    /// <summary>
    /// Забрать в контейнер уже запущенные процессы с таким именем (без `.exe`). Нужно для компилятора
    /// Roslyn: он рождается вне контейнера и без этого переживает окно. Возвращает число забранных.
    /// </summary>
    public int Adopt(string processName)
    {
        var adopted = 0;
        foreach (var process in Process.GetProcessesByName(processName))
        {
            using (process)
            {
                if (TryAssign(process.Id, out _)) { adopted++; }
            }
        }

        return adopted;
    }

    public void Dispose() => CloseHandle(_handle);

    static TreeJob? Connect(string? root, string? name, bool assignSelf, bool create, out string? error)
    {
        var description = name ?? "анонимный";
        IntPtr handle;

        if (create)
        {
            // CreateJobObject по существующему имени возвращает дескриптор уже созданного контейнера
            handle = CreateJobObject(IntPtr.Zero, name);
            if (handle == IntPtr.Zero)
            {
                error = $"контейнер {description} не создан: {LastError()}";
                return null;
            }

            var job = new TreeJob(root, name, handle);
            if (!ConfigureKillOnClose(handle, description, out error))
            {
                job.Dispose();
                return null;
            }

            return assignSelf ? Assign(job, description, out error) : job;
        }

        handle = OpenJobObject(JobObjectAssignProcess | JobObjectQuery, false, name!);
        if (handle == IntPtr.Zero)
        {
            var code = Marshal.GetLastWin32Error();
            error = code == ErrorFileNotFound ? null : $"контейнер {description} не открыт: код {code}";
            return null;
        }

        // чужой контейнер не настраиваем: права на это не нужны, а поведение задал владелец
        error = null;
        return new TreeJob(root, name, handle);
    }

    static TreeJob? Assign(TreeJob job, string description, out string? error)
    {
        if (!AssignProcessToJobObject(job._handle, GetCurrentProcess()))
        {
            error = $"процесс не вступил в контейнер {description}: {LastError()}";
            job.Dispose();
            return null;
        }

        error = null;
        return job;
    }

    static bool ConfigureKillOnClose(IntPtr handle, string description, out string? error)
    {
        var limits = new ExtendedLimitInformationStruct
        {
            BasicLimitInformation = new BasicLimitInformation { LimitFlags = KillOnJobClose },
        };

        var size = Marshal.SizeOf<ExtendedLimitInformationStruct>();
        var pointer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(limits, pointer, false);
            if (!SetInformationJobObject(handle, ExtendedLimitInformation, pointer, (uint)size))
            {
                error = $"контейнер {description} не настроен: {LastError()}";
                return false;
            }
        }
        finally { Marshal.FreeHGlobal(pointer); }

        error = null;
        return true;
    }

    static string LastError() => $"код {Marshal.GetLastWin32Error()}";

    /// <summary>`ERROR_FILE_NOT_FOUND`: именованного контейнера нет.</summary>
    const int ErrorFileNotFound = 2;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateJobObject(IntPtr securityAttributes, string? name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr OpenJobObject(uint desiredAccess, bool inheritHandle, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetInformationJobObject(IntPtr job, int informationClass, IntPtr information, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool TerminateJobObject(IntPtr job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint desiredAccess, bool inheritHandle, int processId);

    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    struct BasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedLimitInformationStruct
    {
        public BasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }
}

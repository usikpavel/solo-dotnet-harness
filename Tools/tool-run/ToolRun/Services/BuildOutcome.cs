namespace ToolRun.Services;

/// <summary>Итог сборки: код возврата и признак «файл занят другим процессом» (MSB3026/MSB3027).</summary>
internal sealed record BuildOutcome(int ExitCode, bool LockedFiles);

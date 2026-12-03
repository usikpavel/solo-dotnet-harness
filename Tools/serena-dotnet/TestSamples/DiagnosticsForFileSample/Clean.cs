namespace DiagnosticsForFileSample;

/// <summary>
/// Чистый файл образца: ошибок компиляции у него быть не должно. Битый файл `Broken.cs` тест
/// `GetDiagnosticsForFileTests` создаёт рядом и удаляет после проверки `get_diagnostics_for_file`.
/// </summary>
public static class Clean
{
	public static int Value() => 42;
}

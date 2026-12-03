namespace SerenaProxy;

/// <summary>
/// Ошибка, которую видно агенту в ответе инструмента (а не только в логе).
/// Не sealed намеренно: от неё наследуется <c>SessionLostException</c> (сессия MCP умерла вместе
/// с перезапущенным инстансом) — прокси отличает её от прочих ошибок Serena и переподключается.
/// </summary>
class SerenaException : Exception
{
	public SerenaException(string message) : base(message) { }
}

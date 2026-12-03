namespace Issues.Features.Ui;

/// <summary>
/// Защита мутирующих запросов UI: чужой сайт не должен дёргать `POST /api/open` в открытом браузере.
/// Нужен заголовок `X-Issues-Ui: 1` (кросс-доменный запрос с ним требует preflight) и, если браузер
/// прислал `Origin`, он обязан совпадать с адресом сервера.
/// </summary>
public static class UiGuard
{
    public const string HeaderName = "X-Issues-Ui";
    public const string HeaderValue = "1";

    public static bool IsLocalMutation(string? header, string? origin, int port)
    {
        if (!string.Equals(header, HeaderValue, StringComparison.Ordinal))
        {
            return false;
        }

        if (origin is not { Length: > 0 })
        {
            return true; // не браузерный запрос: заголовок уже доказательство
        }

        return string.Equals(origin, $"http://127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase)
            || string.Equals(origin, $"http://localhost:{port}", StringComparison.OrdinalIgnoreCase);
    }
}

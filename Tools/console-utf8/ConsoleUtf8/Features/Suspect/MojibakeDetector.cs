namespace ConsoleUtf8.Features.Suspect;

/// <summary>
/// Признаки испорченного текста. UTF-8, прочитанный как GBK, даёт иероглифы («袩褉懈胁械褌»), а как CP866 —
/// символы рисования рамок («╨╕╨╜»); вместо непоправимого байта декодер ставит U+FFFD. Ожидаемые символы
/// задаёт профиль: всё вне его диапазонов — подозрение; `U+FFFD`, рамки CP866 и C1-контролы — всегда порча.
/// </summary>
public static class MojibakeDetector
{
    public static bool IsSuspect(string line) => IsSuspect(line, SuspectProfile.Default);

    public static bool IsSuspect(string line, SuspectProfile profile)
    {
        foreach (var symbol in line)
            if (IsSuspectSymbol(symbol, profile))
                return true;

        return false;
    }

    public static bool IsSuspectSymbol(char symbol) => IsSuspectSymbol(symbol, SuspectProfile.Default);

    public static bool IsSuspectSymbol(char symbol, SuspectProfile profile)
    {
        if (symbol is '\uFFFD'
            or >= '\u2500' and <= '\u257F'
            or >= '\u0080' and <= '\u009F')
            return true;

        if (symbol is '\t' or '\r' or '\n')
            return false;

        if (symbol is >= '\u0020' and <= '\u007E')
            return false;

        return !profile.Ranges.Any(range => range.Contains(symbol));
    }
}

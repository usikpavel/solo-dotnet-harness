using Crosslinks.Features.Check.Dto;

namespace Crosslinks.Features.Check;

/// <summary>Локальная настройка инструмента: абсолютный путь к каталогу клонов публичных репозиториев.</summary>
public sealed record CrosslinksSettings(string ClonesRoot)
{
    public static CrosslinksSettings Load(string path)
    {
        var dto = CrosslinksSettingsDto.Load(path);
        if (string.IsNullOrWhiteSpace(dto.ClonesRoot))
            throw new InvalidOperationException($"{path}: поле clonesRoot не задано");

        var root = dto.ClonesRoot.Trim();
        if (!Path.IsPathRooted(root))
            throw new InvalidOperationException($"{path}: clonesRoot должен быть абсолютным путём: {root}");

        return new CrosslinksSettings(Path.GetFullPath(root));
    }
}

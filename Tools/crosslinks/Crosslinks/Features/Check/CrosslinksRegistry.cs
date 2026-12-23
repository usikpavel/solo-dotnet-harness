using Crosslinks.Features.Check.Dto;

namespace Crosslinks.Features.Check;

/// <summary>Проверенный реестр связей: URL нормализованы, пары ссылаются на известные репозитории.</summary>
public sealed record CrosslinksRegistry(
    string Current,
    IReadOnlyDictionary<string, string> Repositories,
    IReadOnlyList<RepositoryLink> Links)
{
    public static CrosslinksRegistry Load(string path)
    {
        var dto = CrosslinksRegistryDto.Load(path);
        if (string.IsNullOrWhiteSpace(dto.Current))
            throw new InvalidOperationException("реестр связей: не задано поле current");

        var repositories = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, repository) in dto.Repositories)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException("реестр связей: пустое имя репозитория");

            var url = NormalizeUrl(repository.Url);
            ValidateUrl(name, url);
            if (!repositories.TryAdd(name, url))
                throw new InvalidOperationException($"реестр связей: репозиторий {name} описан дважды");
        }

        if (!repositories.ContainsKey(dto.Current))
            throw new InvalidOperationException(
                $"реестр связей: текущий репозиторий {dto.Current} не описан в repositories");

        var links = new List<RepositoryLink>();
        foreach (var link in dto.Links)
        {
            if (!repositories.ContainsKey(link.Consumer))
                throw new InvalidOperationException(
                    $"реестр связей: потребитель {link.Consumer} не описан в repositories");
            if (!repositories.ContainsKey(link.Dependency))
                throw new InvalidOperationException(
                    $"реестр связей: зависимость {link.Dependency} не описана в repositories");
            if (string.Equals(link.Consumer, link.Dependency, StringComparison.Ordinal))
                throw new InvalidOperationException($"реестр связей: связь {link.Consumer} на себя");

            var pair = new RepositoryLink(link.Consumer, link.Dependency);
            if (links.Contains(pair))
                throw new InvalidOperationException(
                    $"реестр связей: пара {link.Consumer} → {link.Dependency} повторяется");
            links.Add(pair);
        }

        if (links.Count == 0)
            throw new InvalidOperationException("реестр связей: нет ни одной пары consumer → dependency");

        return new CrosslinksRegistry(dto.Current, repositories, links);
    }

    public string Url(string repository)
        => Repositories.TryGetValue(repository, out var url)
            ? url
            : throw new InvalidOperationException($"репозиторий не описан в реестре: {repository}");

    static string NormalizeUrl(string url)
        => url.Trim().TrimEnd('/');

    static void ValidateUrl(string name, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.AbsolutePath.TrimEnd('/').EndsWith("/" + name, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"реестр связей: URL репозитория {name} должен быть https-адресом, заканчивающимся на /{name}: {url}");
    }
}

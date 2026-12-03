using System.CommandLine;
using UpdateUpstream;

var rootOption = new Option<string?>("--root")
{
	Description = "Каталог инструмента serena-dotnet с upstream/ и UPSTREAM.md (по умолчанию — из репозитория).",
};
var urlOption = new Option<string>("--url")
{
	Description = "Репозиторий upstream для клонирования.",
	DefaultValueFactory = _ => "https://github.com/d-german/serena-dotnet.git",
};
var refOption = new Option<string?>("--ref", "-Ref")
{
	Description = "Новый ref upstream: коммит, тег или ветка.",
};
var dryRunOption = new Option<bool>("--dry-run", "-DryRun")
{
	Description = "Только собрать и показать дельту, ничего не менять.",
};

var command = new RootCommand("Обновление вендоренного upstream/ из репозитория клона.");
command.Options.Add(rootOption);
command.Options.Add(urlOption);
command.Options.Add(refOption);
command.Options.Add(dryRunOption);
command.SetAction(parseResult => Run(
	parseResult.GetValue(rootOption),
	parseResult.GetValue(urlOption),
	parseResult.GetValue(refOption),
	parseResult.GetValue(dryRunOption)));

return command.Parse(args).Invoke();

static int Run(string? root, string? url, string? gitRef, bool dryRun)
{
	try
	{
		Updater.Run(
			new UpdateOptions(root ?? Updater.DefaultRoot(), url ?? "https://github.com/d-german/serena-dotnet.git", gitRef, dryRun),
			Console.Out);
		return 0;
	}
	catch (UpdateException error)
	{
		Console.Error.WriteLine($"ОШИБКА: {error.Message}");
		return 1;
	}
}

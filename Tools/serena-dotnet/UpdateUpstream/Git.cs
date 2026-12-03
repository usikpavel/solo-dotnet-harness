using System.Diagnostics;

namespace UpdateUpstream;

/// <summary>
/// Тонкая обёртка над `git`: clone, checkout, init, add, commit, diff --cached, apply. Вывод команды
/// возвращается целиком: при ошибке он попадает в сообщение, а не теряется. Все вызовы идут с
/// `-c core.autocrlf=true`: рабочая копия — CRLF, результат не зависит от настроек машины.
/// </summary>
static class Git
{
	public static void Clone(string url, string target, string work) =>
		Check(Run(work, "clone", "--quiet", url, target), "git clone");

	public static void Checkout(string directory, string reference) =>
		Check(Run(directory, "checkout", "--quiet", "--force", reference), $"git checkout {reference}");

	public static void Init(string directory) =>
		Check(Run(directory, "init", "--quiet"), "git init");

	public static void AddAll(string directory) =>
		Check(Run(directory, "add", "-A"), "git add -A");

	public static void Commit(string directory, string message) =>
		Check(Run(directory, "-c", "user.email=update@local", "-c", "user.name=update", "commit", "--quiet", "-m", message),
			"git commit");

	public static void DiffCached(string directory, string deltaPath) =>
		Check(Run(directory, "diff", "--cached", $"--output={deltaPath}"), "git diff --cached");

	public static (int Code, string Output) Apply(string directory, string deltaPath) =>
		Run(directory, "apply", "--whitespace=nowarn", "-p1", deltaPath);

	public static void Check((int Code, string Output) result, string action)
	{
		if (result.Code != 0)
			throw new UpdateException($"{action}: git вернул {result.Code}. {result.Output}");
	}

	static (int Code, string Output) Run(string workingDirectory, params string[] arguments)
	{
		var startInfo = new ProcessStartInfo("git")
		{
			WorkingDirectory = workingDirectory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		startInfo.ArgumentList.Add("-c");
		startInfo.ArgumentList.Add("core.autocrlf=true");
		foreach (var argument in arguments) { startInfo.ArgumentList.Add(argument); }

		using var process = Process.Start(startInfo) ?? throw new UpdateException("не удалось запустить git");
		var outputTask = process.StandardOutput.ReadToEndAsync();
		var errorTask = process.StandardError.ReadToEndAsync();
		process.WaitForExit();

		return (process.ExitCode, (outputTask.Result + errorTask.Result).Trim());
	}
}

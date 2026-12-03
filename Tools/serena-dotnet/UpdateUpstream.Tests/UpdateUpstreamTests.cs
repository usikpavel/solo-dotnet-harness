using System.Diagnostics;
using TUnit.Assertions;
using TUnit.Core;
using UpdateUpstream;

namespace UpdateUpstream.Tests;

/// <summary>
/// Обновление `upstream/` на временных локальных git-репозиториях: дельта применяется, конфликт не
/// меняет наше дерево и сохраняет патч, `--dry-run` ничего не трогает.
/// </summary>
[NotInParallel]
public sealed class UpdateUpstreamTests
{
	[Test]
	public async Task AppliesDeltaAndUpdatesUpstream()
	{
		using var fixture = UpdateUpstreamFixture.Create(conflict: false);
		var output = new StringWriter();

		Updater.Run(new UpdateOptions(fixture.Root, fixture.Source, fixture.NewRef, DryRun: false), output);

		await Assert.That(File.ReadAllText(Path.Combine(fixture.Root, "upstream", "base.txt"))).IsEqualTo("our patch\r\n");
		await Assert.That(File.ReadAllText(Path.Combine(fixture.Root, "upstream", "readme.txt"))).IsEqualTo("new\r\n");
		await Assert.That(Directory.Exists(Path.Combine(fixture.Root, ".tmp-update"))).IsFalse();
		await Assert.That(File.ReadAllText(Path.Combine(fixture.Root, "UPSTREAM.md"))).Contains(fixture.BaseRef);
		await Assert.That(output.ToString()).Contains("OK: дерево обновлено");
	}

	[Test]
	public async Task ConflictLeavesUpstreamUntouched()
	{
		using var fixture = UpdateUpstreamFixture.Create(conflict: true);
		var before = File.ReadAllText(Path.Combine(fixture.Root, "upstream", "base.txt"));
		var output = new StringWriter();
		var thrown = false;

		try
		{
			Updater.Run(new UpdateOptions(fixture.Root, fixture.Source, fixture.NewRef, DryRun: false), output);
		}
		catch (UpdateException)
		{
			thrown = true;
		}

		await Assert.That(thrown).IsTrue();
		await Assert.That(File.ReadAllText(Path.Combine(fixture.Root, "upstream", "base.txt"))).IsEqualTo(before);
		await Assert.That(File.Exists(Path.Combine(fixture.Root, ".out", "update-conflict.patch"))).IsTrue();
		await Assert.That(Directory.Exists(Path.Combine(fixture.Root, ".tmp-update"))).IsFalse();
	}

	[Test]
	public async Task DryRunShowsDeltaAndLeavesUpstreamUntouched()
	{
		using var fixture = UpdateUpstreamFixture.Create(conflict: false);
		var before = File.ReadAllText(Path.Combine(fixture.Root, "upstream", "base.txt"));
		var output = new StringWriter();

		Updater.Run(new UpdateOptions(fixture.Root, fixture.Source, Ref: null, DryRun: true), output);

		await Assert.That(File.ReadAllText(Path.Combine(fixture.Root, "upstream", "base.txt"))).IsEqualTo(before);
		await Assert.That(output.ToString()).Contains("DryRun");
		await Assert.That(output.ToString()).Contains("дельта:");
		await Assert.That(Directory.Exists(Path.Combine(fixture.Root, ".tmp-update"))).IsFalse();
	}
}

/// <summary>Временные источник upstream и наше дерево; источник — локальный git-репозиторий.</summary>
sealed class UpdateUpstreamFixture : IDisposable
{
	readonly string _temp;

	UpdateUpstreamFixture(string temp, string root, string source, string baseRef, string newRef)
	{
		_temp = temp;
		Root = root;
		Source = source;
		BaseRef = baseRef;
		NewRef = newRef;
	}

	public string Root { get; }
	public string Source { get; }
	public string BaseRef { get; }
	public string NewRef { get; }

	public static UpdateUpstreamFixture Create(bool conflict)
	{
		var temp = Path.Combine(Path.GetTempPath(), $"update-tests-{Guid.NewGuid():N}");
		var source = Path.Combine(temp, "source");
		Directory.CreateDirectory(source);

		Git(source, "init", "--quiet");
		File.WriteAllText(Path.Combine(source, "base.txt"), "base\n");
		File.WriteAllText(Path.Combine(source, "readme.txt"), "base\n");
		Git(source, "add", "-A");
		Git(source, "-c", "user.email=t@t", "-c", "user.name=t", "commit", "--quiet", "-m", "base");
		var baseRef = Git(source, "rev-parse", "HEAD");

		File.WriteAllText(
			Path.Combine(source, conflict ? "base.txt" : "readme.txt"),
			conflict ? "upstream new\n" : "new\n");
		Git(source, "add", "-A");
		Git(source, "-c", "user.email=t@t", "-c", "user.name=t", "commit", "--quiet", "-m", "next");
		var newRef = Git(source, "rev-parse", "HEAD");

		var root = Path.Combine(temp, "root");
		var upstream = Path.Combine(root, "upstream");
		Directory.CreateDirectory(upstream);
		File.WriteAllText(Path.Combine(upstream, "base.txt"), "our patch\n");
		File.WriteAllText(Path.Combine(upstream, "readme.txt"), "base\n");
		File.WriteAllText(Path.Combine(root, "UPSTREAM.md"), $"commit: {baseRef}\n");

		return new UpdateUpstreamFixture(temp, root, source, baseRef, newRef);
	}

	static string Git(string workingDirectory, params string[] arguments)
	{
		var startInfo = new ProcessStartInfo("git")
		{
			WorkingDirectory = workingDirectory,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};
		foreach (var argument in arguments) { startInfo.ArgumentList.Add(argument); }

		using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("не удалось запустить git");
		var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
		process.WaitForExit();

		return process.ExitCode == 0
			? output.Trim()
			: throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {output.Trim()}");
	}

	public void Dispose()
	{
		try
		{
			if (!Directory.Exists(_temp)) { return; }

			foreach (var file in Directory.EnumerateFiles(_temp, "*", SearchOption.AllDirectories))
				File.SetAttributes(file, FileAttributes.Normal);

			Directory.Delete(_temp, true);
		}
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
	}
}

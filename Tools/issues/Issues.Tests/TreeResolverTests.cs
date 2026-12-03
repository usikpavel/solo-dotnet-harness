using Issues.Features.Index;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

// `--tree` принимает и короткое имя, и полный путь: путь печатают `status` и `index`,
// и копировать его проще, чем выводить имя руками.
[NotInParallel]
public sealed class TreeResolverTests
{
    static readonly string Root = Path.Combine(Path.GetTempPath(), "test-project worktrees", "15-example");

    static IssueIndex Index() => new(
        [
            new IndexTree("default", Path.Combine(Path.GetTempPath(), "repo"), "dev", true, []),
            new IndexTree("15-example", Root, "issue/15-example", false, []),
        ],
        [],
        15,
        15,
        "repo",
        Path.Combine(Path.GetTempPath(), "repo"),
        []);

    [Test]
    public async Task Finds_Tree_By_Id()
    {
        var tree = TreeResolver.Find(Index(), "15-example");

        await Assert.That(tree?.Id).IsEqualTo("15-example");
    }

    [Test]
    public async Task Finds_Tree_By_Full_Path()
    {
        var tree = TreeResolver.Find(Index(), Root + Path.DirectorySeparatorChar);

        await Assert.That(tree?.Id).IsEqualTo("15-example");
    }

    [Test]
    public async Task Finds_Tree_By_Quoted_Path()
    {
        var tree = TreeResolver.Find(Index(), $"\"{Root}\"");

        await Assert.That(tree?.Id).IsEqualTo("15-example");
    }

    [Test]
    public async Task Unknown_Tree_Gives_Null_And_Hint_Lists_Ids()
    {
        var index = Index();

        await Assert.That(TreeResolver.Find(index, "no-such-tree")).IsNull();
        await Assert.That(TreeResolver.Hint(index)).Contains("15-example");
        await Assert.That(TreeResolver.Hint(index)).Contains("default");
    }
}

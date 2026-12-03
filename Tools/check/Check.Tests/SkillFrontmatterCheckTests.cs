using Check.Features.Run;
using TUnit.Assertions;
using TUnit.Core;

namespace Check.Tests;

public sealed class SkillFrontmatterCheckTests
{
    [Test]
    public async Task Block_scalar_description_passes()
    {
        var root = Directory.CreateTempSubdirectory("check-skills-").FullName;
        try
        {
            Write(root, "Skills/issues/SKILL.md", Frontmatter("issues", "description: >-\n  Задачи: найти\n"));

            var outcome = SkillFrontmatterCheck.Run(root);

            await Assert.That(outcome.Failed).IsFalse();
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public async Task Colon_with_space_in_inline_description_fails()
    {
        var root = Directory.CreateTempSubdirectory("check-skills-").FullName;
        try
        {
            Write(root, "Skills/issues/SKILL.md", Frontmatter("issues", "description: Задачи: найти\n"));

            var outcome = SkillFrontmatterCheck.Run(root);

            await Assert.That(outcome.Failed).IsTrue();
            await Assert.That(outcome.Detail).Contains(": `");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public async Task Missing_description_fails()
    {
        var root = Directory.CreateTempSubdirectory("check-skills-").FullName;
        try
        {
            Write(root, "Skills/issues/SKILL.md", Frontmatter("issues", string.Empty));

            var outcome = SkillFrontmatterCheck.Run(root);

            await Assert.That(outcome.Failed).IsTrue();
            await Assert.That(outcome.Detail).Contains("нет description");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public async Task Name_must_match_directory()
    {
        var root = Directory.CreateTempSubdirectory("check-skills-").FullName;
        try
        {
            Write(root, "Skills/issues/SKILL.md", Frontmatter("other", "description: >-\n  Задачи\n"));

            var outcome = SkillFrontmatterCheck.Run(root);

            await Assert.That(outcome.Failed).IsTrue();
            await Assert.That(outcome.Detail).Contains("не совпадает");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public async Task Comate_skills_pointer_is_checked_too()
    {
        var root = Directory.CreateTempSubdirectory("check-skills-").FullName;
        try
        {
            Write(root, ".comate/skills/issues/SKILL.md", Frontmatter("issues", "description: >-\n  Задачи\n"));

            var outcome = SkillFrontmatterCheck.Run(root);

            await Assert.That(outcome.Failed).IsFalse();
            await Assert.That(outcome.Detail).Contains("1");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    static string Frontmatter(string name, string description)
        => $"---\nname: {name}\n{description}---\n\n# Skill\n";

    static void Write(string root, string relative, string content)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? root);
        File.WriteAllText(path, content);
    }
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     WorkshopSkillTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Workshop.Tests.Unit
// =============================================

using System.Text.RegularExpressions;

namespace Workshop.Tests.Unit.Agents;

// The orchestrator merges pull requests and moves jobs, so only a person may start it: Claude must never load it on its
// own initiative.
public sealed class WorkshopSkillTests
{
	[Fact]
	public void Frontmatter_WorkshopSkill_RunsOnlyWhenAPersonTypesIt()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), ".claude", "skills", "workshop", "SKILL.md");

		// Act
		Dictionary<string, string> frontmatter = Frontmatter.Read(path);

		// Assert
		frontmatter.Should().Contain("name", "workshop").And.Contain("disable-model-invocation", "true");
		frontmatter.Should().ContainKey("description").And.ContainKey("argument-hint");
	}

	// The person and the reviewers check a job's pull request against its spec, so the template keeps the criteria in it.
	// Articles' release notes are built from its pull requests' Why, What changed and Verification sections.
	[Fact]
	public void Body_OpeningAPullRequest_WritesThePrTemplateWithTheSpecsCriteria()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), ".claude", "skills", "workshop", "SKILL.md");

		// Act
		string skill = File.ReadAllText(path);

		// Assert
		skill.Should().Contain("## Why").And.Contain("## What changed").And.Contain("## Verification")
			.And.Contain("acceptance criterion").And.Contain("Fixes #<n>");
	}

	// pr-automerge.yml merges every pull request that isn't a draft, so an escalated job's must stay one.
	[Fact]
	public void Body_EscalatingAJob_LeavesThePullRequestADraft()
	{
		// Arrange
		string skill = ReadSkill();

		// Act
		string escalate = Between(skill, "3. `escalate`:", "4. `approve`:");

		// Assert
		escalate.Should().Contain("Leave it a draft").And.NotContain("gh pr ready").And.NotContain("ready_for_review");
	}

	// main takes only up-to-date branches, so a busy main can refuse a merge again and again: the loop back must end.
	[Fact]
	public void Body_MergeRefusedAsOutOfDate_BringsTheBranchUpAtMostThreeTimesThenEscalates()
	{
		// Arrange
		string skill = ReadSkill();

		// Act
		string merge = Between(skill, "3. `job.cs merge <n>`.", "4. `MERGED`:");

		// Assert
		merge.Should().Contain("go back to step 7.4.1").And.Contain("at most 3 times")
			.And.Contain("job.cs move <n> escalated --note \"main keeps moving\"");
	}

	// The blog post's wait reads main's tree with git; a wait that ran a script could change a job.
	[Fact]
	public void Body_BackgroundWaits_CallOnlyGhOrReadOnlyGit()
	{
		// Arrange
		string skill = ReadSkill();

		// Act
		string blogWait = Between(skill, "4. `MERGED`:", "If it exits 1");

		// Assert
		skill.Should().Contain("only ever call `gh`, `git fetch` or `git ls-tree`, never a script");
		blogWait.Should().Contain("git ls-tree --name-only origin/main docs/blogs/").And.NotContain("dotnet");
	}

	private static string ReadSkill()
	{
		string text = File.ReadAllText(Path.Combine(RepositoryRoot.Find(), ".claude", "skills", "workshop", "SKILL.md"));
		return Regex.Replace(text, @"\s+", " ");
	}

	// The text from the first <start> to the next <end> after it, so an assertion holds for one step, not the file.
	private static string Between(string text, string start, string end)
	{
		int from = text.IndexOf(start, StringComparison.Ordinal);
		from.Should().BeGreaterThanOrEqualTo(0, $"the skill should have {start}");
		int to = text.IndexOf(end, from, StringComparison.Ordinal);
		to.Should().BeGreaterThan(from, $"the skill should have {end} after {start}");
		return text[from..to];
	}
}

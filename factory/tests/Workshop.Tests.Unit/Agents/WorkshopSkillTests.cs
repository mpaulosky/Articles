// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     WorkshopSkillTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Workshop.Tests.Unit
// =============================================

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
		string path = Path.Combine(RepositoryRoot.Find(), ".claude", "skills", "workshop", "SKILL.md");

		// Act
		string skill = File.ReadAllText(path);

		// Assert
		skill.Should().Contain("Leave\n   it a draft").And.NotContain("gh pr ready");
	}
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     RepositoryConfigTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Workshop
// Project Name :  Workshop.Tests.Repository
// =============================================

using Workshop.Config;
using Workshop.Costs;
using Workshop.Gates;

namespace Workshop.Tests.Repository.Config;

// This repository's own factory/config.json: what it must say here, which another repository running the Workshop
// sets for itself.
public sealed class RepositoryConfigTests
{
	[Fact]
	public void Load_TheRepositorysConfig_IsValid()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.ErrorCode.Should().BeNull();
	}

	[Fact]
	public void Load_TheRepositorysConfig_SendsSignInAndAdminAccessChangesToAPerson()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.HumanPaths.Should().BeEquivalentTo([
			"CONTEXT.md",
			"src/Web/Program.cs",
			"src/Web/Security/**",
			"src/Web/Auth0StartupExtensions.cs",
			"src/Web/Services/Auth0RevalidatingAuthenticationStateProvider.cs",
			"src/Web/Services/Auth0SignInRolesCache.cs",
			"src/Web/Services/Auth0RoleLookups.cs",
			"src/Web/Services/AuthenticationServiceExtensions.cs",
			"src/Web/Components/Features/UserManagement/Auth0/**",
			"src/Web/Components/Features/Articles/Authorization/**",
		]);
	}

	// Raised from 2 to 3 by #516; factory/docs/workshop.md, owned by the Workshop, still records the trial's 2.
	[Fact]
	public void Load_TheRepositorysConfig_AllowsThreeJobsAtOnce()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.Concurrency.Should().Be(3);
	}

	// factory/docs/workshop.md: low-risk test-fix and refactor jobs write their spec on Sonnet, every other job on Opus.
	[Fact]
	public void Load_TheRepositorysConfig_RoutesLowRiskTestFixAndRefactorSpecsToSonnet()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.Routing.Spec.Should().BeEquivalentTo(new SpecRouting(
			"opus",
			[new SpecOverride("test-fix", "low", "sonnet"), new SpecOverride("refactor", "low", "sonnet")]));
	}

	// Articles states no line limit, so the Gate doesn't hold its lines to 120 columns (factory/ADOPTING.md).
	[Fact]
	public void Load_TheRepositorysConfig_TurnsTheLineRuleOff()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.GateRules.Should().Be(new GateSettings(MaxLineWidth: 0));
	}

	// An issue still waiting on triage isn't ready for the Workshop.
	[Fact]
	public void Load_TheRepositorysConfig_SkipsUntriagedIssues()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.Labels.ExcludedLabels.Should().BeEquivalentTo(["needs-triage"]);
	}

	// A pattern that matches no file protects nothing, which a typo or a moved folder would do silently. A pattern that
	// starts with **/ guards files a job might add anywhere, so it needn't match one yet.
	[Fact]
	public void Load_TheRepositorysConfig_EveryProtectedAndHumanPathMatchesAFile()
	{
		// Arrange
		string root = RepositoryRoot.Find();
		string[] files =
		[
			.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
				.Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
				.Where(file => !file.StartsWith(".git/", StringComparison.Ordinal) && !file.Contains("node_modules/", StringComparison.Ordinal)),
		];

		// Act
		WorkshopConfig config = WorkshopConfig.Load(Path.Combine(root, "factory", "config.json")).Value!;

		// Assert
		foreach (string pattern in config.ProtectedPaths.Concat(config.HumanPaths).Where(pattern => !pattern.StartsWith("**/", StringComparison.Ordinal)))
		{
			ProtectedPaths.Touched([pattern], files).Should().NotBeEmpty($"{pattern} should match a file");
		}
	}

	// WorkshopConfig accepts any project and folders ending in /, so a typo or a moved host would only show when
	// shoot.cs starts nothing or shoots no page.
	[Fact]
	public void Load_TheRepositorysConfig_PointsThePreviewAtTheHostAndTheAppsPages()
	{
		// Arrange
		string root = RepositoryRoot.Find();

		// Act
		PreviewSettings? preview = WorkshopConfig.Load(Path.Combine(root, "factory", "config.json")).Value!.Browser.Preview;

		// Assert
		preview.Should().Be(new PreviewSettings("preview/UI.Preview", "src/Web/Components/", "src/Web/Components/Features/"));
		File.Exists(Path.Combine(root, "preview", "UI.Preview", "UI.Preview.csproj")).Should().BeTrue();
		Directory.Exists(Path.Combine(root, "src", "Web", "Components")).Should().BeTrue();
		Directory.Exists(Path.Combine(root, "src", "Web", "Components", "Features")).Should().BeTrue();
	}

	[Fact]
	public void Load_TheRepositorysConfig_HasAPriceForEveryModelTheAgentsUse()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		PriceList prices = PriceList.Load(path).Value!;

		// Assert
		string[] models = ["claude-fable-5-2", "claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5"];
		models.Should().AllSatisfy(model => prices.CostOf(new TokenUsage(model, 1, 1, 1, 1, 1)).Should().BePositive());
	}
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     WorkshopConfigTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Workshop.Tests.Unit
// =============================================

using Workshop.Config;
using Workshop.Gates;

namespace Workshop.Tests.Unit.Config;

public sealed class WorkshopConfigTests : IDisposable
{
	private const string ValidJson = """
		{
			"concurrency": 1,
			"maxBuildRounds": 3,
			"labels": { "queue": "workshop", "inProgress": "workshop:in-progress", "needsInfo": "workshop:needs-info", "needsHuman": "workshop:needs-human" },
			"protectedPaths": [ "factory/**", ".github/**" ],
			"humanPaths": [ "src/UI/Security/**" ],
			"routing": {
				"code": { "low": "haiku", "medium": "sonnet", "high": "sonnet" },
				"security": "opus",
				"ux": "sonnet",
				"ui": "haiku",
				"spec": { "default": "opus", "overrides": [ { "kind": "test-fix", "risk": "low", "model": "sonnet" } ] }
			},
			"browser": { "portBase": 5100, "portStride": 10, "palettes": [ "blue", "rose" ] }
		}
		""";

	private readonly TempDirectory _folder = new();

	public void Dispose()
	{
		_folder.Dispose();
	}

	[Fact]
	public void Load_ValidFile_ReadsEverySetting()
	{
		// Arrange
		string path = Write(ValidJson);

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value.Should().BeEquivalentTo(new WorkshopConfig(
			1,
			3,
			new WorkshopLabels("workshop", "workshop:in-progress", "workshop:needs-info", "workshop:needs-human"),
			["factory/**", ".github/**"],
			["src/UI/Security/**"],
			new ReviewRouting(
				new CodeReviewModels("haiku", "sonnet", "sonnet"),
				"opus",
				"sonnet",
				"haiku",
				new SpecRouting("opus", [new SpecOverride("test-fix", "low", "sonnet")])),
			new BrowserSettings(5100, 10, ["blue", "rose"])));
	}

	[Fact]
	public void Load_NoFile_FailsWithConfigMissing()
	{
		// Arrange
		string path = Path.Combine(_folder.Path, "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.ErrorCode.Should().Be("Config.Missing");
	}

	[Theory]
	[InlineData("\"concurrency\": 1,", "\"concurrency\": 1,,")]
	[InlineData("\"concurrency\": 1,", "\"concurrency\": 0,")]
	[InlineData("\"maxBuildRounds\": 3,", "\"maxBuildRounds\": 0,")]
	[InlineData("\"labels\":", "\"unused\":")]
	[InlineData("\"queue\": \"workshop\"", "\"queue\": \"\"")]
	[InlineData("\"protectedPaths\":", "\"unused2\":")]
	[InlineData("\"humanPaths\":", "\"unused9\":")]
	[InlineData("[ \"src/UI/Security/**\" ]", "[ \" \" ]")]
	[InlineData("\"routing\":", "\"unused3\":")]
	[InlineData("\"code\": {", "\"unused4\": {")]
	[InlineData("\"high\": \"sonnet\"", "\"unused5\": \"sonnet\"")]
	[InlineData("\"security\": \"opus\"", "\"security\": \"gpt\"")]
	[InlineData("\"ui\": \"haiku\"", "\"ui\": \" \"")]
	[InlineData("\"spec\":", "\"unused7\":")]
	[InlineData("\"default\": \"opus\"", "\"default\": \"gpt\"")]
	[InlineData("\"overrides\":", "\"unused8\":")]
	[InlineData("\"kind\": \"test-fix\"", "\"kind\": \"chore\"")]
	[InlineData("\"risk\": \"low\"", "\"risk\": \"none\"")]
	[InlineData("\"model\": \"sonnet\"", "\"model\": \"gpt\"")]
	[InlineData("\"browser\":", "\"unused6\":")]
	[InlineData("\"portBase\": 5100", "\"portBase\": 80")]
	[InlineData("\"portStride\": 10", "\"portStride\": 2")]
	[InlineData("[ \"blue\", \"rose\" ]", "[]")]
	[InlineData("\"rose\" ]", "\"rose; x\" ]")]
	public void Load_InvalidSettings_FailsWithConfigInvalid(string original, string replacement)
	{
		// Arrange
		ValidJson.Should().Contain(original);
		string path = Write(ValidJson.Replace(original, replacement, StringComparison.Ordinal));

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.ErrorCode.Should().Be("Config.Invalid");
	}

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
			"src/Web/Services/Auth0AuthenticationStateProvider.cs",
			"src/Web/Services/AuthenticationServiceExtensions.cs",
			"src/Web/Components/Features/UserManagement/Auth0/**",
			"src/Web/Components/Features/Articles/Authorization/**",
		]);
	}

	// factory/docs/workshop.md records this number as a decision, and the /workshop skill's steps are written for it.
	[Fact]
	public void Load_TheRepositorysConfig_AllowsTwoJobsAtOnce()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.Concurrency.Should().Be(2);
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

	[Fact]
	public void Load_NoGateSettings_KeepsTheLineRuleAndPushesThroughTheHook()
	{
		// Arrange
		string path = Write(ValidJson);

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.GateRules.Should().Be(new GateSettings(MaxLineWidth: 120, PushWithoutHook: false));
	}

	[Fact]
	public void Load_GateSettings_ReadsThem()
	{
		// Arrange
		string path = Write(ValidJson.Replace(
			"\"browser\":", "\"gate\": { \"maxLineWidth\": 0, \"pushWithoutHook\": true },\n\t\"browser\":", StringComparison.Ordinal));

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.GateRules.Should().Be(new GateSettings(MaxLineWidth: 0, PushWithoutHook: true));
	}

	[Fact]
	public void Load_NegativeMaxLineWidth_FailsWithConfigInvalid()
	{
		// Arrange
		string path = Write(ValidJson.Replace(
			"\"browser\":", "\"gate\": { \"maxLineWidth\": -1, \"pushWithoutHook\": false },\n\t\"browser\":", StringComparison.Ordinal));

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.ErrorCode.Should().Be("Config.Invalid");
		outcome.Message.Should().Contain("maxLineWidth");
	}

	[Fact]
	public void Load_NoExclusiveLabels_ExcludesNoIssue()
	{
		// Arrange
		string path = Write(ValidJson);

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.Labels.ExcludedLabels.Should().BeEmpty();
	}

	[Fact]
	public void Load_LabelsWithoutInProgress_NamesInProgressInTheMessage()
	{
		// Arrange
		string path = Write(ValidJson.Replace(
			"\"inProgress\": \"workshop:in-progress\"", "\"inProgress\": \"\"", StringComparison.Ordinal));

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.ErrorCode.Should().Be("Config.Invalid");
		outcome.Message.Should().Contain("inProgress");
	}

	// Articles doesn't hold its lines to 120 columns, and its pre-push hook asks for a /pre-push-review record that a
	// job's own reviewers and approver stand in for (factory/ADOPTING.md).
	[Fact]
	public void Load_TheRepositorysConfig_TurnsTheLineRuleOffAndPushesPastTheHook()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.GateRules.Should().Be(new GateSettings(MaxLineWidth: 0, PushWithoutHook: true));
	}

	// An issue is worked by Sandcastle or by the Workshop, never both, and one still waiting on triage isn't ready.
	[Fact]
	public void Load_TheRepositorysConfig_SkipsSandcastleAndUntriagedIssues()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "factory", "config.json");

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.Labels.ExcludedLabels.Should().BeEquivalentTo(["Sandcastle", "Sandcastle:local", "needs-triage"]);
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

	// The build settings and package files a job could change to run its own code, wherever they sit.
	[Theory]
	[InlineData("Directory.Build.props")]
	[InlineData("Directory.Packages.props")]
	[InlineData(".editorconfig")]
	[InlineData("package.json")]
	[InlineData("pnpm-workspace.yaml")]
	[InlineData("pnpm-lock.yaml")]
	[InlineData("src/Web/package.json")]
	[InlineData("src/Web/pnpm-lock.yaml")]
	[InlineData("src/Web/.npmrc")]
	[InlineData("src/Web/Directory.Build.props")]
	public void Load_TheRepositorysConfig_ProtectsBuildAndPackageSettings(string path)
	{
		// Arrange
		WorkshopConfig config =
			WorkshopConfig.Load(Path.Combine(RepositoryRoot.Find(), "factory", "config.json")).Value!;

		// Act
		IReadOnlyList<string> touched = ProtectedPaths.Touched(config.ProtectedPaths, [path]);

		// Assert
		touched.Should().Equal(path);
	}

	[Theory]
	[InlineData("\"\"")]
	[InlineData("\" \"")]
	[InlineData("null")]
	public void Load_BlankExclusiveLabel_FailsWithConfigInvalid(string label)
	{
		// Arrange
		string path = Write(ValidJson.Replace(
			"\"needsHuman\": \"workshop:needs-human\" }",
			$"\"needsHuman\": \"workshop:needs-human\", \"exclusive\": [\"Sandcastle\", {label}] }}",
			StringComparison.Ordinal));

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.ErrorCode.Should().Be("Config.Invalid");
		outcome.Message.Should().Contain("labels.exclusive");
	}

	// A repository that sets only one of the gate's settings keeps the other's default, not 0 or false.
	[Fact]
	public void Load_GateWithoutMaxLineWidth_KeepsTheDefaultWidth()
	{
		// Arrange
		string path = Write(ValidJson.Replace(
			"\"browser\":", "\"gate\": { \"pushWithoutHook\": true },\n\t\"browser\":", StringComparison.Ordinal));

		// Act
		Outcome<WorkshopConfig> outcome = WorkshopConfig.Load(path);

		// Assert
		outcome.Value!.GateRules.Should().Be(new GateSettings(MaxLineWidth: 120, PushWithoutHook: true));
	}

	private string Write(string json)
	{
		string path = Path.Combine(_folder.Path, "config.json");
		File.WriteAllText(path, json);
		return path;
	}
}

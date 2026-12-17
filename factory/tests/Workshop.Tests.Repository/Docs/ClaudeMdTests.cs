// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     ClaudeMdTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Workshop
// Project Name :  Workshop.Tests.Repository
// =============================================
using System.Text.RegularExpressions;

namespace Workshop.Tests.Repository.Docs;

// The root CLAUDE.md is what a session reads first, so two of its facts are tested: the board's port comes from
// factory/config.json, never a number written here, and the sandbox note names each command that fails inside
// Claude Code's command sandbox.
public sealed partial class ClaudeMdTests
{
	private const string SandboxHeading = "### Claude Code's command sandbox";

	// Any port counts, on any line: dashboard.port in factory/config.json is the one place that names it.
	[Fact]
	public void ClaudeMd_DashboardLine_NamesNoPort()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "CLAUDE.md");

		// Act
		string[] linesNamingAPort = [.. File.ReadAllLines(path).Where(line => LoopbackPort().IsMatch(line))];

		// Assert
		linesNamingAPort.Should().BeEmpty("the board's port is dashboard.port in factory/config.json");
	}

	// Only the subsection is read: CLAUDE.md names job.cs elsewhere, which would hide a note that lost it.
	[Fact]
	public void ClaudeMd_WorkshopSection_NamesTheCommandsToRunOutsideTheSandbox()
	{
		// Arrange
		string path = Path.Combine(RepositoryRoot.Find(), "CLAUDE.md");

		// Act
		string[] lines = File.ReadAllLines(path);
		int heading = Array.IndexOf(lines, SandboxHeading);
		string note = heading < 0
			? ""
			: string.Join('\n', lines.Skip(heading + 1).TakeWhile(line => !line.StartsWith('#', StringComparison.Ordinal)));

		// Assert
		heading.Should().BeGreaterThanOrEqualTo(0, $"CLAUDE.md has the heading \"{SandboxHeading}\"");
		note.Should().Contain("job.cs");
		note.Should().Contain("restore of the solution");
		note.Should().Contain("Web.csproj");
	}

	[GeneratedRegex(@"127\.0\.0\.1:\d")]
	private static partial Regex LoopbackPort();
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     AnalyzerSettingsTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Architecture.Tests
// =============================================

namespace Architecture.Tests;

public class AnalyzerSettingsTests
{
	private const string Rule = "BL0013";

	private static readonly string[] SuppressingProperties = ["NoWarn", "WarningsNotAsErrors"];

	[Fact]
	public void AnalyzerSettings_WebUiTestsProject_DoNotSuppressBL0013()
	{
		// Arrange
		var root = GetRepositoryRoot();
		var projectPath = Path.Combine(root, "tests", "Web.UI.Tests", "Web.UI.Tests.csproj");
		var editorConfigPath = Path.Combine(root, "tests", ".editorconfig");

		// Act
		var projectEntries = XDocument.Load(projectPath)
			.Descendants()
			.Where(element => SuppressingProperties.Contains(element.Name.LocalName))
			.SelectMany(element => element.Value
				.Split(';')
				.Select(entry => (Property: element.Name.LocalName, Entry: entry.Trim())))
			.ToArray();
		var editorConfigRules = File.ReadAllLines(editorConfigPath)
			.Select(ReadSeverityRuleId)
			.Where(id => id is not null)
			.ToArray();

		// Assert
		projectEntries.Where(entry => entry.Entry == Rule).Should()
			.BeEmpty("Web.UI.Tests.csproj must not list {0} in NoWarn or WarningsNotAsErrors", Rule);
		editorConfigRules.Should().NotContain(Rule, "tests/.editorconfig must not set the severity of {0}", Rule);
	}

	// Reads the rule id from a "dotnet_diagnostic.<id>.severity = <value>" line, or null for any other line.
	private static string? ReadSeverityRuleId(string line)
	{
		const string prefix = "dotnet_diagnostic.";
		const string suffix = ".severity";

		var key = line.Split('=')[0].Trim();
		if (!key.StartsWith(prefix, StringComparison.Ordinal) || !key.EndsWith(suffix, StringComparison.Ordinal))
		{
			return null;
		}

		return key[prefix.Length..^suffix.Length];
	}

	private static string GetRepositoryRoot()
	{
		var current = new DirectoryInfo(AppContext.BaseDirectory);

		while (current is not null)
		{
			var hasSrc = Directory.Exists(Path.Combine(current.FullName, "src"));
			var hasTests = Directory.Exists(Path.Combine(current.FullName, "tests"));
			if (hasSrc && hasTests)
			{
				return current.FullName;
			}

			current = current.Parent;
		}

		throw new DirectoryNotFoundException("Could not locate the repository root from test output path.");
	}
}

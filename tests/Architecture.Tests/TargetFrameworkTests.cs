// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     TargetFrameworkTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Architecture.Tests
// =============================================

namespace Architecture.Tests;

public class TargetFrameworkTests
{
	private const string ExpectedTargetFramework = "net11.0";

	private static readonly string[] ProjectFolders = ["src", "tests", "testutils"];

	private static readonly string[] DotNetVersionedPrefixes =
	[
		"Microsoft.AspNetCore.",
		"Microsoft.Extensions.",
		"Microsoft.EntityFrameworkCore."
	];

	[Fact]
	public void TargetFramework_EveryAppAndTestProject_IsNet11()
	{
		// Arrange
		var root = GetRepositoryRoot();
		var propsPath = Path.Combine(root, "Directory.Build.props");
		var projectPaths = ProjectFolders
			.Select(folder => Path.Combine(root, folder))
			.Where(Directory.Exists)
			.SelectMany(folder => Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories))
			.Where(path => !IsBuildOutput(path))
			.ToArray();

		// Act
		var propsTarget = ReadTargetFrameworks(propsPath).SingleOrDefault();
		var projectTargets = projectPaths
			.SelectMany(path => ReadTargetFrameworks(path)
				.Select(target => (File: Path.GetRelativePath(root, path), Target: target)))
			.ToArray();

		// Assert
		projectPaths.Should().NotBeEmpty();
		propsTarget.Should().Be(ExpectedTargetFramework, "Directory.Build.props sets the target every project inherits");
		foreach (var (file, target) in projectTargets)
		{
			target.Should().Be(ExpectedTargetFramework, "{0} sets its own TargetFramework", file);
		}
	}

	[Fact]
	public void PackageVersions_PackagesVersionedWithDotNet_AreOn11()
	{
		// Arrange
		var packagesPath = Path.Combine(GetRepositoryRoot(), "Directory.Packages.props");
		var versions = XDocument.Load(packagesPath)
			.Descendants("PackageVersion")
			.Select(element => (
				Id: element.Attribute("Include")?.Value ?? string.Empty,
				Version: element.Attribute("Version")?.Value ?? string.Empty))
			.ToArray();

		// Act
		var dotNetVersioned = versions
			.Where(package => IsVersionedWithDotNet(package.Id))
			.ToArray();

		// Assert
		dotNetVersioned.Should().NotBeEmpty();
		foreach (var (id, version) in dotNetVersioned)
		{
			version.Should().StartWith("11.", "{0} is versioned with .NET", id);
		}

		// These follow their own 10.x lines, not .NET's: any 10.x release is fine, so Dependabot can update them.
		VersionOf(versions, "Auth0.ManagementApi").Should().StartWith("10.");
		VersionOf(versions, "Mapster").Should().StartWith("10.");
		VersionOf(versions, "PSC.Blazor.Components.MarkdownEditor").Should().StartWith("10.");
	}

	private static bool IsVersionedWithDotNet(string id) =>
		id == "MongoDB.EntityFrameworkCore"
		|| DotNetVersionedPrefixes.Any(prefix => id.StartsWith(prefix, StringComparison.Ordinal));

	private static string? VersionOf((string Id, string Version)[] versions, string id) =>
		versions.SingleOrDefault(package => package.Id == id).Version;

	private static IEnumerable<string> ReadTargetFrameworks(string path) =>
		XDocument.Load(path)
			.Descendants("TargetFramework")
			.Select(element => element.Value.Trim());

	private static bool IsBuildOutput(string path)
	{
		var segments = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		return segments.Contains("bin") || segments.Contains("obj");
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

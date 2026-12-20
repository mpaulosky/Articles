// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     ProgramTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using FluentAssertions;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Web.Tests;

public class ProgramTests
{
	[Fact]
	public async Task Services_WhenTheAppIsBuilt_ResolveTimeProviderAsTheSystemClock()
	{
		// Arrange
		await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
			.UseContentRoot(GetWebProjectContentRoot()));

		// Act
		var timeProvider = factory.Services.GetRequiredService<TimeProvider>();

		// Assert
		timeProvider.Should().BeSameAs(TimeProvider.System);
	}

	/// <summary>
	///     Resolves the Web project's directory by walking up from the test assembly's location, as
	///     <see cref="AccountEndpointsTests" /> does, so the app builds whatever the working directory.
	/// </summary>
	private static string GetWebProjectContentRoot()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);

		while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Articles.slnx")))
		{
			directory = directory.Parent;
		}

		if (directory is null)
		{
			throw new InvalidOperationException(
				"Could not locate the repository root (Articles.slnx) from the test assembly location.");
		}

		return Path.Combine(directory.FullName, "src", "Web");
	}
}

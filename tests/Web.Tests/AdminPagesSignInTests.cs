// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     AdminPagesSignInTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using System.Net;

using FluentAssertions;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Web.Tests;

/// <summary>
///     The app itself has no sign-in path but its own: the preview host's made-up Admin lives only under
///     <c>preview/</c>, so an anonymous request for an Admin page is still sent to sign in.
/// </summary>
public class AdminPagesSignInTests
{
	[Theory]
	[InlineData("/admin/users")]
	[InlineData("/categories")]
	public async Task Get_AnAdminPageWithNoSignIn_RedirectsToSignIn(string route)
	{
		// Arrange
		await using WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
			.UseContentRoot(GetWebProjectContentRoot())
			.UseSetting("Auth0:Domain", "YOUR_DOMAIN")
			.UseSetting("Auth0:ClientId", "YOUR_CLIENT_ID")
			.UseSetting("Auth0:ClientSecret", "YOUR_CLIENT_SECRET"));
		using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

		// Act
		using HttpResponseMessage response =
			await client.GetAsync(new Uri(route, UriKind.Relative), TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Redirect);
		response.Headers.Location.Should().NotBeNull();
		response.Headers.Location!.AbsolutePath.Should().Be("/Account/Login");
	}

	private static string GetWebProjectContentRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			string candidate = Path.Combine(directory.FullName, "src", "Web");
			if (File.Exists(Path.Combine(candidate, "Web.csproj")))
			{
				return candidate;
			}
		}

		throw new InvalidOperationException($"No src/Web/Web.csproj above {AppContext.BaseDirectory}.");
	}
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     PreviewHostTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview.Tests
// =============================================

using System.Net;

using FluentAssertions;

namespace UI.Preview.Tests;

/// <summary>
///     Starts the preview host as its own entry starts it, on a free loopback port, and reads its pages as a browser's
///     first request gets them: prerendered, with no sign-in step.
/// </summary>
public sealed class PreviewHostTests
{
	private const string AnyFreeLoopbackPort = "http://127.0.0.1:0";

	public static TheoryData<string, string> PagesAndTitles => new()
	{
		{ "/", "Home" },
		{ "/articles", "Articles" },
		{ "/articles/create", "Create article" },
		{ "/categories", "Categories" },
		{ "/admin/users", "Manage Roles" },
		{ "/not-authorized", "Not Authorized" },
	};

	public static TheoryData<string, Dictionary<string, string?>> Auth0Settings => new()
	{
		{ "no Auth0 settings", new Dictionary<string, string?>() },
		{
			"real-looking Auth0 settings", new Dictionary<string, string?>
			{
				["Auth0:Domain"] = "example.auth0.com",
				["Auth0:ClientId"] = "real-client-id",
				["Auth0:ClientSecret"] = "real-client-secret",
				["Auth0Management:Domain"] = "example.auth0.com",
				["Auth0Management:ClientId"] = "real-management-client-id",
				["Auth0Management:ClientSecret"] = "real-management-client-secret",
			}
		},
	};

	[Theory]
	[MemberData(nameof(PagesAndTitles))]
	public async Task Get_APageAsTheMadeUpAdmin_AnswersOkWithItsTitle(string route, string title)
	{
		// Arrange
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);

		// Act
		using HttpResponseMessage response =
			await client.GetAsync(new Uri(route, UriKind.Relative), TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		HtmlTable.Titles(html).Should().Equal(title);
	}

	[Theory]
	[MemberData(nameof(Auth0Settings))]
	public async Task Get_TheUsersPageWhateverTheAuth0Settings_ListsTheMadeUpUsers(
		string configuration, Dictionary<string, string?> settings)
	{
		// Arrange
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort, settings);
		using HttpClient client = ClientFor(host);

		// Act
		using HttpResponseMessage response =
			await client.GetAsync(new Uri("/admin/users", UriKind.Relative), TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.OK, configuration);
		string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		html.Should().NotContain("role=\"alert\"", configuration);
		string[] ada = HtmlTable.Rows(html).Should().ContainSingle(cells => cells.Length > 1 && cells[1] == "ada@preview.invalid", configuration).Which;
		ada[0].Should().Be("Ada Lovelace", configuration);
	}

	[Fact]
	public async Task Get_TheCategoriesPageWithAnUnreachableMongoDb_ListsTheSeededCategory()
	{
		// Arrange
		Dictionary<string, string?> unreachableMongoDb = new() { ["ConnectionStrings:articlesdb"] = "mongodb://127.0.0.1:1" };
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort, unreachableMongoDb);
		using HttpClient client = ClientFor(host);

		// Act
		using HttpResponseMessage response =
			await client.GetAsync(new Uri("/categories", UriKind.Relative), TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		string[] science = HtmlTable.Rows(html).Should().ContainSingle(cells => cells.Length > 1 && cells[1] == "science").Which;
		science[0].Should().Be("Science");
	}

	// The host's own entry starts it this way, on the address Kestrel bound, and redirects are left for the test to see.
	private static HttpClient ClientFor(PreviewHost host) =>
		new(new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true })
		{
			BaseAddress = host.Start(),
		};
}

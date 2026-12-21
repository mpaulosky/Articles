// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     PreviewHostTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview.Tests
// =============================================

using System.Net;
using System.Net.Sockets;

using FluentAssertions;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

	// Sec-Fetch-Site: cross-site, alone and beside a loopback Origin, which must never override it.
	public static TheoryData<string?> OriginsSentCrossSite => new()
	{
		(string?)null,
		"http://127.0.0.1:5173",
	};

	// Sec-Fetch-Site and Origin as a request the made-up Admin still answers sends them; null leaves the header out.
	// The ports are never the host's own, which Kestrel picks for port 0.
	public static TheoryData<string?, string?> SameOriginOrLoopbackHeaders => new()
	{
		{ "same-origin", null },
		{ "none", null },
		{ null, "http://127.0.0.1:5173" },
		{ null, "http://localhost:5000" },
		{ null, "http://[::1]:1234" },
		{ null, null },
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

	[Fact]
	public async Task Get_TheUsersPageWithAnUnreachableRedis_ListsTheMadeUpUsers()
	{
		// Arrange: Program.cs caches Users and Roles in Redis whenever this connection string is set, as user-secrets
		// can set it in Development. A host that still used Redis would fail here, or with a real one, mix real Users
		// into the preview.
		Dictionary<string, string?> unreachableRedis = new()
		{
			["ConnectionStrings:RedisCache"] = "127.0.0.1:1,abortConnect=false,connectTimeout=250,syncTimeout=250",
		};
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort, unreachableRedis);
		using HttpClient client = ClientFor(host);

		// Act
		using HttpResponseMessage response =
			await client.GetAsync(new Uri("/admin/users", UriKind.Relative), TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		html.Should().NotContain("role=\"alert\"");
		string[] ada = HtmlTable.Rows(html)
			.Should().ContainSingle(cells => cells.Length > 1 && cells[1] == "ada@preview.invalid").Which;
		ada[0].Should().Be("Ada Lovelace");
	}

	[Theory]
	[InlineData("rebound.example")]
	[InlineData("127.0.0.1.rebound.example")]
	public async Task Get_APageForAHostNameOffLoopback_AnswersBadRequest(string hostName)
	{
		// Arrange: a page that rebinds its own name to 127.0.0.1 reaches the host with that name in Host.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri("/admin/users", UriKind.Relative));
		request.Headers.Host = hostName;

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	[Theory]
	[MemberData(nameof(OriginsSentCrossSite))]
	public async Task Get_AnAdminPageCrossSite_AnswersUnauthorized(string? origin)
	{
		// Arrange: another site's page, open in the person's browser, asks the loopback host for an Admin page.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest("cross-site", origin);

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[InlineData("https://evil.example")]
	[InlineData("null")]
	[InlineData("http://127.0.0.1.evil.example")]
	[InlineData("http://localhost.evil.example")]
	public async Task Get_AnAdminPageFromAnOriginOffLoopback_AnswersUnauthorized(string origin)
	{
		// Arrange: "null" is what a sandboxed frame or a local file sends as its Origin.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest(null, origin);

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[MemberData(nameof(SameOriginOrLoopbackHeaders))]
	public async Task Get_AnAdminPageSameOriginOrFromLoopback_AnswersOkWithItsTitle(string? secFetchSite, string? origin)
	{
		// Arrange
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest(secFetchSite, origin);

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		HtmlTable.Titles(html).Should().Equal("Manage Roles");
	}

	[Fact]
	public async Task Start_AConfiguredKestrelEndpointOffLoopback_RefusesBeforeBindingIt()
	{
		// Arrange: Kestrel binds the endpoints its configuration names beside the ones the host listens on. This test
		// holds the stray port itself, so a host that tried to bind it would fail with "address in use" instead of
		// refusing first: the refusal's own message shows nothing ever listened there.
		using TcpListener holder = new(IPAddress.Any, 0);
		holder.Start();
		int port = ((IPEndPoint)holder.LocalEndpoint).Port;
		string stray = $"http://0.0.0.0:{port}";
		Dictionary<string, string?> strayEndpoint = new() { ["Kestrel:Endpoints:Stray:Url"] = stray };
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort, strayEndpoint);

		// Act
		Func<Uri> start = host.Start;

		// Assert
		start.Should().Throw<InvalidOperationException>()
			.WithMessage($"Kestrel:Endpoints names an address that isn't loopback, {stray}; the host doesn't start.");
	}

	[Fact]
	public async Task Start_AHostingUrlOffLoopbackPreferredOverListen_StartsOnLoopbackOnly()
	{
		// Arrange: the web host reads its own addresses (urls) from configuration, and with preferHostingUrls true
		// Kestrel binds them in place of the ones the host listens on. This test holds the stray port itself, so a
		// host that tried to bind it would fail with "address in use".
		using TcpListener holder = new(IPAddress.Any, 0);
		holder.Start();
		int port = ((IPEndPoint)holder.LocalEndpoint).Port;
		Dictionary<string, string?> preferredUrl = new()
		{
			["preferHostingUrls"] = "true",
			["urls"] = $"http://0.0.0.0:{port}",
		};
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort, preferredUrl);

		// Act
		Uri address = host.Start();

		// Assert
		address.Host.Should().Be("127.0.0.1");
	}

	[Fact]
	public async Task Start_ThenAStrayKestrelEndpointInReloadedConfiguration_NeverBindsIt()
	{
		// Arrange: ASP.NET Core's defaults reload Kestrel's configuration when it changes, as an edit to
		// appsettings or user-secrets would while the host runs. A free port off loopback is written into the running
		// configuration, and the configuration reloaded, which fires the change Kestrel listens for.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		host.Start();
		int port = FreePort();
		IConfigurationRoot configuration = (IConfigurationRoot)host.Services.GetRequiredService<IConfiguration>();
		configuration["Kestrel:Endpoints:Stray:Url"] = $"http://0.0.0.0:{port}";

		// Act
		configuration.Reload();

		// Assert: a host that rebound would accept a connection on the port within moments.
		bool connected = await ConnectsWithinAsync(port, TimeSpan.FromSeconds(3));
		connected.Should().BeFalse();
	}

	private static int FreePort()
	{
		using TcpListener probe = new(IPAddress.Any, 0);
		probe.Start();
		return ((IPEndPoint)probe.LocalEndpoint).Port;
	}

	private static async Task<bool> ConnectsWithinAsync(int port, TimeSpan window)
	{
		DateTime until = DateTime.UtcNow + window;
		while (DateTime.UtcNow < until)
		{
			using TcpClient client = new();
			try
			{
				await client.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
				return true;
			}
			catch (SocketException)
			{
				await Task.Delay(100, TestContext.Current.CancellationToken);
			}
		}

		return false;
	}

	// A GET of the Admin page /admin/users with the headers a browser adds; null leaves one out.
	private static HttpRequestMessage AdminPageRequest(string? secFetchSite, string? origin)
	{
		HttpRequestMessage request = new(HttpMethod.Get, new Uri("/admin/users", UriKind.Relative));
		if (secFetchSite is not null)
		{
			request.Headers.Add("Sec-Fetch-Site", secFetchSite);
		}

		if (origin is not null)
		{
			request.Headers.Add("Origin", origin);
		}

		return request;
	}

	// The host's own entry starts it this way, on the address Kestrel bound, and redirects are left for the test to see.
	private static HttpClient ClientFor(PreviewHost host) =>
		new(new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true })
		{
			BaseAddress = host.Start(),
		};
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     PreviewHostTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview.Tests
// =============================================

using System.Globalization;
using System.Net;
using System.Net.Sockets;

using FluentAssertions;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace UI.Preview.Tests;

/// <summary>
///     Starts the preview host as its own entry starts it, on a free loopback port, and reads its pages as a browser's
///     first request gets them, with the <c>Sec-Fetch-Site</c> a browser sends: prerendered, with no sign-in step.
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

	// Sec-Fetch-Site: cross-site, alone and beside the host's own origin, which would pass on its own and must never
	// override it. The test fills {port} with the host's port.
	public static TheoryData<string?> OriginsSentCrossSite => new()
	{
		(string?)null,
		"http://127.0.0.1:{port}",
	};

	// Sec-Fetch-Site: same-site, as a navigation, a frame or a subresource from a page on another local port sends
	// it: with no Origin, as a GET does, and beside the host's own origin, which would pass on its own. The test
	// fills {port} with the host's port.
	public static TheoryData<string?> OriginsSentSameSite => new()
	{
		(string?)null,
		"http://127.0.0.1:{port}",
	};

	// Origins off loopback, the last two on the host's own port, so only the check of the Origin's host refuses them.
	// The test fills {port} with the host's port.
	public static TheoryData<string> OriginsOffLoopback => new()
	{
		"https://evil.example",
		"null",
		"http://127.0.0.1.evil.example",
		"http://localhost.evil.example",
		"http://evil.example:{port}",
		"http://127.0.0.1.evil.example:{port}",
	};

	// Loopback origins on a port that isn't the host's. Kestrel picks the host's port for port 0 from the ephemeral
	// range, which the three literal ports are below; the test fills {port+1} with the port after the host's.
	public static TheoryData<string> LoopbackOriginsOnAnotherPort => new()
	{
		"http://127.0.0.1:5173",
		"http://localhost:5000",
		"http://[::1]:1234",
		"http://127.0.0.1:{port+1}",
	};

	// Sec-Fetch-Site and Origin as a request the made-up Admin still answers sends them: a page of the host itself, and
	// an address the person typed or a bookmark, which a browser marks none. A null Origin leaves that header out.
	public static TheoryData<string?, string?> SameOriginOrNoOriginHeaders => new()
	{
		{ "same-origin", null },
		{ "none", null },
	};

	// The Origin beside no Sec-Fetch-Site at all, as a browser without Fetch Metadata or a tool sends a request: none,
	// and the host's own, which would pass the Origin check. The test fills {port} with the host's port.
	public static TheoryData<string?> OriginsSentWithoutSecFetchSite => new()
	{
		(string?)null,
		"http://127.0.0.1:{port}",
	};

	// The Origin a WebSocket handshake with no Sec-Fetch-Site must not be signed in with: none, as only a tool sends
	// one, a loopback origin on another port, one off loopback on the host's own port, and another loopback name on
	// the host's own port, where another local program may serve a page: the host is reached as 127.0.0.1, so
	// localhost and [::1] aren't its origin. The test fills {port} with the host's port and {port+1} with the one
	// after it.
	public static TheoryData<string?> OriginsRefusedOnAWebSocketUpgrade => new()
	{
		(string?)null,
		"http://127.0.0.1:{port+1}",
		"http://localhost:5000",
		"http://evil.example:{port}",
		"null",
		"http://localhost:{port}",
		"http://[::1]:{port}",
	};

	[Theory]
	[MemberData(nameof(PagesAndTitles))]
	public async Task Get_APageAsTheMadeUpAdmin_AnswersOkWithItsTitle(string route, string title)
	{
		// Arrange
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);

		// Act
		using HttpRequestMessage request = PageRequest(route);
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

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
		using HttpRequestMessage request = PageRequest("/admin/users");
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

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
		using HttpRequestMessage request = PageRequest("/categories");
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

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
		using HttpRequestMessage request = PageRequest("/admin/users");
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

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
		using HttpRequestMessage request = AdminPageRequest("cross-site", WithPortOf(client, origin));

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[MemberData(nameof(OriginsSentSameSite))]
	public async Task Get_AnAdminPageSameSite_AnswersUnauthorized(string? origin)
	{
		// Arrange: a page on another local port is same-site, not same-origin, and its GET carries no Origin.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest("same-site", WithPortOf(client, origin));

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[MemberData(nameof(OriginsOffLoopback))]
	public async Task Get_AnAdminPageFromAnOriginOffLoopback_AnswersUnauthorized(string origin)
	{
		// Arrange: "null" is what a sandboxed frame or a local file sends as its Origin. Sec-Fetch-Site says
		// same-origin, so only the check of the Origin refuses the request.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest("same-origin", WithPortOf(client, origin));

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[MemberData(nameof(LoopbackOriginsOnAnotherPort))]
	public async Task Get_AnAdminPageFromLoopbackOnAnotherPort_AnswersUnauthorized(string origin)
	{
		// Arrange: a page served on another local port is same-site to the browser. Sec-Fetch-Site says same-origin,
		// not same-site, so each case is refused only because its origin isn't the host's own.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest("same-origin", WithPortOf(client, origin));

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[InlineData("http://localhost:{port}")]
	[InlineData("http://[::1]:{port}")]
	public async Task Get_AnAdminPageFromAnotherLoopbackNameOnItsOwnPort_AnswersUnauthorized(string origin)
	{
		// Arrange: the host listens on 127.0.0.1 and is reached by that name. Another local program can serve a page
		// on the same port under another loopback name, which is another origin. Sec-Fetch-Site says same-origin, so
		// only the check of the Origin's host refuses the request.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest("same-origin", WithPortOf(client, origin));

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Get_AnAdminPageFromTheOtherSchemeOnItsOwnPort_AnswersUnauthorized()
	{
		// Arrange: the host answers http, so an https page on its name and port is another origin. Sec-Fetch-Site
		// says same-origin, so only the check of the Origin's scheme refuses the request.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest("same-origin", WithPortOf(client, "https://127.0.0.1:{port}"));

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Get_AnAdminPageForLocalhostFromLocalhostsOrigin_AnswersOkWithItsTitle()
	{
		// Arrange: the host listens on 127.0.0.1, and the request names it localhost in Host, as a browser does for
		// a page it opened as localhost. The Origin is matched against that Host, not the address listened on.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest("same-origin", WithPortOf(client, "http://localhost:{port}"));
		request.Headers.Host = WithPortOf(client, "localhost:{port}");

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		HtmlTable.Titles(html).Should().Equal("Manage Roles");
	}

	[Fact]
	public async Task Get_AnAdminPageFromItsOwnOrigin_AnswersOkWithItsTitle()
	{
		// Arrange: the origin a page of the host itself sends, as the address it listens on spells it.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		Uri address = client.BaseAddress!;
		string ownOrigin = $"{address.Scheme}://{address.Host}:{address.Port.ToString(CultureInfo.InvariantCulture)}";
		using HttpRequestMessage request = AdminPageRequest("same-origin", ownOrigin);

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		HtmlTable.Titles(html).Should().Equal("Manage Roles");
	}

	[Fact]
	public async Task Get_AnAdminPageWithNoPortInHostFromTheDefaultPort_AnswersOkWithItsTitle()
	{
		// Arrange: a Host with no port names the scheme's default port, 80 for http, as an Origin with none does.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest("same-origin", "http://127.0.0.1");
		request.Headers.Host = "127.0.0.1";

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		HtmlTable.Titles(html).Should().Equal("Manage Roles");
	}

	[Fact]
	public async Task Get_AnAdminPageWithNoPortInHostFromAnotherPort_AnswersUnauthorized()
	{
		// Arrange: Sec-Fetch-Site says same-origin, so only the check of the Origin's port refuses the request.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest("same-origin", "http://127.0.0.1:5173");
		request.Headers.Host = "127.0.0.1";

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[MemberData(nameof(SameOriginOrNoOriginHeaders))]
	public async Task Get_AnAdminPageSameOriginOrWithoutAnOrigin_AnswersOkWithItsTitle(
		string? secFetchSite, string? origin)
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

	[Theory]
	[MemberData(nameof(OriginsSentWithoutSecFetchSite))]
	public async Task Get_AnAdminPageWithoutSecFetchSite_AnswersUnauthorized(string? origin)
	{
		// Arrange: a browser without Fetch Metadata sends another site's top-level or no-cors GET this way.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = AdminPageRequest(null, WithPortOf(client, origin));

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Get_AnAdminPageAsAWebSocketUpgradeFromItsOwnOrigin_AnswersOkWithItsTitle()
	{
		// Arrange: Chromium sends no Sec-Fetch-Site on the Blazor circuit's WebSocket handshake, only the Origin of
		// the page that opens it. The Admin page upgrades nothing, so it answers as the user the handshake is.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = WebSocketUpgradeRequest(WithPortOf(client, "http://127.0.0.1:{port}"));

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.OK);
		string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
		HtmlTable.Titles(html).Should().Equal("Manage Roles");
	}

	[Theory]
	[MemberData(nameof(OriginsRefusedOnAWebSocketUpgrade))]
	public async Task Get_AnAdminPageAsAWebSocketUpgradeWithoutItsOwnOrigin_AnswersUnauthorized(string? origin)
	{
		// Arrange: a page on another site or port opens a WebSocket with its own Origin, and a tool with none.
		await using PreviewHost host = PreviewHost.Create(AnyFreeLoopbackPort);
		using HttpClient client = ClientFor(host);
		using HttpRequestMessage request = WebSocketUpgradeRequest(WithPortOf(client, origin));

		// Act
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		// Assert
		response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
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

	// A GET of a page with the Sec-Fetch-Site a browser sends from a page of the host itself.
	private static HttpRequestMessage PageRequest(string route)
	{
		HttpRequestMessage request = new(HttpMethod.Get, new Uri(route, UriKind.Relative));
		request.Headers.Add("Sec-Fetch-Site", "same-origin");
		return request;
	}

	// A GET of the Admin page /admin/users as a browser's WebSocket handshake sends its headers: Upgrade and
	// Connection, no Sec-Fetch-Site, and the Origin of the page that opens the socket; null leaves the Origin out.
	private static HttpRequestMessage WebSocketUpgradeRequest(string? origin)
	{
		HttpRequestMessage request = AdminPageRequest(null, origin);
		request.Headers.Add("Upgrade", "websocket");
		request.Headers.Add("Connection", "Upgrade");
		request.Headers.Add("Sec-WebSocket-Version", "13");
		request.Headers.Add("Sec-WebSocket-Key", "dGhlIHNhbXBsZSBub25jZQ==");
		return request;
	}

	// Fills an Origin's {port} with the port the client's host listens on, and {port+1} with the one after it.
	private static string? WithPortOf(HttpClient client, string? origin)
	{
		int port = client.BaseAddress!.Port;
		return origin?
			.Replace("{port+1}", (port + 1).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
			.Replace("{port}", port.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
	}

	// The host's own entry starts it this way, on the address Kestrel bound, and redirects are left for the test to see.
	private static HttpClient ClientFor(PreviewHost host) =>
		new(new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true })
		{
			BaseAddress = host.Start(),
		};
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     MadeUpAdminTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview.Tests
// =============================================

using System.Security.Claims;
using System.Text.Encodings.Web;

using FluentAssertions;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace UI.Preview.Tests;

/// <summary>
///     Asks the made-up Admin's handler who a request is, with no server around it: the request's method, path,
///     query and headers are all it reads. Every request here is sent to <c>http://127.0.0.1:5210</c> with no
///     <c>Sec-Fetch-Site</c>, as a browser sends the Blazor circuit's WebSocket handshake.
/// </summary>
public sealed class MadeUpAdminTests
{
	private const int Port = 5210;

	private const string OwnOrigin = "http://127.0.0.1:5210";

	[Theory]
	[InlineData("POST")]
	[InlineData("PUT")]
	public async Task AuthenticateAsync_AWebSocketUpgradeToTheBlazorHubWithAnotherMethod_DoesNotSignIn(string method)
	{
		// Arrange: a handshake is a GET, so any other method with Upgrade: websocket is no browser's handshake.
		MadeUpAdmin handler = await HandlerForAsync(WebSocketUpgrade(method, "/_blazor", "?id=q1w2e3r4", OwnOrigin));

		// Act
		AuthenticateResult result = await handler.AuthenticateAsync();

		// Assert
		result.Succeeded.Should().BeFalse();
		result.None.Should().BeTrue();
	}

	[Fact]
	public async Task AuthenticateAsync_TheBlazorHandshakeFromItsOwnOriginWithoutSecFetchSite_SignsInTheMadeUpAdmin()
	{
		// Arrange: the Blazor circuit's handshake as a browser sends it, with the connection id in the query.
		MadeUpAdmin handler = await HandlerForAsync(WebSocketUpgrade("GET", "/_blazor", "?id=q1w2e3r4", OwnOrigin));

		// Act
		AuthenticateResult result = await handler.AuthenticateAsync();

		// Assert
		result.Succeeded.Should().BeTrue();
		result.Principal!.FindFirstValue(ClaimTypes.Name).Should().Be("Preview Admin");
	}

	[Theory]
	[InlineData(null)]
	[InlineData("http://127.0.0.1:5211")]
	[InlineData("http://localhost:5210")]
	[InlineData("http://[::1]:5210")]
	[InlineData("https://127.0.0.1:5210")]
	[InlineData("http://evil.example:5210")]
	[InlineData("null")]
	public async Task AuthenticateAsync_TheBlazorHandshakeWithoutItsOwnOrigin_DoesNotSignIn(string? origin)
	{
		// Arrange: a page on another site, port, scheme or loopback name opens the socket with its own Origin, a
		// sandboxed frame with "null", and a tool with none.
		MadeUpAdmin handler = await HandlerForAsync(WebSocketUpgrade("GET", "/_blazor", "?id=q1w2e3r4", origin));

		// Act
		AuthenticateResult result = await handler.AuthenticateAsync();

		// Assert
		result.Succeeded.Should().BeFalse();
		result.None.Should().BeTrue();
	}

	[Theory]
	[InlineData("/")]
	[InlineData("/admin/users")]
	[InlineData("/_blazor/")]
	[InlineData("/_blazor/negotiate")]
	[InlineData("/_blazorx")]
	[InlineData("/_BLAZOR")]
	public async Task AuthenticateAsync_AWebSocketUpgradeToAnotherPathThanTheBlazorHub_DoesNotSignIn(string path)
	{
		// Arrange: only the hub's own path, whole and as the Blazor client spells it, is the circuit's handshake.
		MadeUpAdmin handler = await HandlerForAsync(WebSocketUpgrade("GET", path, "?id=q1w2e3r4", OwnOrigin));

		// Act
		AuthenticateResult result = await handler.AuthenticateAsync();

		// Assert
		result.Succeeded.Should().BeFalse();
		result.None.Should().BeTrue();
	}

	// A request to http://127.0.0.1:5210 with the headers a browser's WebSocket handshake carries and no
	// Sec-Fetch-Site; a null origin leaves the Origin out.
	private static DefaultHttpContext WebSocketUpgrade(string method, string path, string query, string? origin)
	{
		DefaultHttpContext context = new();
		HttpRequest request = context.Request;
		request.Scheme = "http";
		request.Host = new HostString("127.0.0.1", Port);
		request.Method = method;
		request.Path = path;
		request.QueryString = new QueryString(query);
		request.Headers.Upgrade = "websocket";
		request.Headers.Connection = "Upgrade";
		request.Headers.SecWebSocketVersion = "13";
		request.Headers.SecWebSocketKey = "dGhlIHNhbXBsZSBub25jZQ==";
		if (origin is not null)
		{
			request.Headers.Origin = origin;
		}

		return context;
	}

	private static async Task<MadeUpAdmin> HandlerForAsync(DefaultHttpContext context)
	{
		MadeUpAdmin handler = new(
			new FixedOptions(new AuthenticationSchemeOptions()), NullLoggerFactory.Instance, UrlEncoder.Default);
		AuthenticationScheme scheme = new(MadeUpAdmin.SchemeName, MadeUpAdmin.SchemeName, typeof(MadeUpAdmin));
		await handler.InitializeAsync(scheme, context);
		return handler;
	}

	private sealed class FixedOptions(AuthenticationSchemeOptions options) : IOptionsMonitor<AuthenticationSchemeOptions>
	{
		public AuthenticationSchemeOptions CurrentValue => options;

		public AuthenticationSchemeOptions Get(string? name) => options;

		public IDisposable? OnChange(Action<AuthenticationSchemeOptions, string?> listener) => null;
	}
}

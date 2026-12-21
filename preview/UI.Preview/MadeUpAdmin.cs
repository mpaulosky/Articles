// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     MadeUpAdmin.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview
// =============================================

using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace UI.Preview;

/// <summary>
///     Signs a request in as the made-up Admin, <see cref="MadeUpTenant.AdminName" />, with no sign-in step, unless
///     another site may have sent it: one whose <c>Sec-Fetch-Site</c> is <c>cross-site</c> or <c>same-site</c>, or
///     whose <c>Origin</c> isn't the request's own origin (its scheme, the host its <c>Host</c> names and its port),
///     stays anonymous. So neither a site open in the person's browser, nor a page served on another local port, which
///     a browser calls same-site, nor one another local program serves on the same port under another loopback name
///     or scheme acts as the Admin. So does a request with no <c>Sec-Fetch-Site</c> at all, as a browser without Fetch
///     Metadata sends another site's, unless it is the Blazor circuit's WebSocket handshake, a GET to
///     <c>/_blazor</c> with <c>Upgrade: websocket</c> and an <c>Origin</c>, which a browser sends without one. A
///     WebSocket upgrade to any other path, or with any other method, stays anonymous.
///     It lives only in the preview host, which listens on loopback only (<see cref="LoopbackUrls" />).
/// </summary>
internal sealed class MadeUpAdmin(
	IOptionsMonitor<AuthenticationSchemeOptions> options,
	ILoggerFactory logger,
	UrlEncoder encoder)
	: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
	public const string SchemeName = "MadeUpAdmin";

	// What Sec-Fetch-Site says of a request another origin sent: another site, or the host's own site on another port.
	private static readonly string[] _otherSites = ["cross-site", "same-site"];

	// The path of the Blazor circuit's hub, which the handshake names whole, with its connection id in the query.
	private static readonly PathString _blazorHub = new("/_blazor");

	protected override Task<AuthenticateResult> HandleAuthenticateAsync()
	{
		if (MayBeFromAnotherSite(Request))
		{
			return Task.FromResult(AuthenticateResult.NoResult());
		}

		ClaimsIdentity identity = new(
		[
			new Claim(ClaimTypes.NameIdentifier, MadeUpTenant.AdminId),
			new Claim("sub", MadeUpTenant.AdminId),
			new Claim(ClaimTypes.Name, MadeUpTenant.AdminName),
			new Claim("name", MadeUpTenant.AdminName),
			new Claim(ClaimTypes.Email, MadeUpTenant.AdminEmail),
			new Claim(ClaimTypes.Role, "Admin"),
			new Claim(ClaimTypes.Role, "Author"),
		], SchemeName);

		AuthenticationTicket ticket = new(new ClaimsPrincipal(identity), SchemeName);
		return Task.FromResult(AuthenticateResult.Success(ticket));
	}

	/// <summary>
	///     Whether another site may have sent the request. <c>Sec-Fetch-Site</c> is checked first, so the request's
	///     own <c>Origin</c> never overrides <c>cross-site</c> or <c>same-site</c>; the host's own pages send
	///     <c>same-origin</c>, and <c>same-site</c> is a page on another port, whose GET carries no <c>Origin</c>.
	///     A request with no <c>Sec-Fetch-Site</c> may be another site's, since a browser without Fetch Metadata sends
	///     none, and its GET may carry no <c>Origin</c> either. The one exception is the Blazor circuit's WebSocket
	///     handshake (<see cref="IsBlazorHandshake" />) that carries an <c>Origin</c>: a browser sends no
	///     <c>Sec-Fetch-Site</c> on it, always sends the <c>Origin</c> of the page that opens the socket, and lets no
	///     page set <c>Upgrade</c> on any other request. A WebSocket upgrade to any other path, or with any other
	///     method, isn't that handshake and may be another site's. An <c>Origin</c> that isn't exactly the request's
	///     own (<see cref="IsOwnOrigin" />), such as another loopback name, the other scheme or another port, is
	///     another site's, on the handshake as on any other request.
	/// </summary>
	private static bool MayBeFromAnotherSite(HttpRequest request)
	{
		StringValues sites = request.Headers["Sec-Fetch-Site"];
		foreach (string? site in sites)
		{
			if (_otherSites.Contains(site?.Trim(), StringComparer.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		StringValues origins = request.Headers.Origin;
		if (sites.Count == 0 && !(IsBlazorHandshake(request) && origins.Count > 0))
		{
			return true;
		}

		return origins.Count switch
		{
			0 => false,
			1 => !IsOwnOrigin(origins[0], request),
			_ => true,
		};
	}

	/// <summary>
	///     Whether the request is the Blazor circuit's WebSocket handshake: a GET whose path is <c>/_blazor</c>, whole
	///     and spelled as the Blazor client spells it, whatever its query, and that asks to become a WebSocket
	///     (<see cref="IsWebSocketUpgrade" />). It reads only the request's method, path and headers, which are there
	///     when authentication runs.
	/// </summary>
	private static bool IsBlazorHandshake(HttpRequest request) =>
		HttpMethods.IsGet(request.Method)
		&& request.Path.Equals(_blazorHub, StringComparison.Ordinal)
		&& IsWebSocketUpgrade(request);

	/// <summary>
	///     Whether the request asks to become a WebSocket: its <c>Upgrade</c> header names <c>websocket</c>. Only the
	///     Blazor circuit's handshake (<see cref="IsBlazorHandshake" />) is let through for it.
	/// </summary>
	private static bool IsWebSocketUpgrade(HttpRequest request)
	{
		foreach (string? upgrade in request.Headers.Upgrade)
		{
			if (string.Equals(upgrade?.Trim(), "websocket", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	///     The port the request was sent to: the one its <c>Host</c> names, or its scheme's default port when
	///     <c>Host</c> names none.
	/// </summary>
	private static int OwnPort(HttpRequest request) => request.Host.Port ?? (request.IsHttps ? 443 : 80);

	/// <summary>
	///     Whether <paramref name="origin" /> is the origin <paramref name="request" /> was sent to: a well-formed
	///     <c>http</c> or <c>https</c> URI with no user info, whose scheme is the request's, whose host is the one the
	///     request's <c>Host</c> names, ignoring case, and whose port is the request's own
	///     (<see cref="OwnPort" />); an origin that names no port is on its scheme's default port. <c>null</c>, a
	///     malformed value, and any other scheme, host or port aren't. No list of loopback names is consulted: host
	///     filtering already refuses a <c>Host</c> off loopback, and another loopback name is another origin.
	/// </summary>
	private static bool IsOwnOrigin(string? origin, HttpRequest request) =>
		Uri.TryCreate(origin, UriKind.Absolute, out Uri? parsed)
		&& (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps)
		&& parsed.UserInfo.Length == 0
		&& string.Equals(parsed.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase)
		&& string.Equals(
			WithoutBrackets(parsed.Host), WithoutBrackets(request.Host.Host), StringComparison.OrdinalIgnoreCase)
		&& parsed.Port == OwnPort(request);

	/// <summary>
	///     An IPv6 host without the brackets a URI or a <c>Host</c> header writes around it, so <c>[::1]</c> and
	///     <c>::1</c> compare equal whichever way each side spells it; any other host as it is.
	/// </summary>
	private static string WithoutBrackets(string host) =>
		host.Length > 2 && host[0] == '[' && host[^1] == ']' ? host[1..^1] : host;
}

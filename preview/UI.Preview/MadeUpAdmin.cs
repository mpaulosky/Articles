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
///     whose <c>Origin</c> isn't a loopback origin on the request's own port, stays anonymous, so neither a site open
///     in the person's browser nor a page served on another local port, which a browser calls same-site, acts as the
///     Admin. So does a request with no <c>Sec-Fetch-Site</c> at all, as a browser without Fetch Metadata sends
///     another site's, unless it is a WebSocket handshake with an <c>Origin</c>, which a browser sends without one.
///     It lives only in the preview host, which listens on loopback only (<see cref="LoopbackUrls" />).
/// </summary>
internal sealed class MadeUpAdmin(
	IOptionsMonitor<AuthenticationSchemeOptions> options,
	ILoggerFactory logger,
	UrlEncoder encoder)
	: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
	public const string SchemeName = "MadeUpAdmin";

	// The names the host answers, as PreviewHost's HostFilteringOptions lists them and as Uri.Host spells them.
	private static readonly string[] _loopbackHosts = ["localhost", "127.0.0.1", "[::1]"];

	// What Sec-Fetch-Site says of a request another origin sent: another site, or the host's own site on another port.
	private static readonly string[] _otherSites = ["cross-site", "same-site"];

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

		return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
	}

	/// <summary>
	///     Whether another site may have sent the request. <c>Sec-Fetch-Site</c> is checked first, so a loopback
	///     <c>Origin</c> never overrides <c>cross-site</c> or <c>same-site</c>; the host's own pages send
	///     <c>same-origin</c>, and <c>same-site</c> is a page on another port, whose GET carries no <c>Origin</c>.
	///     A request with no <c>Sec-Fetch-Site</c> may be another site's, since a browser without Fetch Metadata sends
	///     none, and its GET may carry no <c>Origin</c> either. The one exception is a WebSocket handshake that carries
	///     an <c>Origin</c>: a browser sends no <c>Sec-Fetch-Site</c> on it, always sends the <c>Origin</c> of the page
	///     that opens the socket, and lets no page set <c>Upgrade</c> on any other request. An <c>Origin</c> on another
	///     port than the request's own is another site's, on a handshake as on any other request.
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
		if (sites.Count == 0 && !(IsWebSocketUpgrade(request) && origins.Count > 0))
		{
			return true;
		}

		return origins.Count switch
		{
			0 => false,
			1 => !IsLoopbackOrigin(origins[0], OwnPort(request)),
			_ => true,
		};
	}

	/// <summary>
	///     Whether the request asks to become a WebSocket: its <c>Upgrade</c> header names <c>websocket</c>.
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
	///     Whether <paramref name="origin" /> is an <c>http</c> or <c>https</c> origin whose host is exactly a
	///     loopback name the host answers, on <paramref name="port" />; an origin that names no port is on its
	///     scheme's default port. <c>null</c>, a malformed value, any other host and any other port aren't.
	/// </summary>
	private static bool IsLoopbackOrigin(string? origin, int port) =>
		Uri.TryCreate(origin, UriKind.Absolute, out Uri? parsed)
		&& (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps)
		&& parsed.UserInfo.Length == 0
		&& _loopbackHosts.Contains(parsed.Host, StringComparer.OrdinalIgnoreCase)
		&& parsed.Port == port;
}

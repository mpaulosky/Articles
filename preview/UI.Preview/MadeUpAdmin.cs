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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace UI.Preview;

/// <summary>
///     Signs every request in as the made-up Admin, <see cref="MadeUpTenant.AdminName" />, with no sign-in step.
///     It lives only in the preview host, which listens on loopback only (<see cref="LoopbackUrls" />).
/// </summary>
internal sealed class MadeUpAdmin(
	IOptionsMonitor<AuthenticationSchemeOptions> options,
	ILoggerFactory logger,
	UrlEncoder encoder)
	: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
	public const string SchemeName = "MadeUpAdmin";

	protected override Task<AuthenticateResult> HandleAuthenticateAsync()
	{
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
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     AuthenticationServiceExtensions.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using System.Globalization;
using System.Security.Claims;

using Auth0.AspNetCore.Authentication;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Web.Security;

namespace Web.Services;

/// <summary>
/// Extension methods for configuring authentication and authorization services.
/// </summary>
internal static class AuthenticationServiceExtensions
{
	/// <summary>
	///     Marks, in <c>HttpContext.Items</c>, a request whose cookie sliding expiration renews.
	/// </summary>
	private static readonly object CookieRenewedKey = new();

	/// <summary>
	/// Adds and configures authentication and authorization services using Auth0 when configured.
	/// Falls back to a local cookie scheme when the Auth0 placeholders are still in place.
	/// </summary>
	public static void AddAuthenticationAndAuthorization(
		this IServiceCollection services,
		IConfiguration configuration)
	{
		services.AddHttpContextAccessor();
		services.AddLogging();
		services.AddAuthorization();

		var domain = configuration["Auth0:Domain"];
		var clientId = configuration["Auth0:ClientId"];
		var clientSecret = configuration["Auth0:ClientSecret"];
		var authEnabled = Auth0ConfigurationHelper.IsAuthenticationEnabled(domain, clientId, clientSecret);

		if (!authEnabled)
		{
			services.AddAuthentication(options =>
				{
					options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
					options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
					options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
				})
				.AddCookie(options =>
				{
					options.LoginPath = "/Account/Login";
					options.AccessDeniedPath = "/Account/AccessDenied";
				});
			services.AddSessionExpiryClaim();

			services.TryAddSingleton<Auth0SignInRolesCache>();
			services.TryAddSingleton<Auth0RoleLookups>();
			services.AddScoped<AuthenticationStateProvider, Auth0RevalidatingAuthenticationStateProvider>();
			services.AddCascadingAuthenticationState();
			services.AddScoped<IClaimsTransformation, RoleClaimNormalizer>();
			return;
		}

		services.AddAuth0WebAppAuthentication(options =>
		{
			options.Domain = domain!;
			options.ClientId = clientId!;
			options.ClientSecret = clientSecret!;
			options.Scope = "openid profile email";
		});

		// AddAuth0WebAppAuthentication registers its own cookie scheme with the ASP.NET Core
		// default AccessDeniedPath ("/Account/AccessDenied", a route this app never defined), which
		// wins the redirect for a full page load of an [Authorize]-attributed component before
		// Blazor's own AuthorizeRouteView/NotAuthorized branch ever runs. Point it at the app's real
		// not-authorized page instead.
		services.Configure<CookieAuthenticationOptions>(
			CookieAuthenticationDefaults.AuthenticationScheme,
			options => options.AccessDeniedPath = "/not-authorized");
		services.AddSessionExpiryClaim();

		services.TryAddSingleton<Auth0SignInRolesCache>();
		services.TryAddSingleton<Auth0RoleLookups>();
		services.AddScoped<AuthenticationStateProvider, Auth0RevalidatingAuthenticationStateProvider>();
		services.AddCascadingAuthenticationState();
		services.AddScoped<IClaimsTransformation, RoleClaimNormalizer>();
	}

	/// <summary>
	///     On every request, puts the auth cookie's expiry on the user as the one
	///     <see cref="Auth0RevalidatingAuthenticationStateProvider.SessionExpiresClaimType" /> claim, which the circuit's
	///     Auth0 check reads to sign an expired session out.
	/// </summary>
	/// <remarks>
	///     The claim follows the ticket of this request, never the claim the cookie carried: a request that renews the
	///     cookie by sliding expiration gets the renewed expiry, which the cookie handler works out the same way, the
	///     time now plus the ticket's lifetime. It runs after every other configuration of the options, and calls the
	///     handlers already on them first.
	/// </remarks>
	private static void AddSessionExpiryClaim(this IServiceCollection services) =>
		services.PostConfigure<CookieAuthenticationOptions>(
			CookieAuthenticationDefaults.AuthenticationScheme,
			options =>
			{
				var checkSlidingExpiration = options.Events.OnCheckSlidingExpiration;
				var validatePrincipal = options.Events.OnValidatePrincipal;

				options.Events.OnCheckSlidingExpiration = async context =>
				{
					await checkSlidingExpiration(context).ConfigureAwait(false);

					if (context.ShouldRenew)
					{
						context.HttpContext.Items[CookieRenewedKey] = true;
					}
				};

				options.Events.OnValidatePrincipal = async context =>
				{
					await validatePrincipal(context).ConfigureAwait(false);

					if (context.Principal is { } principal)
					{
						SetSessionExpiryClaim(principal, SessionExpiry(context));
					}
				};
			});

	/// <summary>
	///     When the cookie this request ends up with expires: the ticket's own expiry, or the renewed one when this
	///     request renews the cookie.
	/// </summary>
	private static DateTimeOffset? SessionExpiry(CookieValidatePrincipalContext context)
	{
		var issuedUtc = context.Properties.IssuedUtc;
		var expiresUtc = context.Properties.ExpiresUtc;
		var renewed = context.ShouldRenew || context.HttpContext.Items.ContainsKey(CookieRenewedKey);

		if (!renewed || issuedUtc is null || expiresUtc is null)
		{
			return expiresUtc;
		}

		var timeProvider = context.Options.TimeProvider ?? TimeProvider.System;
		return timeProvider.GetUtcNow() + (expiresUtc.Value - issuedUtc.Value);
	}

	/// <summary>
	///     Replaces every session expiry claim on the user with the one for <paramref name="expiresUtc" />, or with
	///     none when the ticket has no expiry, which the Auth0 check reads as an expired session.
	/// </summary>
	private static void SetSessionExpiryClaim(ClaimsPrincipal principal, DateTimeOffset? expiresUtc)
	{
		const string ClaimType = Auth0RevalidatingAuthenticationStateProvider.SessionExpiresClaimType;

		foreach (var identity in principal.Identities)
		{
			foreach (var claim in identity.FindAll(ClaimType).ToList())
			{
				identity.RemoveClaim(claim);
			}
		}

		if (expiresUtc is { } expires && principal.Identity is ClaimsIdentity primary)
		{
			primary.AddClaim(new Claim(
				ClaimType,
				expires.ToUniversalTime().ToString(
					Auth0RevalidatingAuthenticationStateProvider.SessionExpiresFormat, CultureInfo.InvariantCulture)));
		}
	}
}

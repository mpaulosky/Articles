// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Auth0RevalidatingAuthenticationStateProvider.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using System.Security.Claims;

using Auth0.ManagementApi.Users;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.Extensions.Caching.Memory;

using Web.Components.Features.UserManagement.Auth0;
using Web.Security;

namespace Web.Services;

/// <summary>
///     Gives the circuit the signed-in user with their Auth0 Roles mapped to <see cref="ClaimTypes.Role" />, checks
///     that user against Auth0 before the circuit gets them and again every <see cref="RevalidationInterval" />, and
///     signs the circuit out whenever Auth0 doesn't confirm them.
/// </summary>
/// <remarks>
///     The circuit's user comes from the cookie, whose Roles are frozen at sign-in, so a reload alone would bring back
///     a Role Auth0 has since removed: the first check runs before the circuit gets the user. Each check compares every
///     Role claim the app's Role checks read (<see cref="RoleClaimsHelper.GetRoles" />), ignoring case, with Auth0's
///     current Roles, read through the Management API. Auth0's answer for a user is kept for
///     <see cref="DefaultCacheDuration" />, shorter than the interval, so a user's open circuits share one lookup. Any
///     failure to confirm the user signs the circuit out (fails closed). Nothing here logs a claim value.
/// </remarks>
internal sealed partial class Auth0RevalidatingAuthenticationStateProvider
	: RevalidatingServerAuthenticationStateProvider, IHostEnvironmentAuthenticationStateProvider
{
	private const string CustomRolesClaim = "https://articlesite.com/roles";

	private const string Auth0RolesClaim = "roles";

	private static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(5);

	private static readonly TimeSpan DefaultCacheDuration = TimeSpan.FromSeconds(30);

	private readonly IManagementApiClientFactory managementApiClientFactory;

	private readonly IMemoryCache cache;

	private readonly TimeSpan cacheDuration;

	private readonly ILogger logger;

	public Auth0RevalidatingAuthenticationStateProvider(
		ILoggerFactory loggerFactory,
		IManagementApiClientFactory managementApiClientFactory,
		IMemoryCache cache)
		: this(loggerFactory, managementApiClientFactory, cache, DefaultInterval, DefaultCacheDuration)
	{
	}

	/// <summary>
	///     Builds the provider with another revalidation interval and cache duration, for tests; a cache duration of zero
	///     asks Auth0 on every check.
	/// </summary>
	internal Auth0RevalidatingAuthenticationStateProvider(
		ILoggerFactory loggerFactory,
		IManagementApiClientFactory managementApiClientFactory,
		IMemoryCache cache,
		TimeSpan revalidationInterval,
		TimeSpan cacheDuration)
		: base(loggerFactory)
	{
		this.managementApiClientFactory = managementApiClientFactory;
		this.cache = cache;
		this.cacheDuration = cacheDuration;
		logger = loggerFactory.CreateLogger<Auth0RevalidatingAuthenticationStateProvider>();
		RevalidationInterval = revalidationInterval;
	}

	protected override TimeSpan RevalidationInterval { get; }

	/// <summary>
	///     Sets the circuit's user, with their Auth0 Roles mapped and confirmed by Auth0, as Blazor does for prerendering
	///     and for the interactive circuit through <see cref="IHostEnvironmentAuthenticationStateProvider" />; a user
	///     Auth0 doesn't confirm starts the circuit signed out.
	/// </summary>
	void IHostEnvironmentAuthenticationStateProvider.SetAuthenticationState(
		Task<AuthenticationState> authenticationStateTask) =>
		SetAuthenticationState(MapAndConfirmAsync(authenticationStateTask));

	protected override async Task<bool> ValidateAuthenticationStateAsync(
		AuthenticationState authenticationState,
		CancellationToken cancellationToken)
	{
		var user = authenticationState.User;
		var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;

		if (string.IsNullOrEmpty(userId))
		{
			LogNoUserId();
			return false;
		}

		HashSet<string> auth0Roles;

		try
		{
			auth0Roles = await GetAuth0RolesAsync(userId, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// The circuit is closing, or a new user replaced this one: the loop ends without signing anyone out.
			return true;
		}
#pragma warning disable CA1031 // Fails closed on any failure. The exception isn't logged: its message can hold the
		// user id from the request's URL.
		catch (Exception)
#pragma warning restore CA1031
		{
			LogLookupFailed();
			return false;
		}

		if (RoleClaimsHelper.GetRoles(user).All(auth0Roles.Contains))
		{
			return true;
		}

		LogRoleNoLongerListed();
		return false;
	}

	private async Task<AuthenticationState> MapAndConfirmAsync(Task<AuthenticationState> authenticationStateTask)
	{
		var state = await MapRolesAsync(authenticationStateTask).ConfigureAwait(false);

		if (state.User.Identity?.IsAuthenticated != true
			|| await ValidateAuthenticationStateAsync(state, CancellationToken.None).ConfigureAwait(false))
		{
			return state;
		}

		return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
	}

	private async Task<HashSet<string>> GetAuth0RolesAsync(string userId, CancellationToken cancellationToken)
	{
		var key = $"auth0-user-roles:{userId}";

		if (cacheDuration > TimeSpan.Zero && cache.TryGetValue(key, out HashSet<string>? cached) && cached is not null)
		{
			return cached;
		}

		var roles = await ListAuth0RolesAsync(userId, cancellationToken).ConfigureAwait(false);

		if (cacheDuration > TimeSpan.Zero)
		{
			cache.Set(key, roles, cacheDuration);
		}

		return roles;
	}

	private async Task<HashSet<string>> ListAuth0RolesAsync(string userId, CancellationToken cancellationToken)
	{
		var client = await managementApiClientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
		var pager = await client.Users.Roles.ListAsync(
				userId, new ListUserRolesRequestParameters(), cancellationToken: cancellationToken)
			.ConfigureAwait(false);

		var roles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		await foreach (var role in pager.WithCancellation(cancellationToken).ConfigureAwait(false))
		{
			if (!string.IsNullOrEmpty(role.Name))
			{
				roles.Add(role.Name);
			}
		}

		return roles;
	}

	private static async Task<AuthenticationState> MapRolesAsync(Task<AuthenticationState> authenticationStateTask)
	{
		var state = await authenticationStateTask.ConfigureAwait(false);
		var user = state.User;

		if (user.Identity?.IsAuthenticated != true)
		{
			return state;
		}

		var identity = new ClaimsIdentity(user.Identity);

		var customRoles = user.FindFirst(CustomRolesClaim)?.Value
			.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
		var auth0Roles = user.FindAll(Auth0RolesClaim).Select(claim => claim.Value);

		foreach (var role in customRoles.Concat(auth0Roles))
		{
			if (!identity.HasClaim(ClaimTypes.Role, role))
			{
				identity.AddClaim(new Claim(ClaimTypes.Role, role));
			}
		}

		return new AuthenticationState(new ClaimsPrincipal(identity));
	}

	[LoggerMessage(LogLevel.Debug, "Auth0 check found no user id; signing the circuit out")]
	private partial void LogNoUserId();

	[LoggerMessage(LogLevel.Debug, "Auth0 check could not reach Auth0; signing the circuit out")]
	private partial void LogLookupFailed();

	[LoggerMessage(LogLevel.Debug, "Auth0 no longer lists a role the circuit's user holds; signing the circuit out")]
	private partial void LogRoleNoLongerListed();
}

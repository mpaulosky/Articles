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
///     Roles. The revalidation reads them afresh from the Management API each time; the sign-in check reuses a lookup
///     from the last minute (<see cref="Auth0SignInRolesCache" />), since a page load starts two circuits and Auth0
///     rate-limits the lookups. Both checks look the Roles up through <see cref="Auth0RoleLookups" />, which every
///     circuit shares, and no more than four lookups run at once across the app, since the tenant's rate limit is
///     shared with user management. A sign-in check that starts while a lookup for its user is running waits for that
///     lookup's answer instead of sending its own. A revalidation does so only while that lookup's request hasn't
///     gone to Auth0 yet (it's waiting for a free slot); otherwise it sends its own, so its answer is always from a
///     request sent after the revalidation started, never from before a Role was removed. Any failure to confirm the
///     user signs the circuit out (fails closed), and so do a sign-in check Auth0 doesn't answer within ten seconds
///     and a check that gets no free lookup slot within ten seconds. Nothing here logs a claim value.
/// </remarks>
internal sealed partial class Auth0RevalidatingAuthenticationStateProvider
	: RevalidatingServerAuthenticationStateProvider, IHostEnvironmentAuthenticationStateProvider
{
	private const string CustomRolesClaim = "https://articlesite.com/roles";

	private const string Auth0RolesClaim = "roles";

	private static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(5);

	private static readonly TimeSpan DefaultSignInTimeout = TimeSpan.FromSeconds(10);

	private readonly IManagementApiClientFactory managementApiClientFactory;

	private readonly Auth0SignInRolesCache signInRoles;

	private readonly Auth0RoleLookups roleLookups;

	private readonly ILogger logger;

	private readonly TimeSpan signInTimeout;

	public Auth0RevalidatingAuthenticationStateProvider(
		ILoggerFactory loggerFactory,
		IManagementApiClientFactory managementApiClientFactory,
		Auth0SignInRolesCache signInRoles,
		Auth0RoleLookups roleLookups)
		: this(loggerFactory, managementApiClientFactory, signInRoles, roleLookups, DefaultInterval,
			DefaultSignInTimeout)
	{
	}

	/// <summary>
	///     Builds the provider with another revalidation interval and sign-in time limit, for tests.
	/// </summary>
	internal Auth0RevalidatingAuthenticationStateProvider(
		ILoggerFactory loggerFactory,
		IManagementApiClientFactory managementApiClientFactory,
		Auth0SignInRolesCache signInRoles,
		Auth0RoleLookups roleLookups,
		TimeSpan revalidationInterval,
		TimeSpan signInTimeout)
		: base(loggerFactory)
	{
		this.managementApiClientFactory = managementApiClientFactory;
		this.signInRoles = signInRoles;
		this.roleLookups = roleLookups;
		logger = loggerFactory.CreateLogger<Auth0RevalidatingAuthenticationStateProvider>();
		RevalidationInterval = revalidationInterval;
		this.signInTimeout = signInTimeout;
	}

	protected override TimeSpan RevalidationInterval { get; }

	/// <summary>
	///     Sets the circuit's user, with their Auth0 Roles mapped and confirmed by Auth0; a user Auth0 doesn't confirm
	///     starts the circuit signed out. It hides the base class's setter, which takes a user unchecked, so a call on
	///     this type is checked too.
	/// </summary>
	public new void SetAuthenticationState(Task<AuthenticationState> authenticationStateTask) =>
		base.SetAuthenticationState(MapAndConfirmAsync(authenticationStateTask));

	/// <summary>
	///     Sets the circuit's user the same checked way, as Blazor does for prerendering and for the interactive circuit
	///     through <see cref="IHostEnvironmentAuthenticationStateProvider" />.
	/// </summary>
	void IHostEnvironmentAuthenticationStateProvider.SetAuthenticationState(
		Task<AuthenticationState> authenticationStateTask) =>
		SetAuthenticationState(authenticationStateTask);

	protected override async Task<bool> ValidateAuthenticationStateAsync(
		AuthenticationState authenticationState,
		CancellationToken cancellationToken)
	{
		try
		{
			return await ConfirmAsync(authenticationState.User, atSignIn: false, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// The circuit is closing, or a new user replaced this one: the loop ends without signing anyone out.
			return true;
		}
	}

	/// <summary>
	///     Whether Auth0 still lists every Role the user holds, from a recent lookup when <paramref name="atSignIn" />;
	///     throws <see cref="OperationCanceledException" /> only when <paramref name="cancellationToken" /> is
	///     cancelled, and answers <see langword="false" /> on any other failure.
	/// </summary>
	private async Task<bool> ConfirmAsync(ClaimsPrincipal user, bool atSignIn, CancellationToken cancellationToken)
	{
		var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;

		if (string.IsNullOrEmpty(userId))
		{
			LogNoUserId();
			return false;
		}

		if (!atSignIn || !signInRoles.TryGet(userId, out var auth0Roles))
		{
			// Throws only when this check's own token is cancelled: a failed lookup comes back as its outcome. The
			// exception behind it isn't logged: its message can hold the user id from the request's URL.
			// Only the sign-in check takes the answer of a request already at Auth0: a revalidation reads afresh.
			var lookup = await roleLookups
				.ListRolesAsync(userId, ListAuth0RolesAsync, mayJoinSent: atSignIn, cancellationToken)
				.ConfigureAwait(false);

			if (lookup.Roles is null)
			{
				signInRoles.Remove(userId);
				if (lookup.Outcome == Auth0RoleLookups.Outcome.NoFreeSlot)
				{
					LogNoFreeLookupSlot();
				}
				else
				{
					LogLookupFailed();
				}

				return false;
			}

			auth0Roles = lookup.Roles;
			signInRoles.Set(userId, auth0Roles);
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

		if (state.User.Identity?.IsAuthenticated != true)
		{
			return state;
		}

		bool confirmed;
		using (var timeout = new CancellationTokenSource(signInTimeout))
		{
			try
			{
				// WaitAsync ends the wait even when a lookup ignores its token.
				confirmed = await ConfirmAsync(state.User, atSignIn: true, timeout.Token).WaitAsync(timeout.Token)
					.ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (timeout.IsCancellationRequested)
			{
				LogSignInTimedOut();
				confirmed = false;
			}
		}

		return confirmed ? state : new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity()));
	}

	private async Task<IReadOnlySet<string>> ListAuth0RolesAsync(string userId, CancellationToken cancellationToken)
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

	[LoggerMessage(LogLevel.Debug, "Auth0 check got no free lookup slot in time; signing the circuit out")]
	private partial void LogNoFreeLookupSlot();

	[LoggerMessage(LogLevel.Debug, "Auth0 check timed out at sign-in; starting the circuit signed out")]
	private partial void LogSignInTimedOut();

	[LoggerMessage(LogLevel.Debug, "Auth0 no longer lists a role the circuit's user holds; signing the circuit out")]
	private partial void LogRoleNoLongerListed();
}

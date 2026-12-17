// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Auth0RevalidatingAuthenticationStateProvider.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using System.Globalization;
using System.Security.Claims;

using Auth0.ManagementApi;
using Auth0.ManagementApi.Users;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;

using Web.Components.Features.UserManagement.Auth0;
using Web.Security;

namespace Web.Services;

/// <summary>
///     Gives the circuit the signed-in user with their Auth0 Roles mapped to <see cref="ClaimTypes.Role" />, checks
///     that user against Auth0 before the circuit gets them and again every <see cref="RevalidationInterval" />, and
///     signs the circuit out whenever Auth0 doesn't confirm them, marks them blocked, or their session has expired.
/// </summary>
/// <remarks>
///     The circuit's user comes from the cookie, whose Roles are frozen at sign-in, so a reload alone would bring back
///     a Role Auth0 has since removed: the first check runs before the circuit gets the user. Each check compares every
///     Role claim the app's Role checks read (<see cref="RoleClaimsHelper.GetRoles" />), ignoring case, with Auth0's
///     Roles, and fails for a user Auth0 marks blocked, who keeps their Roles: each lookup reads the user's
///     <c>blocked</c> flag next to the Roles, and a flag Auth0 leaves out counts as not blocked. Each check also fails
///     once the session's expiry is reached: the cookie's <c>ExpiresUtc</c>, which a cookie event copies into the
///     <see cref="SessionExpiresClaimType" /> claim on every request, so a circuit keeps the expiry its page load
///     saw. A user without exactly one such claim, or with one that doesn't parse, fails too. The revalidation reads
///     the Roles and the flag afresh from the Management API each time; the sign-in check reuses a lookup from the
///     last minute (<see cref="Auth0SignInRolesCache" />), since a page load starts two circuits and Auth0 rate-limits
///     the lookups. Both checks look the Roles up through <see cref="Auth0RoleLookups" />, which every
///     circuit shares, and no more than four lookups run at once across the app, since the tenant's rate limit is
///     shared with user management. A sign-in check that starts while a lookup for its user is running waits for that
///     lookup's answer instead of sending its own. A revalidation does so only while that lookup's request hasn't
///     gone to Auth0 yet (it's waiting for a free slot); otherwise it waits for that lookup to end, then shares one
///     follow-up lookup with the user's other revalidations that wait, so its answer is always from a request sent
///     after the revalidation started, never from before a Role was removed or the user was blocked, and one user
///     never has two lookups running. Any
///     failure to confirm the user signs the circuit out (fails closed), and so do a sign-in check Auth0 doesn't
///     answer within ten seconds and a sign-in check that gets no free lookup slot within ten seconds. A revalidation
///     that gets no free slot in that time is the one exception: every slot taken is a matter of availability, not of
///     access, so it keeps the circuit as it was, drops the user's <see cref="Auth0SignInRolesCache" /> entry, and the
///     next revalidation asks Auth0 again. That exception is capped, so a circuit never keeps Roles Auth0 can't be
///     asked about for long: the circuit counts its revalidations in a row that got no free slot, the third
///     (<see cref="MaxNoFreeSlotRevalidationsInARow" />) signs the circuit out, and a revalidation Auth0 answers sets
///     the count back to zero. Nothing here logs a claim value.
/// </remarks>
internal sealed partial class Auth0RevalidatingAuthenticationStateProvider
	: RevalidatingServerAuthenticationStateProvider, IHostEnvironmentAuthenticationStateProvider
{
	/// <summary>
	///     The claim that holds when the session ends: the auth cookie's <c>ExpiresUtc</c> in UTC as round-trip text
	///     (<c>"O"</c>, invariant culture), such as <c>2026-12-30T12:00:00.0000000+00:00</c>.
	/// </summary>
	internal const string SessionExpiresClaimType = "https://articlesite.com/session_expires_utc";

	/// <summary>The format of the <see cref="SessionExpiresClaimType" /> claim's value.</summary>
	internal const string SessionExpiresFormat = "O";

	private const string CustomRolesClaim = "https://articlesite.com/roles";

	private const string Auth0RolesClaim = "roles";

	/// <summary>
	///     How many revalidations in a row may get no free lookup slot: the first two keep the circuit, and this one
	///     signs it out.
	/// </summary>
	private const int MaxNoFreeSlotRevalidationsInARow = 3;

	private static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(5);

	private static readonly TimeSpan DefaultSignInTimeout = TimeSpan.FromSeconds(10);

	private readonly IManagementApiClientFactory managementApiClientFactory;

	private readonly Auth0SignInRolesCache signInRoles;

	private readonly Auth0RoleLookups roleLookups;

	private readonly ILogger logger;

	private readonly TimeSpan signInTimeout;

	private readonly TimeProvider timeProvider;

	/// <summary>
	///     The circuit's revalidations in a row that got no free lookup slot. A circuit's revalidations run one at a
	///     time, so nothing else reads or writes it meanwhile.
	/// </summary>
	private int noFreeSlotRevalidationsInARow;

	public Auth0RevalidatingAuthenticationStateProvider(
		ILoggerFactory loggerFactory,
		IManagementApiClientFactory managementApiClientFactory,
		Auth0SignInRolesCache signInRoles,
		Auth0RoleLookups roleLookups)
		: this(loggerFactory, managementApiClientFactory, signInRoles, roleLookups, DefaultInterval,
			DefaultSignInTimeout, TimeProvider.System)
	{
	}

	/// <summary>
	///     Builds the provider with another revalidation interval, sign-in time limit and clock, for tests.
	/// </summary>
	internal Auth0RevalidatingAuthenticationStateProvider(
		ILoggerFactory loggerFactory,
		IManagementApiClientFactory managementApiClientFactory,
		Auth0SignInRolesCache signInRoles,
		Auth0RoleLookups roleLookups,
		TimeSpan revalidationInterval,
		TimeSpan signInTimeout,
		TimeProvider timeProvider)
		: base(loggerFactory)
	{
		this.managementApiClientFactory = managementApiClientFactory;
		this.signInRoles = signInRoles;
		this.roleLookups = roleLookups;
		logger = loggerFactory.CreateLogger<Auth0RevalidatingAuthenticationStateProvider>();
		RevalidationInterval = revalidationInterval;
		this.signInTimeout = signInTimeout;
		this.timeProvider = timeProvider;
	}

	protected override TimeSpan RevalidationInterval { get; }

	/// <summary>
	///     Sets the circuit's user, with their Auth0 Roles mapped and confirmed by Auth0; a user Auth0 doesn't confirm
	///     or marks blocked, or whose session has expired, starts the circuit signed out. It hides the base class's
	///     setter, which takes a user unchecked, so a call on this type is checked too.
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
	///     Whether the user's session hasn't expired, Auth0 doesn't mark them blocked and it still lists every Role
	///     they hold, from a recent lookup when <paramref name="atSignIn" />; throws
	///     <see cref="OperationCanceledException" /> only when <paramref name="cancellationToken" /> is cancelled, and
	///     answers <see langword="false" /> on any other failure, but for one: a revalidation (not
	///     <paramref name="atSignIn" />) whose lookup got no free slot in time never asked Auth0, and answers
	///     <see langword="true" />, so the circuit stays as it was until the next revalidation asks again. Only the
	///     first two such revalidations in a row do: the third answers <see langword="false" />, and a revalidation
	///     Auth0 answers starts the count again.
	/// </summary>
	private async Task<bool> ConfirmAsync(ClaimsPrincipal user, bool atSignIn, CancellationToken cancellationToken)
	{
		var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;

		if (string.IsNullOrEmpty(userId))
		{
			LogNoUserId();
			return false;
		}

		if (!SessionIsLive(user))
		{
			LogSessionExpired();
			return false;
		}

		if (!atSignIn || !signInRoles.TryGet(userId, out var auth0Roles, out var blocked))
		{
			// Throws only when this check's own token is cancelled: a failed lookup comes back as its outcome. The
			// exception behind it isn't logged: its message can hold the user id from the request's URL.
			// Only the sign-in check takes the answer of a request already at Auth0: a revalidation that finds the
			// user's lookup there waits for it to end, then shares one follow-up lookup that reads afresh.
			var lookup = await roleLookups
				.ListRolesAsync(userId, ListAuth0RolesAsync, mayJoinSent: atSignIn, cancellationToken)
				.ConfigureAwait(false);

			if (lookup.Roles is null)
			{
				// Dropped whatever the outcome, so the user's next sign-in check asks Auth0 instead of reusing an
				// answer from before this one.
				signInRoles.Remove(userId);
				if (lookup.Outcome != Auth0RoleLookups.Outcome.NoFreeSlot)
				{
					LogLookupFailed();
					return false;
				}

				if (atSignIn)
				{
					LogNoFreeLookupSlotAtSignIn();
					return false;
				}

				noFreeSlotRevalidationsInARow++;
				if (noFreeSlotRevalidationsInARow >= MaxNoFreeSlotRevalidationsInARow)
				{
					// Auth0 couldn't be asked for too long to go on trusting Roles from before.
					LogNoFreeLookupSlotTooOften();
					return false;
				}

				// Auth0 was never asked, so nothing says the user lost access: the next revalidation asks again.
				LogNoFreeLookupSlotAtRevalidation();
				return true;
			}

			if (!atSignIn)
			{
				noFreeSlotRevalidationsInARow = 0;
			}

			auth0Roles = lookup.Roles;
			blocked = lookup.Blocked;
			signInRoles.Set(userId, auth0Roles, blocked);
		}

		if (blocked)
		{
			LogUserBlocked();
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

	/// <summary>
	///     Whether the user carries exactly one <see cref="SessionExpiresClaimType" /> claim, in its exact format, that
	///     is still ahead of the clock: at the expiry itself the session is over.
	/// </summary>
	private bool SessionIsLive(ClaimsPrincipal user)
	{
		var expiries = user.FindAll(SessionExpiresClaimType).Take(2).ToList();

		return expiries.Count == 1
			&& DateTimeOffset.TryParseExact(expiries[0].Value, SessionExpiresFormat, CultureInfo.InvariantCulture,
				DateTimeStyles.RoundtripKind, out var expiresUtc)
			&& timeProvider.GetUtcNow() < expiresUtc;
	}

	/// <summary>
	///     One lookup: the user's Roles, then the user's <c>blocked</c> flag, the only field it asks Auth0 for.
	/// </summary>
	private async Task<Auth0RoleLookups.Listing> ListAuth0RolesAsync(
		string userId, CancellationToken cancellationToken)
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

		// A failed read throws, and the lookup fails with it: Roles alone never confirm a user.
		var auth0User = await client.Users.GetAsync(
				userId,
				new GetUserRequestParameters { Fields = "blocked", IncludeFields = true },
				cancellationToken: cancellationToken)
			.ConfigureAwait(false);

		return new Auth0RoleLookups.Listing(roles, auth0User.Blocked == true);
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

	[LoggerMessage(LogLevel.Debug,
		"Auth0 check got no free lookup slot in time at sign-in; starting the circuit signed out")]
	private partial void LogNoFreeLookupSlotAtSignIn();

	[LoggerMessage(LogLevel.Debug,
		"Auth0 revalidation got no free lookup slot in time; keeping the circuit until the next revalidation")]
	private partial void LogNoFreeLookupSlotAtRevalidation();

	[LoggerMessage(LogLevel.Debug,
		"Auth0 revalidation got no free lookup slot three times in a row; signing the circuit out")]
	private partial void LogNoFreeLookupSlotTooOften();

	[LoggerMessage(LogLevel.Debug, "Auth0 check timed out at sign-in; starting the circuit signed out")]
	private partial void LogSignInTimedOut();

	[LoggerMessage(LogLevel.Debug, "Auth0 no longer lists a role the circuit's user holds; signing the circuit out")]
	private partial void LogRoleNoLongerListed();

	[LoggerMessage(LogLevel.Debug, "Auth0 marks the circuit's user blocked; signing the circuit out")]
	private partial void LogUserBlocked();

	[LoggerMessage(LogLevel.Debug,
		"The circuit's session has expired, or its expiry can't be read; signing the circuit out")]
	private partial void LogSessionExpired();
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     UserManagementHandler.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using System.Globalization;
using System.Security.Claims;

using Auth0.ManagementApi;
using Auth0.ManagementApi.Users;

using Domain.Abstractions;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;

using Web.Components.Features.Articles.Authorization;
using Web.Components.Features.UserManagement.Auth0;
using Web.Components.Features.UserManagement.Caching.Interfaces;
using Web.Components.Features.UserManagement.Models;

namespace Web.Components.Features.UserManagement.ManageRoles;

/// <summary>
///     Handles the user management requests through the Auth0 Management API. Every request checks that the
///     server's own signed-in user, read from <see cref="AuthenticationStateProvider" />, is an Admin; without
///     one, nobody is signed in and the request is refused. That user is cached and rechecked only every few
///     minutes, so every request also asks Auth0 whether it still lists the Admin Role for the caller, and is
///     refused when it doesn't or when it can't be asked. <see cref="GetUsersWithRolesQuery" /> and
///     <see cref="GetAvailableRolesQuery" /> ask before they read the cached users or Roles, so a cache that's
///     already filled never answers a caller who is no longer an Admin.
/// </summary>
internal sealed class UserManagementHandler(
IManagementApiClientFactory managementApiClientFactory,
IUserManagementCacheService cache,
IConfiguration? configuration = null,
AuthenticationStateProvider? authenticationStateProvider = null)
: IRequestHandler<GetUsersWithRolesQuery, Result<IReadOnlyList<UserWithRolesDto>>>,
IRequestHandler<AssignRoleCommand, Result>,
IRequestHandler<RemoveRoleCommand, Result>,
IRequestHandler<GetAvailableRolesQuery, Result<IReadOnlyList<RoleDto>>>
{
	// Auth0's Management API rate limits are as low as 2 req/s sustained on Free/non-production
	// tenants, so this stays small by default; override via "Auth0:Management:RolesFetchConcurrency".
	private const int DefaultRolesFetchConcurrency = 5;

	private const string NotAdminRefused = "Only administrators can view or change users' Roles.";

	private const string AdminRoleName = "Admin";

	public async Task<Result<IReadOnlyList<UserWithRolesDto>>> Handle(
	GetUsersWithRolesQuery request, CancellationToken cancellationToken)
	{
		ClaimsPrincipal? admin = await GetSignedInAdminAsync().ConfigureAwait(false);
		if (admin is null)
		{
			return Result.Fail<IReadOnlyList<UserWithRolesDto>>(NotAdminRefused, ResultErrorCode.Unauthorized);
		}

		try
		{
			var client = await managementApiClientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
			if (!await IsStillAdminInAuth0Async(client, admin, cancellationToken).ConfigureAwait(false))
			{
				return Result.Fail<IReadOnlyList<UserWithRolesDto>>(NotAdminRefused, ResultErrorCode.Unauthorized);
			}

			var users = await cache.GetOrFetchUsersAsync(async () =>
			{
				var usersPager = await client.Users.ListAsync(new ListUsersRequestParameters(), cancellationToken: cancellationToken).ConfigureAwait(false);
				var auth0Users = new List<UserResponseSchema>();
				await foreach (var user in usersPager.ConfigureAwait(false))
				{
					auth0Users.Add(user);
				}

				return await RolesFetchFanOut.RunAsync(auth0Users, async (user, ct) =>
				{
					var rolesPager = await client.Users.Roles.ListAsync(
					user.UserId ?? string.Empty, new ListUserRolesRequestParameters(), cancellationToken: ct).ConfigureAwait(false);
					var roles = new List<string>();
					await foreach (var role in rolesPager.ConfigureAwait(false))
					{
						roles.Add(role.Name ?? string.Empty);
					}
					return new UserWithRolesDto(
					user.UserId ?? string.Empty,
					user.Email ?? string.Empty,
					user.Name ?? user.Email ?? string.Empty,
					roles);
				}, GetRolesFetchConcurrency(configuration), cancellationToken).ConfigureAwait(false);
			}, cancellationToken).ConfigureAwait(false);
			return Result.Ok(users);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (InvalidOperationException ex)
		{
			return Result.Fail<IReadOnlyList<UserWithRolesDto>>(ex.Message);
		}
		catch (HttpRequestException ex)
		{
			return Result.Fail<IReadOnlyList<UserWithRolesDto>>(ex.Message);
		}
#pragma warning disable CA1031 // Intentional: top-level handler converts unexpected failures to Result to keep UI stable
		catch (Exception)
		{
			return Result.Fail<IReadOnlyList<UserWithRolesDto>>("An unexpected error occurred.");
		}
#pragma warning restore CA1031
	}

	public async Task<Result> Handle(AssignRoleCommand request, CancellationToken cancellationToken)
	{
		ClaimsPrincipal? admin = await GetSignedInAdminAsync().ConfigureAwait(false);
		if (admin is null)
		{
			return Result.Fail(NotAdminRefused, ResultErrorCode.Unauthorized);
		}

		try
		{
			var client = await managementApiClientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
			if (!await IsStillAdminInAuth0Async(client, admin, cancellationToken).ConfigureAwait(false))
			{
				return Result.Fail(NotAdminRefused, ResultErrorCode.Unauthorized);
			}

			await client.Users.Roles.AssignAsync(
			request.UserId,
			new AssignUserRolesRequestContent { Roles = [request.RoleId] },
			cancellationToken: cancellationToken).ConfigureAwait(false);
			await cache.InvalidateUsersAsync(CancellationToken.None).ConfigureAwait(false);
			return Result.Ok();
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (InvalidOperationException ex)
		{
			return Result.Fail(ex.Message);
		}
		catch (HttpRequestException ex)
		{
			return Result.Fail(ex.Message);
		}
#pragma warning disable CA1031 // Intentional: top-level handler converts unexpected failures to Result to keep UI stable
		catch (Exception)
		{
			return Result.Fail("An unexpected error occurred.");
		}
#pragma warning restore CA1031
	}

	public async Task<Result> Handle(RemoveRoleCommand request, CancellationToken cancellationToken)
	{
		ClaimsPrincipal? admin = await GetSignedInAdminAsync().ConfigureAwait(false);
		if (admin is null)
		{
			return Result.Fail(NotAdminRefused, ResultErrorCode.Unauthorized);
		}

		try
		{
			var client = await managementApiClientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
			if (!await IsStillAdminInAuth0Async(client, admin, cancellationToken).ConfigureAwait(false))
			{
				return Result.Fail(NotAdminRefused, ResultErrorCode.Unauthorized);
			}

			await client.Users.Roles.DeleteAsync(
			request.UserId,
			new DeleteUserRolesRequestContent { Roles = [request.RoleId] },
			cancellationToken: cancellationToken).ConfigureAwait(false);
			await cache.InvalidateUsersAsync(CancellationToken.None).ConfigureAwait(false);
			return Result.Ok();
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (InvalidOperationException ex)
		{
			return Result.Fail(ex.Message);
		}
		catch (HttpRequestException ex)
		{
			return Result.Fail(ex.Message);
		}
#pragma warning disable CA1031 // Intentional: top-level handler converts unexpected failures to Result to keep UI stable
		catch (Exception)
		{
			return Result.Fail("An unexpected error occurred.");
		}
#pragma warning restore CA1031
	}

	public async Task<Result<IReadOnlyList<RoleDto>>> Handle(GetAvailableRolesQuery request, CancellationToken cancellationToken)
	{
		ClaimsPrincipal? admin = await GetSignedInAdminAsync().ConfigureAwait(false);
		if (admin is null)
		{
			return Result.Fail<IReadOnlyList<RoleDto>>(NotAdminRefused, ResultErrorCode.Unauthorized);
		}

		try
		{
			var client = await managementApiClientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
			if (!await IsStillAdminInAuth0Async(client, admin, cancellationToken).ConfigureAwait(false))
			{
				return Result.Fail<IReadOnlyList<RoleDto>>(NotAdminRefused, ResultErrorCode.Unauthorized);
			}

			var roles = await cache.GetOrFetchRolesAsync(async () =>
			{
				var rolesPager = await client.Roles.ListAsync(new ListRolesRequestParameters(), cancellationToken: cancellationToken).ConfigureAwait(false);
				var result = new List<RoleDto>();
				await foreach (var role in rolesPager.ConfigureAwait(false))
				{
					result.Add(new RoleDto(role.Id ?? string.Empty, role.Name ?? string.Empty));
				}
				return result;
			}, cancellationToken).ConfigureAwait(false);
			return Result.Ok(roles);
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (InvalidOperationException ex)
		{
			return Result.Fail<IReadOnlyList<RoleDto>>(ex.Message);
		}
		catch (HttpRequestException ex)
		{
			return Result.Fail<IReadOnlyList<RoleDto>>(ex.Message);
		}
#pragma warning disable CA1031 // Intentional: top-level handler converts unexpected failures to Result to keep UI stable
		catch (Exception)
		{
			return Result.Fail<IReadOnlyList<RoleDto>>("An unexpected error occurred.");
		}
#pragma warning restore CA1031
	}

	/// <summary>
	///     Gets the server's signed-in user when the cached sign-in state says it's an Admin, and <c>null</c>
	///     otherwise. Nobody is signed in when the handler was given no sign-in state, or when the user's identity
	///     isn't authenticated.
	/// </summary>
	private async Task<ClaimsPrincipal?> GetSignedInAdminAsync()
	{
		if (authenticationStateProvider is null)
		{
			return null;
		}

		// A handler keeps no state between requests: it reads the user afresh on every call, so it can't go stale.
#pragma warning disable BL0013
		var state = await authenticationStateProvider.GetAuthenticationStateAsync().ConfigureAwait(false);
#pragma warning restore BL0013
		ClaimsPrincipal user = state.User;
		return user.Identity?.IsAuthenticated == true && ArticleAuthorizationService.IsInRole(user, AdminRoleName)
			? user
			: null;
	}

	/// <summary>
	///     Asks Auth0 whether it still lists the Admin Role for <paramref name="caller" />. The cached sign-in
	///     state can be minutes old, and an Admin whose Role was just removed must not view or change users' Roles
	///     in that time.
	///     It fails closed: a caller without a user id, or a lookup that fails for any reason but cancellation,
	///     counts as not an Admin.
	/// </summary>
	private static async Task<bool> IsStillAdminInAuth0Async(
	IManagementApiClient client, ClaimsPrincipal caller, CancellationToken cancellationToken)
	{
		var callerId = ArticleAuthorizationService.GetCurrentUserId(caller);
		if (string.IsNullOrWhiteSpace(callerId))
		{
			return false;
		}

		try
		{
			var rolesPager = await client.Users.Roles.ListAsync(
			callerId, new ListUserRolesRequestParameters(), cancellationToken: cancellationToken).ConfigureAwait(false);
			await foreach (var role in rolesPager.WithCancellation(cancellationToken).ConfigureAwait(false))
			{
				if (string.Equals(role.Name, AdminRoleName, StringComparison.Ordinal))
				{
					return true;
				}
			}

			return false;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
#pragma warning disable CA1031 // Intentional: whatever stops the lookup (HTTP, API or rate-limit error), the caller isn't confirmed
		catch (Exception)
		{
			return false;
		}
#pragma warning restore CA1031
	}

	internal static int GetRolesFetchConcurrency(IConfiguration? configuration)
	{
		var configured = configuration?["Auth0:Management:RolesFetchConcurrency"];
		return int.TryParse(configured, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0
			? value
			: DefaultRolesFetchConcurrency;
	}
}

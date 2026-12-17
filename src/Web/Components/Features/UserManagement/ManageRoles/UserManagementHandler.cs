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
///     Handles the user management requests through the Auth0 Management API. The requests that read or change
///     users' Roles (<see cref="GetUsersWithRolesQuery" />, <see cref="AssignRoleCommand" /> and
///     <see cref="RemoveRoleCommand" />) check that the server's own signed-in user, read from
///     <see cref="AuthenticationStateProvider" />, is an Admin; without one, nobody is signed in and they are
///     refused. <see cref="GetAvailableRolesQuery" /> checks no rights.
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

	public async Task<Result<IReadOnlyList<UserWithRolesDto>>> Handle(
	GetUsersWithRolesQuery request, CancellationToken cancellationToken)
	{
		if (!await IsSignedInAdminAsync().ConfigureAwait(false))
		{
			return Result.Fail<IReadOnlyList<UserWithRolesDto>>(NotAdminRefused, ResultErrorCode.Unauthorized);
		}

		try
		{
			var users = await cache.GetOrFetchUsersAsync(async () =>
			{
				var client = await managementApiClientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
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
		if (!await IsSignedInAdminAsync().ConfigureAwait(false))
		{
			return Result.Fail(NotAdminRefused, ResultErrorCode.Unauthorized);
		}

		try
		{
			var client = await managementApiClientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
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
		if (!await IsSignedInAdminAsync().ConfigureAwait(false))
		{
			return Result.Fail(NotAdminRefused, ResultErrorCode.Unauthorized);
		}

		try
		{
			var client = await managementApiClientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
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
		try
		{
			var roles = await cache.GetOrFetchRolesAsync(async () =>
			{
				var client = await managementApiClientFactory.CreateAsync(cancellationToken).ConfigureAwait(false);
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
	///     Gets a value indicating whether the server's signed-in user is an Admin. Nobody is signed in when the
	///     handler was given no sign-in state, or when the user's identity isn't authenticated.
	/// </summary>
	private async Task<bool> IsSignedInAdminAsync()
	{
		if (authenticationStateProvider is null)
		{
			return false;
		}

		// A handler keeps no state between requests: it reads the user afresh on every call, so it can't go stale.
#pragma warning disable BL0013
		var state = await authenticationStateProvider.GetAuthenticationStateAsync().ConfigureAwait(false);
#pragma warning restore BL0013
		ClaimsPrincipal user = state.User;
		return user.Identity?.IsAuthenticated == true && ArticleAuthorizationService.IsInRole(user, "Admin");
	}

	internal static int GetRolesFetchConcurrency(IConfiguration? configuration)
	{
		var configured = configuration?["Auth0:Management:RolesFetchConcurrency"];
		return int.TryParse(configured, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0
			? value
			: DefaultRolesFetchConcurrency;
	}
}

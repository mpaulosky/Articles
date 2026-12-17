// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     UserManagementHandlerTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Integration.Tests
// =============================================

using System.Security.Claims;

using Auth0.ManagementApi;
using Auth0.ManagementApi.Core;
using Auth0.ManagementApi.Users;

using NSubstitute;

using Web.Components.Features.UserManagement.Auth0;
using Web.Components.Features.UserManagement.ManageRoles;
using Web.Components.Features.UserManagement.Models;
using Web.Integration.Tests.Fixtures;

using RawResponse = Auth0.ManagementApi.RawResponse;
using TopLevelRolesClient = Auth0.ManagementApi.IRolesClient;
using UserRolesClient = Auth0.ManagementApi.Users.IRolesClient;

namespace Web.Integration.Tests.Features.UserManagement.Handlers;

/// <summary>
///     Exercises <c>UserManagementHandler</c> through the real mediator pipeline (as wired in
///     <c>Program.cs</c>: <c>AddMyMediator</c> plus <c>LoggingBehavior</c>) and the real
///     <c>UserManagementCacheService</c>, instead of calling the handler directly. Unlike the
///     Article/Category handler tickets, this handler has no MongoDB dependency: it calls the Auth0
///     Management API, which isn't available in CI, so only <see cref="IManagementApiClientFactory" />
///     is substituted. The host provides the signed-in user the handler checks: an Admin, or the
///     non-Admin a test wants refused. Business-logic edge cases (factory failure branches) are already covered at the
///     unit level in <c>Web.Tests</c>; these tests confirm the pipeline wiring and the real cache work
///     for every request type the handler serves.
/// </summary>
public class UserManagementHandlerTests
{
	[Fact]
	public async Task SendAsync_GetUsersWithRolesQuery_ReturnsUsersWithRolesFromTheRealCacheAsync()
	{
		// Arrange
		var alice = new UserResponseSchema { UserId = "auth0|alice", Email = "alice@example.com", Name = "Alice" };

		var usersClient = Substitute.For<IUsersClient>();
		usersClient.ListAsync(Arg.Any<ListUsersRequestParameters>(), Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<UserResponseSchema>>(new FakePager<UserResponseSchema>([alice])));

		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.ListAsync("auth0|alice", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		await using var host = UserManagementTestHost.Create(
			managementApiClientFactory,
			CreateSignedInUser("admin-1", "Admin"));

		// Act
		var result = await host.Mediator.Send(new GetUsersWithRolesQuery(), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		var user = result.Value.Should().ContainSingle().Subject;
		user.UserId.Should().Be("auth0|alice");
		user.Roles.Should().Equal("Admin");
	}

	[Fact]
	public async Task SendAsync_GetAvailableRolesQuery_ReturnsRolesFromTheRealCacheAsync()
	{
		// Arrange
		var rolesClient = Substitute.For<TopLevelRolesClient>();
		rolesClient.ListAsync(Arg.Any<ListRolesRequestParameters>(), Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));

		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));
		var usersClient = Substitute.For<IUsersClient>();
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Roles.Returns(rolesClient);
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		await using var host = UserManagementTestHost.Create(
			managementApiClientFactory,
			CreateSignedInUser("admin-1", "Admin"));

		// Act
		var result = await host.Mediator.Send(new GetAvailableRolesQuery(), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		var role = result.Value.Should().ContainSingle().Subject;
		role.Should().Be(new RoleDto("rol_1", "Admin"));
	}

	[Fact]
	public async Task
		SendAsync_GetUsersWithRolesQuery_WhenUsersAreCachedAndAuth0NoLongerListsCallerAsAdmin_ReturnsUnauthorizedAsync()
	{
		// Arrange
		List<UserResponseSchema> auth0Users =
		[
			new UserResponseSchema { UserId = "auth0|alice", Email = "alice@example.com", Name = "Alice" }
		];
		List<Role> adminRoles = [new Role { Id = "rol_1", Name = "Admin" }];

		// Auth0 answers from the two lists as they are when it's asked, so the test can change them later.
		var usersClient = Substitute.For<IUsersClient>();
		usersClient.ListAsync(Arg.Any<ListUsersRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(_ => Task.FromResult<Pager<UserResponseSchema>>(new FakePager<UserResponseSchema>([.. auth0Users])));

		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.ListAsync("auth0|alice", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(_ => Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(_ => Task.FromResult<Pager<Role>>(new FakePager<Role>([.. adminRoles])));
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		await using var host = UserManagementTestHost.Create(
			managementApiClientFactory,
			CreateSignedInUser("admin-1", "Admin"));

		// Act
		var whileAdmin = await host.Mediator.Send(new GetUsersWithRolesQuery(), TestContext.Current.CancellationToken);
		// Auth0 has no users any more, so a later answer that still holds Alice comes from the cache.
		auth0Users.Clear();
		var fromCache = await host.Mediator.Send(new GetUsersWithRolesQuery(), TestContext.Current.CancellationToken);
		// Auth0 drops the Admin Role for the caller, whose cached sign-in still says Admin.
		adminRoles.Clear();
		var afterAdminRemoved = await host.Mediator.Send(
			new GetUsersWithRolesQuery(),
			TestContext.Current.CancellationToken);

		// Assert
		whileAdmin.Success.Should().BeTrue();
		whileAdmin.Value.Should().ContainSingle().Which.UserId.Should().Be("auth0|alice");
		fromCache.Success.Should().BeTrue();
		fromCache.Value.Should().ContainSingle().Which.UserId.Should().Be("auth0|alice");
		afterAdminRemoved.Success.Should().BeFalse();
		afterAdminRemoved.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		afterAdminRemoved.Value.Should().BeNull();
	}

	[Fact]
	public async Task
		SendAsync_GetAvailableRolesQuery_WhenRolesAreCachedAndAuth0NoLongerListsCallerAsAdmin_ReturnsUnauthorizedAsync()
	{
		// Arrange
		List<Role> auth0Roles = [new Role { Id = "rol_1", Name = "Admin" }];
		List<Role> adminRoles = [new Role { Id = "rol_1", Name = "Admin" }];

		// Auth0 answers from the two lists as they are when it's asked, so the test can change them later.
		var rolesClient = Substitute.For<TopLevelRolesClient>();
		rolesClient.ListAsync(Arg.Any<ListRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(_ => Task.FromResult<Pager<Role>>(new FakePager<Role>([.. auth0Roles])));

		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(_ => Task.FromResult<Pager<Role>>(new FakePager<Role>([.. adminRoles])));
		var usersClient = Substitute.For<IUsersClient>();
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Roles.Returns(rolesClient);
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		await using var host = UserManagementTestHost.Create(
			managementApiClientFactory,
			CreateSignedInUser("admin-1", "Admin"));

		// Act
		var whileAdmin = await host.Mediator.Send(new GetAvailableRolesQuery(), TestContext.Current.CancellationToken);
		// Auth0 has no Roles any more, so a later answer that still holds rol_1 comes from the cache.
		auth0Roles.Clear();
		var fromCache = await host.Mediator.Send(new GetAvailableRolesQuery(), TestContext.Current.CancellationToken);
		// Auth0 drops the Admin Role for the caller, whose cached sign-in still says Admin.
		adminRoles.Clear();
		var afterAdminRemoved = await host.Mediator.Send(
			new GetAvailableRolesQuery(),
			TestContext.Current.CancellationToken);

		// Assert
		whileAdmin.Success.Should().BeTrue();
		whileAdmin.Value.Should().ContainSingle().Which.Should().Be(new RoleDto("rol_1", "Admin"));
		fromCache.Success.Should().BeTrue();
		fromCache.Value.Should().ContainSingle().Which.Should().Be(new RoleDto("rol_1", "Admin"));
		afterAdminRemoved.Success.Should().BeFalse();
		afterAdminRemoved.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		afterAdminRemoved.Value.Should().BeNull();
	}

	[Theory]
	[InlineData("Users")]
	[InlineData("Roles")]
	public async Task SendAsync_RoleQuery_WhenAdminLookupFails_ReturnsUnauthorizedAsync(string queryKind)
	{
		// Arrange
		var alice = new UserResponseSchema { UserId = "auth0|alice", Email = "alice@example.com", Name = "Alice" };

		var usersClient = Substitute.For<IUsersClient>();
		usersClient.ListAsync(Arg.Any<ListUsersRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<UserResponseSchema>>(new FakePager<UserResponseSchema>([alice])));

		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.ListAsync("auth0|alice", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));
		// Auth0 can't be asked about the caller; everything else it would answer.
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromException<Pager<Role>>(new HttpRequestException("Connection refused.")));
		usersClient.Roles.Returns(userRolesClient);

		var rolesClient = Substitute.For<TopLevelRolesClient>();
		rolesClient.ListAsync(Arg.Any<ListRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);
		managementClient.Roles.Returns(rolesClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		await using var host = UserManagementTestHost.Create(
			managementApiClientFactory,
			CreateSignedInUser("admin-1", "Admin"));

		// Act
		Result result;
		object? value;
		switch (queryKind)
		{
			case "Users":
				var users = await host.Mediator.Send(new GetUsersWithRolesQuery(), TestContext.Current.CancellationToken);
				(result, value) = (users, users.Value);
				break;
			case "Roles":
				var roles = await host.Mediator.Send(new GetAvailableRolesQuery(), TestContext.Current.CancellationToken);
				(result, value) = (roles, roles.Value);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(queryKind), queryKind, "Unknown kind of query.");
		}

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		value.Should().BeNull();
	}

	[Fact]
	public async Task SendAsync_AssignRoleCommand_AssignsRoleThroughTheRealPipelineAsync()
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.AssignAsync(Arg.Any<string>(), Arg.Any<AssignUserRolesRequestContent>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(new WithRawResponseTask(Task.FromResult(CreateRawResponse())));
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));

		var usersClient = Substitute.For<IUsersClient>();
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		await using var host = UserManagementTestHost.Create(
			managementApiClientFactory,
			CreateSignedInUser("admin-1", "Admin"));
		var command = new AssignRoleCommand("auth0|12345", "rol_abc123");

		// Act
		var result = await host.Mediator.Send(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		_ = userRolesClient.Received(1).AssignAsync(
			"auth0|12345",
			Arg.Is<AssignUserRolesRequestContent>(c => c.Roles!.Single() == "rol_abc123"),
			Arg.Any<RequestOptions>(),
			Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task SendAsync_RemoveRoleCommand_RemovesRoleThroughTheRealPipelineAsync()
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.DeleteAsync(Arg.Any<string>(), Arg.Any<DeleteUserRolesRequestContent>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(new WithRawResponseTask(Task.FromResult(CreateRawResponse())));
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));

		var usersClient = Substitute.For<IUsersClient>();
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		await using var host = UserManagementTestHost.Create(
			managementApiClientFactory,
			CreateSignedInUser("admin-1", "Admin"));
		var command = new RemoveRoleCommand("auth0|12345", "rol_abc123");

		// Act
		var result = await host.Mediator.Send(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		_ = userRolesClient.Received(1).DeleteAsync(
			"auth0|12345",
			Arg.Is<DeleteUserRolesRequestContent>(c => c.Roles!.Single() == "rol_abc123"),
			Arg.Any<RequestOptions>(),
			Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("Assign")]
	[InlineData("Remove")]
	public async Task SendAsync_RoleChangeCommand_AsNonAdmin_ReturnsUnauthorizedWithoutCallingAuth0Async(
		string commandKind)
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.AssignAsync(Arg.Any<string>(), Arg.Any<AssignUserRolesRequestContent>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(new WithRawResponseTask(Task.FromResult(CreateRawResponse())));
		userRolesClient.DeleteAsync(Arg.Any<string>(), Arg.Any<DeleteUserRolesRequestContent>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(new WithRawResponseTask(Task.FromResult(CreateRawResponse())));

		var usersClient = Substitute.For<IUsersClient>();
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		await using var host = UserManagementTestHost.Create(
			managementApiClientFactory,
			CreateSignedInUser("reader-1", "Reader"));

		// Act
		var result = commandKind switch
		{
			"Assign" => await host.Mediator.Send(
				new AssignRoleCommand("auth0|12345", "rol_admin"),
				TestContext.Current.CancellationToken),
			"Remove" => await host.Mediator.Send(
				new RemoveRoleCommand("auth0|12345", "rol_admin"),
				TestContext.Current.CancellationToken),
			_ => throw new ArgumentOutOfRangeException(nameof(commandKind), commandKind, "Unknown kind of command.")
		};

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		await managementApiClientFactory.DidNotReceive().CreateAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	///     Creates a <see cref="RawResponse" /> without going through its constructor, since its required
	///     <c>Headers</c> member (<c>ResponseHeaders</c>) has no accessible public constructor for tests to supply.
	///     Production code never inspects the raw response on the success path exercised here.
	/// </summary>
	private static RawResponse CreateRawResponse() =>
		(RawResponse)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(RawResponse));

	private static ClaimsPrincipal CreateSignedInUser(string userId, string role)
	{
		Claim[] claims = [new(ClaimTypes.NameIdentifier, userId), new(ClaimTypes.Role, role)];
		return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
	}

	private sealed class FakePager<T>(IReadOnlyList<T> items) : Pager<T>
	{
		public Page<T> CurrentPage => throw new NotSupportedException();

		public bool HasNextPage => false;

		public Task<Page<T>> GetNextPageAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

		public IAsyncEnumerable<Page<T>> AsPagesAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException();

		public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
		{
			await Task.Yield();
			foreach (var item in items)
			{
				yield return item;
			}
		}
	}
}

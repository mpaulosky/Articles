// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     UserManagementHandlerTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using System.Security.Claims;

using Auth0.ManagementApi;
using Auth0.ManagementApi.Core;
using Auth0.ManagementApi.Users;

using Domain.Abstractions;

using FluentAssertions;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using Web.Components.Features.UserManagement.Auth0;
using Web.Components.Features.UserManagement.Caching.Interfaces;
using Web.Components.Features.UserManagement.ManageRoles;
using Web.Components.Features.UserManagement.Models;

using RawResponse = Auth0.ManagementApi.RawResponse;
using TopLevelRolesClient = Auth0.ManagementApi.IRolesClient;
using UserRolesClient = Auth0.ManagementApi.Users.IRolesClient;

namespace Web.Tests.Features.UserManagement.Handlers;

public class UserManagementHandlerTests
{
	[Fact]
	public async Task Handle_GetUsersWithRolesQuery_Success_MapsUsersAndTheirRolesIntoDtos()
	{
		// Arrange
		var alice = new UserResponseSchema { UserId = "auth0|alice", Email = "alice@example.com", Name = "Alice" };
		var bob = new UserResponseSchema { UserId = "auth0|bob", Email = "bob@example.com", Name = null };

		var usersClient = Substitute.For<IUsersClient>();
		usersClient.ListAsync(Arg.Any<ListUsersRequestParameters>(), Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<UserResponseSchema>>(new FakePager<UserResponseSchema>([alice, bob])));

		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.ListAsync("auth0|alice", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([new Role { Id = "rol_1", Name = "Admin" }])));
		userRolesClient.ListAsync("auth0|bob", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([
				new Role { Id = "rol_2", Name = "Editor" }, new Role { Id = "rol_3", Name = "Viewer" }
			])));
		StubUserRoles(userRolesClient, "admin-1", "Admin");
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		var cache = CreatePassThroughUsersCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetUsersWithRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeTrue();
		result.Value.Should().HaveCount(2);

		var aliceDto = result.Value!.Single(u => u.UserId == "auth0|alice");
		aliceDto.Name.Should().Be("Alice");
		aliceDto.Roles.Should().Equal("Admin");

		var bobDto = result.Value!.Single(u => u.UserId == "auth0|bob");
		bobDto.Name.Should().Be("bob@example.com", "the handler falls back to email when the user has no display name");
		bobDto.Roles.Should().Equal("Editor", "Viewer");
	}

	[Fact]
	public void GetRolesFetchConcurrency_WhenConfigured_ReturnsConfiguredValue()
	{
		// Arrange
		var configuration = Substitute.For<IConfiguration>();
		configuration["Auth0:Management:RolesFetchConcurrency"].Returns("3");

		// Act
		var concurrency = UserManagementHandler.GetRolesFetchConcurrency(configuration);

		// Assert
		concurrency.Should().Be(3);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("not-a-number")]
	[InlineData("0")]
	[InlineData("-1")]
	public void GetRolesFetchConcurrency_WhenNotConfiguredOrInvalid_FallsBackToDefault(string? configuredValue)
	{
		// Arrange
		var configuration = Substitute.For<IConfiguration>();
		configuration["Auth0:Management:RolesFetchConcurrency"].Returns(configuredValue);

		// Act
		var concurrency = UserManagementHandler.GetRolesFetchConcurrency(configuration);

		// Assert
		concurrency.Should().Be(5);
	}

	[Fact]
	public void GetRolesFetchConcurrency_WhenConfigurationIsNull_FallsBackToDefault()
	{
		// Act
		var concurrency = UserManagementHandler.GetRolesFetchConcurrency(null);

		// Assert
		concurrency.Should().Be(5);
	}

	[Fact]
	public async Task Handle_GetAvailableRolesQuery_Success_MapsRolesIntoDtos()
	{
		// Arrange
		var rolesClient = Substitute.For<TopLevelRolesClient>();
		rolesClient.ListAsync(Arg.Any<ListRolesRequestParameters>(), Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<Pager<Role>>(new FakePager<Role>([
				new Role { Id = "rol_1", Name = "Admin" }, new Role { Id = "rol_2", Name = "Editor" }
			])));

		var userRolesClient = Substitute.For<UserRolesClient>();
		StubUserRoles(userRolesClient, "admin-1", "Admin");
		var usersClient = Substitute.For<IUsersClient>();
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Roles.Returns(rolesClient);
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		var cache = CreatePassThroughRolesCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetAvailableRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeTrue();
		result.Value.Should().BeEquivalentTo(
		[
			new RoleDto("rol_1", "Admin"), new RoleDto("rol_2", "Editor")
		]);
	}

	[Fact]
	public async Task Handle_AssignRoleCommand_Success_AssignsRoleAndInvalidatesUserCache()
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.AssignAsync(Arg.Any<string>(), Arg.Any<AssignUserRolesRequestContent>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(new WithRawResponseTask(Task.FromResult(CreateRawResponse())));
		StubUserRoles(userRolesClient, "admin-1", "Admin");
		StubUserRoles(userRolesClient, "auth0|12345", "Editor");

		var usersClient = Substitute.For<IUsersClient>();
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		var cache = Substitute.For<IUserManagementCacheService>();
		cache.InvalidateUsersAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new AssignRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		result.Success.Should().BeTrue();
		// Deliberately not awaited: WithRawResponseTask's default backing Task is null, and Received()'s
		// verification call returns that default rather than our configured value, so awaiting it here
		// throws NullReferenceException. Discard instead of `await`.
		_ = userRolesClient.Received(1).AssignAsync(
			"auth0|12345",
			Arg.Is<AssignUserRolesRequestContent>(c => c.Roles!.Single() == "rol_abc123"),
			Arg.Any<RequestOptions>(),
			Arg.Any<CancellationToken>());
		await cache.Received(1).InvalidateUsersAsync(Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task Handle_RemoveRoleCommand_Success_RemovesRoleAndInvalidatesUserCache()
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.DeleteAsync(Arg.Any<string>(), Arg.Any<DeleteUserRolesRequestContent>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(new WithRawResponseTask(Task.FromResult(CreateRawResponse())));
		StubUserRoles(userRolesClient, "admin-1", "Admin");
		StubUserRoles(userRolesClient, "auth0|12345", "Editor");

		var usersClient = Substitute.For<IUsersClient>();
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);

		var cache = Substitute.For<IUserManagementCacheService>();
		cache.InvalidateUsersAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new RemoveRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		result.Success.Should().BeTrue();
		// Deliberately not awaited: see the matching comment on the AssignAsync verification above.
		_ = userRolesClient.Received(1).DeleteAsync(
			"auth0|12345",
			Arg.Is<DeleteUserRolesRequestContent>(c => c.Roles!.Single() == "rol_abc123"),
			Arg.Any<RequestOptions>(),
			Arg.Any<CancellationToken>());
		await cache.Received(1).InvalidateUsersAsync(Arg.Any<CancellationToken>());
	}

	[Fact]
	public async Task Handle_AssignRoleCommand_WhenFactoryThrowsInvalidOperationException_ReturnsFailWithMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(
				new InvalidOperationException("Auth0:Management:Domain not configured.")));

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, Substitute.For<IUserManagementCacheService>());

		// Act
		var result = await handler.Handle(new AssignRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("Auth0:Management:Domain not configured.");
	}

	[Fact]
	public async Task Handle_AssignRoleCommand_WhenFactoryThrowsHttpRequestException_ReturnsFailWithMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new HttpRequestException("Connection refused.")));

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, Substitute.For<IUserManagementCacheService>());

		// Act
		var result = await handler.Handle(new AssignRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("Connection refused.");
	}

	[Fact]
	public async Task Handle_AssignRoleCommand_WhenFactoryThrowsUnexpectedException_ReturnsGenericFailMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new InvalidCastException("boom")));

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, Substitute.For<IUserManagementCacheService>());

		// Act
		var result = await handler.Handle(new AssignRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("An unexpected error occurred.");
	}

	[Fact]
	public async Task Handle_AssignRoleCommand_WhenFactoryThrowsOperationCanceledException_PropagatesException()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new OperationCanceledException()));

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, Substitute.For<IUserManagementCacheService>());

		// Act
		var act = () => handler.Handle(new AssignRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		await act.Should().ThrowAsync<OperationCanceledException>();
	}

	[Fact]
	public async Task Handle_GetUsersWithRolesQuery_WhenFactoryThrowsInvalidOperationException_ReturnsFailWithMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(
				new InvalidOperationException("Auth0:Management:Domain not configured.")));

		var cache = CreatePassThroughUsersCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetUsersWithRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("Auth0:Management:Domain not configured.");
	}

	[Fact]
	public async Task Handle_GetUsersWithRolesQuery_WhenFactoryThrowsHttpRequestException_ReturnsFailWithMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new HttpRequestException("Connection refused.")));

		var cache = CreatePassThroughUsersCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetUsersWithRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("Connection refused.");
	}

	[Fact]
	public async Task Handle_GetUsersWithRolesQuery_WhenFactoryThrowsUnexpectedException_ReturnsGenericFailMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new InvalidCastException("boom")));

		var cache = CreatePassThroughUsersCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetUsersWithRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("An unexpected error occurred.");
	}

	[Fact]
	public async Task Handle_GetUsersWithRolesQuery_WhenFactoryThrowsOperationCanceledException_PropagatesException()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new OperationCanceledException()));

		var cache = CreatePassThroughUsersCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var act = () => handler.Handle(new GetUsersWithRolesQuery(), CancellationToken.None);

		// Assert
		await act.Should().ThrowAsync<OperationCanceledException>();
	}

	[Fact]
	public async Task Handle_RemoveRoleCommand_WhenFactoryThrowsInvalidOperationException_ReturnsFailWithMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(
				new InvalidOperationException("Auth0:Management:Domain not configured.")));

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, Substitute.For<IUserManagementCacheService>());

		// Act
		var result = await handler.Handle(new RemoveRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("Auth0:Management:Domain not configured.");
	}

	[Fact]
	public async Task Handle_RemoveRoleCommand_WhenFactoryThrowsHttpRequestException_ReturnsFailWithMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new HttpRequestException("Connection refused.")));

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, Substitute.For<IUserManagementCacheService>());

		// Act
		var result = await handler.Handle(new RemoveRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("Connection refused.");
	}

	[Fact]
	public async Task Handle_RemoveRoleCommand_WhenFactoryThrowsUnexpectedException_ReturnsGenericFailMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new InvalidCastException("boom")));

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, Substitute.For<IUserManagementCacheService>());

		// Act
		var result = await handler.Handle(new RemoveRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("An unexpected error occurred.");
	}

	[Fact]
	public async Task Handle_RemoveRoleCommand_WhenFactoryThrowsOperationCanceledException_PropagatesException()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new OperationCanceledException()));

		var handler = CreateHandlerAsAdmin(managementApiClientFactory, Substitute.For<IUserManagementCacheService>());

		// Act
		var act = () => handler.Handle(new RemoveRoleCommand("auth0|12345", "rol_abc123"), CancellationToken.None);

		// Assert
		await act.Should().ThrowAsync<OperationCanceledException>();
	}

	[Fact]
	public async Task Handle_GetAvailableRolesQuery_WhenFactoryThrowsInvalidOperationException_ReturnsFailWithMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(
				new InvalidOperationException("Auth0:Management:Domain not configured.")));

		var cache = CreatePassThroughRolesCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetAvailableRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("Auth0:Management:Domain not configured.");
	}

	[Fact]
	public async Task Handle_GetAvailableRolesQuery_WhenFactoryThrowsHttpRequestException_ReturnsFailWithMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new HttpRequestException("Connection refused.")));

		var cache = CreatePassThroughRolesCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetAvailableRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("Connection refused.");
	}

	[Fact]
	public async Task Handle_GetAvailableRolesQuery_WhenFactoryThrowsUnexpectedException_ReturnsGenericFailMessage()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new InvalidCastException("boom")));

		var cache = CreatePassThroughRolesCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetAvailableRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.Error.Should().Be("An unexpected error occurred.");
	}

	[Fact]
	public async Task Handle_GetAvailableRolesQuery_WhenFactoryThrowsOperationCanceledException_PropagatesException()
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromException<IManagementApiClient>(new OperationCanceledException()));

		var cache = CreatePassThroughRolesCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var act = () => handler.Handle(new GetAvailableRolesQuery(), CancellationToken.None);

		// Assert
		await act.Should().ThrowAsync<OperationCanceledException>();
	}

	[Theory]
	[InlineData("Assign", "Reader")]
	[InlineData("Assign", "Anonymous")]
	[InlineData("Assign", "UnauthenticatedWithAdminClaim")]
	[InlineData("Assign", "NoProvider")]
	[InlineData("Remove", "Reader")]
	[InlineData("Remove", "Anonymous")]
	[InlineData("Remove", "UnauthenticatedWithAdminClaim")]
	[InlineData("Remove", "NoProvider")]
	public async Task Handle_RoleChangeCommand_WhenCallerIsNotSignedInAdmin_ReturnsUnauthorizedWithoutCallingAuth0(
		string commandKind,
		string callerKind)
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

		var cache = Substitute.For<IUserManagementCacheService>();
		cache.InvalidateUsersAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

		var handler = CreateHandlerAs(callerKind, managementApiClientFactory, cache);

		// Act
		var result = commandKind switch
		{
			"Assign" => await handler.Handle(new AssignRoleCommand("auth0|12345", "rol_admin"), CancellationToken.None),
			"Remove" => await handler.Handle(new RemoveRoleCommand("auth0|12345", "rol_admin"), CancellationToken.None),
			_ => throw new ArgumentOutOfRangeException(nameof(commandKind), commandKind, "Unknown kind of command.")
		};

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		await managementApiClientFactory.DidNotReceive().CreateAsync(Arg.Any<CancellationToken>());
		await cache.DidNotReceive().InvalidateUsersAsync(Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("Reader")]
	[InlineData("Anonymous")]
	[InlineData("UnauthenticatedWithAdminClaim")]
	[InlineData("NoProvider")]
	public async Task Handle_GetUsersWithRolesQuery_WhenCallerIsNotSignedInAdmin_ReturnsUnauthorizedWithoutReadingUsers(
		string callerKind)
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Substitute.For<IManagementApiClient>());

		// The users are already cached: the cache answers without running the fetch, as it does on a hit.
		IReadOnlyList<UserWithRolesDto> cachedUsers =
		[
			new UserWithRolesDto("auth0|alice", "alice@example.com", "Alice", ["Admin"])
		];
		var cache = Substitute.For<IUserManagementCacheService>();
		cache.GetOrFetchUsersAsync(Arg.Any<Func<Task<IReadOnlyList<UserWithRolesDto>>>>(), Arg.Any<CancellationToken>())
			.Returns(new ValueTask<IReadOnlyList<UserWithRolesDto>>(cachedUsers));

		var handler = CreateHandlerAs(callerKind, managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetUsersWithRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Value.Should().BeNull();
		await cache.DidNotReceive().GetOrFetchUsersAsync(
			Arg.Any<Func<Task<IReadOnlyList<UserWithRolesDto>>>>(),
			Arg.Any<CancellationToken>());
		await managementApiClientFactory.DidNotReceive().CreateAsync(Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("Assign", "NoRoles")]
	[InlineData("Assign", "EditorAndAdministrators")]
	[InlineData("Remove", "NoRoles")]
	[InlineData("Remove", "EditorAndAdministrators")]
	public async Task Handle_RoleChangeCommand_WhenAuth0NoLongerListsCallerAsAdmin_ReturnsUnauthorizedWithoutChangingRoles(
		string commandKind,
		string callerRolesKind)
	{
		// Arrange
		string[] callerRoles = callerRolesKind switch
		{
			"NoRoles" => [],
			"EditorAndAdministrators" => ["Editor", "Administrators"],
			_ => throw new ArgumentOutOfRangeException(nameof(callerRolesKind), callerRolesKind, "Unknown Roles.")
		};
		var userRolesClient = CreateUserRolesClientThatAcceptsChanges();
		StubUserRoles(userRolesClient, "admin-1", callerRoles);
		// The target still holds Admin: looking up the wrong user would let the change through.
		StubUserRoles(userRolesClient, "auth0|12345", "Admin");
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var cache = CreateInvalidatingCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await SendRoleChangeAsync(handler, commandKind);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		await AssertNoRoleChangedAsync(userRolesClient, cache);
	}

	[Theory]
	[InlineData("Assign", "HttpRequestException")]
	[InlineData("Assign", "InvalidOperationException")]
	[InlineData("Assign", "UnexpectedException")]
	[InlineData("Assign", "TooManyRequestsError")]
	[InlineData("Assign", "PagerThrowsHttpRequestException")]
	[InlineData("Remove", "HttpRequestException")]
	[InlineData("Remove", "InvalidOperationException")]
	[InlineData("Remove", "UnexpectedException")]
	[InlineData("Remove", "TooManyRequestsError")]
	[InlineData("Remove", "PagerThrowsHttpRequestException")]
	public async Task Handle_RoleChangeCommand_WhenAdminLookupFails_ReturnsUnauthorizedWithoutChangingRoles(
		string commandKind,
		string failureKind)
	{
		// Arrange
		Task<Pager<Role>> lookup = failureKind switch
		{
			"HttpRequestException" => Task.FromException<Pager<Role>>(new HttpRequestException("Connection refused.")),
			"InvalidOperationException" => Task.FromException<Pager<Role>>(new InvalidOperationException("No token.")),
			"UnexpectedException" => Task.FromException<Pager<Role>>(new InvalidCastException("boom")),
			// What the SDK throws for HTTP 429, when Auth0 rate-limits the Management API.
			"TooManyRequestsError" => Task.FromException<Pager<Role>>(
				new TooManyRequestsError(new { message = "Too many requests." }, CreateRawResponse())),
			"PagerThrowsHttpRequestException" => Task.FromResult<Pager<Role>>(
				new ThrowingPager<Role>(new HttpRequestException("Connection reset."))),
			_ => throw new ArgumentOutOfRangeException(nameof(failureKind), failureKind, "Unknown kind of failure.")
		};
		var userRolesClient = CreateUserRolesClientThatAcceptsChanges();
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(lookup);
		StubUserRoles(userRolesClient, "auth0|12345", "Editor");
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var cache = CreateInvalidatingCache();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await SendRoleChangeAsync(handler, commandKind);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		await AssertNoRoleChangedAsync(userRolesClient, cache);
	}

	[Theory]
	[InlineData("Assign")]
	[InlineData("Remove")]
	public async Task Handle_RoleChangeCommand_WhenCallerHasNoUserId_ReturnsUnauthorizedWithoutChangingRoles(
		string commandKind)
	{
		// Arrange
		var userRolesClient = CreateUserRolesClientThatAcceptsChanges();
		// Auth0 lists Admin for any user id, the empty one included: only the guard on the id can refuse.
		userRolesClient.ListAsync(Arg.Any<string>(), Arg.Any<ListUserRolesRequestParameters>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(_ => Task.FromResult<Pager<Role>>(
				new FakePager<Role>([new Role { Id = "rol_admin", Name = "Admin" }])));
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var cache = CreateInvalidatingCache();
		// An authenticated Admin whose principal carries no NameIdentifier, sub or user_id claim.
		var adminWithoutId = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "TestAuth"));
		var handler = CreateHandler(managementApiClientFactory, cache, adminWithoutId);

		// Act
		var result = await SendRoleChangeAsync(handler, commandKind);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		await AssertNoRoleChangedAsync(userRolesClient, cache);
	}

	[Theory]
	[InlineData("Assign")]
	[InlineData("Remove")]
	public async Task Handle_RoleChangeCommand_WhenAdminLookupIsCanceled_PropagatesException(string commandKind)
	{
		// Arrange
		var userRolesClient = CreateUserRolesClientThatAcceptsChanges();
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromException<Pager<Role>>(new OperationCanceledException()));
		StubUserRoles(userRolesClient, "auth0|12345", "Editor");
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, CreateInvalidatingCache());

		// Act
		var act = () => SendRoleChangeAsync(handler, commandKind);

		// Assert
		await act.Should().ThrowAsync<OperationCanceledException>();
	}

	[Theory]
	[InlineData("Reader")]
	[InlineData("Anonymous")]
	[InlineData("UnauthenticatedWithAdminClaim")]
	[InlineData("NoProvider")]
	public async Task Handle_GetAvailableRolesQuery_WhenCallerIsNotSignedInAdmin_ReturnsUnauthorizedWithoutReadingRoles(
		string callerKind)
	{
		// Arrange
		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>())
			.Returns(Substitute.For<IManagementApiClient>());

		// The Roles are already cached: the cache answers without running the fetch, as it does on a hit.
		IReadOnlyList<RoleDto> cachedRoles = [new RoleDto("rol_1", "Admin")];
		var cache = Substitute.For<IUserManagementCacheService>();
		cache.GetOrFetchRolesAsync(Arg.Any<Func<Task<IReadOnlyList<RoleDto>>>>(), Arg.Any<CancellationToken>())
			.Returns(new ValueTask<IReadOnlyList<RoleDto>>(cachedRoles));

		var handler = CreateHandlerAs(callerKind, managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetAvailableRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Value.Should().BeNull();
		await cache.DidNotReceive().GetOrFetchRolesAsync(
			Arg.Any<Func<Task<IReadOnlyList<RoleDto>>>>(),
			Arg.Any<CancellationToken>());
		await managementApiClientFactory.DidNotReceive().CreateAsync(Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("NoRoles")]
	[InlineData("EditorAndAdministrators")]
	[InlineData("LowercaseAdmin")]
	public async Task
		Handle_GetUsersWithRolesQuery_WhenAuth0NoLongerListsCallerAsAdmin_ReturnsUnauthorizedWithoutReadingUsers(
			string callerRolesKind)
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		// Every other user still holds Admin: looking up anyone but the caller would let the query through.
		StubEveryUserAsAdmin(userRolesClient);
		StubUserRoles(userRolesClient, "admin-1", GetRolesThatAreNotAdmin(callerRolesKind));
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var cache = CreateCacheHoldingUsers();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetUsersWithRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("Only administrators can view or change users' Roles.");
		result.Value.Should().BeNull();
		await cache.DidNotReceive().GetOrFetchUsersAsync(
			Arg.Any<Func<Task<IReadOnlyList<UserWithRolesDto>>>>(),
			Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("NoRoles")]
	[InlineData("EditorAndAdministrators")]
	public async Task
		Handle_GetAvailableRolesQuery_WhenAuth0NoLongerListsCallerAsAdmin_ReturnsUnauthorizedWithoutReadingRoles(
			string callerRolesKind)
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		// Every other user still holds Admin: looking up anyone but the caller would let the query through.
		StubEveryUserAsAdmin(userRolesClient);
		StubUserRoles(userRolesClient, "admin-1", GetRolesThatAreNotAdmin(callerRolesKind));
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var cache = CreateCacheHoldingRoles();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetAvailableRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("Only administrators can view or change users' Roles.");
		result.Value.Should().BeNull();
		await cache.DidNotReceive().GetOrFetchRolesAsync(
			Arg.Any<Func<Task<IReadOnlyList<RoleDto>>>>(),
			Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("HttpRequestException")]
	[InlineData("InvalidOperationException")]
	[InlineData("UnexpectedException")]
	[InlineData("TooManyRequestsError")]
	[InlineData("PagerThrowsHttpRequestException")]
	public async Task Handle_GetUsersWithRolesQuery_WhenAdminLookupFails_ReturnsUnauthorizedWithoutReadingUsers(
		string failureKind)
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(CreateFailedAdminLookup(failureKind));
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var cache = CreateCacheHoldingUsers();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetUsersWithRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("Only administrators can view or change users' Roles.");
		result.Value.Should().BeNull();
		await cache.DidNotReceive().GetOrFetchUsersAsync(
			Arg.Any<Func<Task<IReadOnlyList<UserWithRolesDto>>>>(),
			Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("HttpRequestException")]
	[InlineData("InvalidOperationException")]
	[InlineData("UnexpectedException")]
	[InlineData("TooManyRequestsError")]
	[InlineData("PagerThrowsHttpRequestException")]
	public async Task Handle_GetAvailableRolesQuery_WhenAdminLookupFails_ReturnsUnauthorizedWithoutReadingRoles(
		string failureKind)
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(CreateFailedAdminLookup(failureKind));
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var cache = CreateCacheHoldingRoles();
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, cache);

		// Act
		var result = await handler.Handle(new GetAvailableRolesQuery(), CancellationToken.None);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("Only administrators can view or change users' Roles.");
		result.Value.Should().BeNull();
		await cache.DidNotReceive().GetOrFetchRolesAsync(
			Arg.Any<Func<Task<IReadOnlyList<RoleDto>>>>(),
			Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("Users")]
	[InlineData("Roles")]
	public async Task Handle_RoleQuery_WhenCallerHasNoUserId_ReturnsUnauthorizedWithoutReadingCache(string queryKind)
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		// Auth0 lists Admin for any user id, the empty one included: only the guard on the id can refuse.
		StubEveryUserAsAdmin(userRolesClient);
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var cache = CreateCacheHoldingUsersAndRoles();
		// An authenticated Admin whose principal carries no NameIdentifier, sub or user_id claim.
		var adminWithoutId = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], "TestAuth"));
		var handler = CreateHandler(managementApiClientFactory, cache, adminWithoutId);

		// Act
		var (result, value) = await SendRoleQueryAsync(handler, queryKind);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		value.Should().BeNull();
		await cache.DidNotReceive().GetOrFetchUsersAsync(
			Arg.Any<Func<Task<IReadOnlyList<UserWithRolesDto>>>>(),
			Arg.Any<CancellationToken>());
		await cache.DidNotReceive().GetOrFetchRolesAsync(
			Arg.Any<Func<Task<IReadOnlyList<RoleDto>>>>(),
			Arg.Any<CancellationToken>());
	}

	[Theory]
	[InlineData("Users")]
	[InlineData("Roles")]
	public async Task Handle_RoleQuery_WhenAdminLookupIsCanceled_PropagatesException(string queryKind)
	{
		// Arrange
		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.ListAsync("admin-1", Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(Task.FromException<Pager<Role>>(new OperationCanceledException()));
		var managementApiClientFactory = CreateFactoryFor(userRolesClient);
		var handler = CreateHandlerAsAdmin(managementApiClientFactory, CreateCacheHoldingUsersAndRoles());

		// Act
		var act = () => SendRoleQueryAsync(handler, queryKind);

		// Assert
		await act.Should().ThrowAsync<OperationCanceledException>();
	}

	/// <summary>
	///     Makes Auth0 list the Admin Role for every user id, the empty one included. A later
	///     <see cref="StubUserRoles" /> for one user replaces it for that user.
	/// </summary>
	private static void StubEveryUserAsAdmin(UserRolesClient userRolesClient)
	{
		userRolesClient.ListAsync(Arg.Any<string>(), Arg.Any<ListUserRolesRequestParameters>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(_ => Task.FromResult<Pager<Role>>(
				new FakePager<Role>([new Role { Id = "rol_admin", Name = "Admin" }])));
	}

	/// <summary>
	///     Gets the Roles Auth0 lists for a caller who is no longer an Admin. None of them is the Admin Role,
	///     though some names start with it, contain it or differ from it only in case.
	/// </summary>
	private static string[] GetRolesThatAreNotAdmin(string callerRolesKind)
	{
		return callerRolesKind switch
		{
			"NoRoles" => [],
			"EditorAndAdministrators" => ["Editor", "Administrators"],
			"LowercaseAdmin" => ["admin"],
			_ => throw new ArgumentOutOfRangeException(nameof(callerRolesKind), callerRolesKind, "Unknown Roles.")
		};
	}

	/// <summary>
	///     Creates the answer to the lookup of the caller's Roles for one way it can fail.
	/// </summary>
	private static Task<Pager<Role>> CreateFailedAdminLookup(string failureKind)
	{
		return failureKind switch
		{
			"HttpRequestException" => Task.FromException<Pager<Role>>(new HttpRequestException("Connection refused.")),
			"InvalidOperationException" => Task.FromException<Pager<Role>>(new InvalidOperationException("No token.")),
			"UnexpectedException" => Task.FromException<Pager<Role>>(new InvalidCastException("boom")),
			// What the SDK throws for HTTP 429, when Auth0 rate-limits the Management API.
			"TooManyRequestsError" => Task.FromException<Pager<Role>>(
				new TooManyRequestsError(new { message = "Too many requests." }, CreateRawResponse())),
			"PagerThrowsHttpRequestException" => Task.FromResult<Pager<Role>>(
				new ThrowingPager<Role>(new HttpRequestException("Connection reset."))),
			_ => throw new ArgumentOutOfRangeException(nameof(failureKind), failureKind, "Unknown kind of failure.")
		};
	}

	/// <summary>
	///     Creates a cache that already holds the users: it answers without running the fetch, as it does on a hit.
	/// </summary>
	private static IUserManagementCacheService CreateCacheHoldingUsers()
	{
		var cache = Substitute.For<IUserManagementCacheService>();
		StubCachedUsers(cache);
		return cache;
	}

	/// <summary>
	///     Creates a cache that already holds the Roles: it answers without running the fetch, as it does on a hit.
	/// </summary>
	private static IUserManagementCacheService CreateCacheHoldingRoles()
	{
		var cache = Substitute.For<IUserManagementCacheService>();
		StubCachedRoles(cache);
		return cache;
	}

	private static IUserManagementCacheService CreateCacheHoldingUsersAndRoles()
	{
		var cache = Substitute.For<IUserManagementCacheService>();
		StubCachedUsers(cache);
		StubCachedRoles(cache);
		return cache;
	}

	private static void StubCachedUsers(IUserManagementCacheService cache)
	{
		IReadOnlyList<UserWithRolesDto> cachedUsers =
		[
			new UserWithRolesDto("auth0|alice", "alice@example.com", "Alice", ["Admin"])
		];
		cache.GetOrFetchUsersAsync(Arg.Any<Func<Task<IReadOnlyList<UserWithRolesDto>>>>(), Arg.Any<CancellationToken>())
			.Returns(new ValueTask<IReadOnlyList<UserWithRolesDto>>(cachedUsers));
	}

	private static void StubCachedRoles(IUserManagementCacheService cache)
	{
		IReadOnlyList<RoleDto> cachedRoles = [new RoleDto("rol_1", "Admin")];
		cache.GetOrFetchRolesAsync(Arg.Any<Func<Task<IReadOnlyList<RoleDto>>>>(), Arg.Any<CancellationToken>())
			.Returns(new ValueTask<IReadOnlyList<RoleDto>>(cachedRoles));
	}

	/// <summary>
	///     Sends the query for the users with their Roles, or for the available Roles, and returns its result with
	///     the value it carries.
	/// </summary>
	private static async Task<(Result Result, object? Value)> SendRoleQueryAsync(
		UserManagementHandler handler,
		string queryKind)
	{
		switch (queryKind)
		{
			case "Users":
				var users = await handler.Handle(new GetUsersWithRolesQuery(), CancellationToken.None);
				return (users, users.Value);
			case "Roles":
				var roles = await handler.Handle(new GetAvailableRolesQuery(), CancellationToken.None);
				return (roles, roles.Value);
			default:
				throw new ArgumentOutOfRangeException(nameof(queryKind), queryKind, "Unknown kind of query.");
		}
	}

	/// <summary>
	///     Creates the Auth0 client for one user's Roles, which accepts any assignment or removal.
	/// </summary>
	private static UserRolesClient CreateUserRolesClientThatAcceptsChanges()
	{
		var userRolesClient = Substitute.For<UserRolesClient>();
		userRolesClient.AssignAsync(Arg.Any<string>(), Arg.Any<AssignUserRolesRequestContent>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(new WithRawResponseTask(Task.FromResult(CreateRawResponse())));
		userRolesClient.DeleteAsync(Arg.Any<string>(), Arg.Any<DeleteUserRolesRequestContent>(),
				Arg.Any<RequestOptions>(), Arg.Any<CancellationToken>())
			.Returns(new WithRawResponseTask(Task.FromResult(CreateRawResponse())));
		return userRolesClient;
	}

	/// <summary>
	///     Makes Auth0 list <paramref name="roleNames" />, and nothing else, as the Roles of <paramref name="userId" />.
	/// </summary>
	private static void StubUserRoles(UserRolesClient userRolesClient, string userId, params string[] roleNames)
	{
		List<Role> roles = [.. roleNames.Select(name => new Role { Id = $"rol_{name}", Name = name })];
		userRolesClient.ListAsync(userId, Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
				Arg.Any<CancellationToken>())
			.Returns(_ => Task.FromResult<Pager<Role>>(new FakePager<Role>(roles)));
	}

	private static IManagementApiClientFactory CreateFactoryFor(UserRolesClient userRolesClient)
	{
		var usersClient = Substitute.For<IUsersClient>();
		usersClient.Roles.Returns(userRolesClient);

		var managementClient = Substitute.For<IManagementApiClient>();
		managementClient.Users.Returns(usersClient);

		var managementApiClientFactory = Substitute.For<IManagementApiClientFactory>();
		managementApiClientFactory.CreateAsync(Arg.Any<CancellationToken>()).Returns(managementClient);
		return managementApiClientFactory;
	}

	private static IUserManagementCacheService CreateInvalidatingCache()
	{
		var cache = Substitute.For<IUserManagementCacheService>();
		cache.InvalidateUsersAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
		return cache;
	}

	/// <summary>
	///     Sends the command that gives the Role <c>rol_admin</c> to the user <c>auth0|12345</c>, or takes it away.
	/// </summary>
	private static Task<Result> SendRoleChangeAsync(UserManagementHandler handler, string commandKind)
	{
		return commandKind switch
		{
			"Assign" => handler.Handle(new AssignRoleCommand("auth0|12345", "rol_admin"), CancellationToken.None),
			"Remove" => handler.Handle(new RemoveRoleCommand("auth0|12345", "rol_admin"), CancellationToken.None),
			_ => throw new ArgumentOutOfRangeException(nameof(commandKind), commandKind, "Unknown kind of command.")
		};
	}

	/// <summary>
	///     Asserts that no Role was assigned or removed in Auth0, and that the cached users weren't cleared.
	/// </summary>
	private static async Task AssertNoRoleChangedAsync(UserRolesClient userRolesClient, IUserManagementCacheService cache)
	{
		// Deliberately not awaited: see the comment on the AssignAsync verification in the success test.
		_ = userRolesClient.DidNotReceive().AssignAsync(
			Arg.Any<string>(),
			Arg.Any<AssignUserRolesRequestContent>(),
			Arg.Any<RequestOptions>(),
			Arg.Any<CancellationToken>());
		_ = userRolesClient.DidNotReceive().DeleteAsync(
			Arg.Any<string>(),
			Arg.Any<DeleteUserRolesRequestContent>(),
			Arg.Any<RequestOptions>(),
			Arg.Any<CancellationToken>());
		await cache.DidNotReceive().InvalidateUsersAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	///     Creates a <see cref="RawResponse" /> without going through its constructor, since its required
	///     <c>Headers</c> member (<c>ResponseHeaders</c>) has no accessible public constructor for tests to supply.
	///     Production code never inspects the raw response on the success path exercised here.
	/// </summary>
	private static RawResponse CreateRawResponse() =>
		(RawResponse)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(RawResponse));

	private static IUserManagementCacheService CreatePassThroughUsersCache()
	{
		var cache = Substitute.For<IUserManagementCacheService>();
		cache.GetOrFetchUsersAsync(Arg.Any<Func<Task<IReadOnlyList<UserWithRolesDto>>>>(), Arg.Any<CancellationToken>())
			.Returns(callInfo => new ValueTask<IReadOnlyList<UserWithRolesDto>>(
				callInfo.Arg<Func<Task<IReadOnlyList<UserWithRolesDto>>>>()()));
		return cache;
	}

	private static IUserManagementCacheService CreatePassThroughRolesCache()
	{
		var cache = Substitute.For<IUserManagementCacheService>();
		cache.GetOrFetchRolesAsync(Arg.Any<Func<Task<IReadOnlyList<RoleDto>>>>(), Arg.Any<CancellationToken>())
			.Returns(callInfo => new ValueTask<IReadOnlyList<RoleDto>>(
				callInfo.Arg<Func<Task<IReadOnlyList<RoleDto>>>>()()));
		return cache;
	}

	/// <summary>
	///     Builds the handler as the app's DI does, with a signed-in Admin as the server's signed-in user.
	/// </summary>
	private static UserManagementHandler CreateHandlerAsAdmin(
		IManagementApiClientFactory managementApiClientFactory,
		IUserManagementCacheService cache)
	{
		return CreateHandler(managementApiClientFactory, cache, CreateSignedInUser("admin-1", "Admin"));
	}

	/// <summary>
	///     Builds the handler for one kind of caller who isn't a signed-in Admin. <c>NoProvider</c> builds it with
	///     no <see cref="AuthenticationStateProvider" /> at all.
	/// </summary>
	private static UserManagementHandler CreateHandlerAs(
		string callerKind,
		IManagementApiClientFactory managementApiClientFactory,
		IUserManagementCacheService cache)
	{
		return callerKind switch
		{
			"Reader" => CreateHandler(managementApiClientFactory, cache, CreateSignedInUser("reader-1", "Reader")),
			"Anonymous" => CreateHandler(managementApiClientFactory, cache, new ClaimsPrincipal(new ClaimsIdentity())),
			// No authentication type, so the identity isn't authenticated, whatever Role it claims.
			"UnauthenticatedWithAdminClaim" => CreateHandler(
				managementApiClientFactory,
				cache,
				new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")]))),
			"NoProvider" => new UserManagementHandler(managementApiClientFactory, cache),
			_ => throw new ArgumentOutOfRangeException(nameof(callerKind), callerKind, "Unknown kind of caller.")
		};
	}

	/// <summary>
	///     Builds the handler as the app's DI does, with <paramref name="user" /> as the server's signed-in user.
	/// </summary>
	private static UserManagementHandler CreateHandler(
		IManagementApiClientFactory managementApiClientFactory,
		IUserManagementCacheService cache,
		ClaimsPrincipal user)
	{
		var services = new ServiceCollection()
			.AddSingleton<AuthenticationStateProvider>(new FixedAuthenticationStateProvider(user));

		return ActivatorUtilities.CreateInstance<UserManagementHandler>(
			services.BuildServiceProvider(),
			managementApiClientFactory,
			cache);
	}

	private static ClaimsPrincipal CreateSignedInUser(string userId, string role)
	{
		Claim[] claims = [new(ClaimTypes.NameIdentifier, userId), new(ClaimTypes.Role, role)];
		return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
	}

	private sealed class FixedAuthenticationStateProvider(ClaimsPrincipal user) : AuthenticationStateProvider
	{
		public override Task<AuthenticationState> GetAuthenticationStateAsync()
		{
			return Task.FromResult(new AuthenticationState(user));
		}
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

	/// <summary>
	///     A page of results whose read fails, as when the connection drops after the first answer.
	/// </summary>
	private sealed class ThrowingPager<T>(Exception failure) : Pager<T>
	{
		public Page<T> CurrentPage => throw new NotSupportedException();

		public bool HasNextPage => false;

		public Task<Page<T>> GetNextPageAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

		public IAsyncEnumerable<Page<T>> AsPagesAsync(CancellationToken cancellationToken) =>
			throw new NotSupportedException();

		public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
		{
			await Task.Yield();
			throw failure;
#pragma warning disable CS0162 // Unreachable: the yield makes this an iterator, which is what fails on its first read.
			yield break;
#pragma warning restore CS0162
		}
	}
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Auth0RevalidatingAuthenticationStateProviderTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using System.Collections.Concurrent;
using System.Security.Claims;

using Auth0.ManagementApi;
using Auth0.ManagementApi.Core;
using Auth0.ManagementApi.Users;

using FluentAssertions;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;

using NSubstitute;

using Web.Components.Features.UserManagement.Auth0;
using Web.Services;

using UserRolesClient = Auth0.ManagementApi.Users.IRolesClient;

namespace Web.Tests.Services;

public class Auth0RevalidatingAuthenticationStateProviderTests
{
	private const string AdaId = "auth0|ada";

	private const string CustomRolesClaim = "https://articlesite.com/roles";

	private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

	private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

	public static TheoryData<string> UnconfirmedUserCases => new()
	{
		"admin role removed in Auth0",
		"admin role only in the custom claim and none in Auth0",
		"lookup throws",
		"no user id"
	};

	public static TheoryData<string> LoggingCases => new() { "still valid", "no roles in Auth0", "lookup throws" };

	public static TheoryData<Claim[], string[]> RoleMappingCases => new()
	{
		{ [], [] },
		{ [new Claim(CustomRolesClaim, "Admin, Editor")], ["Admin", "Editor"] },
		{ [new Claim("roles", "Admin"), new Claim("roles", "Author")], ["Admin", "Author"] },
		{ [new Claim(CustomRolesClaim, "Admin"), new Claim("roles", "Admin")], ["Admin"] },
		{ [new Claim(ClaimTypes.Role, "Admin"), new Claim(CustomRolesClaim, "Admin")], ["Admin"] },
		{ [new Claim(CustomRolesClaim, "Admin"), new Claim("roles", "Editor")], ["Admin", "Editor"] }
	};

	[Theory]
	[MemberData(nameof(UnconfirmedUserCases))]
	public async Task SetAuthenticationState_WhenAuth0NoLongerConfirmsTheUser_SignsTheCircuitOutWithinTheInterval(
		string scenario)
	{
		// Arrange
		var (claims, auth0) = scenario switch
		{
			"admin role removed in Auth0" => (
				new[] { new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin") },
				new FakeAuth0(AdaId, ["Author"])),
			"admin role only in the custom claim and none in Auth0" => (
				[new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(CustomRolesClaim, "Admin")],
				new FakeAuth0(AdaId, [])),
			"lookup throws" => (
				[new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")],
				FakeAuth0.Throwing("Not found")),
			_ => (
				[new Claim(ClaimTypes.Role, "Admin")],
				new FakeAuth0(AdaId, ["Admin"]))
		};
		using var provider = new Auth0RevalidatingAuthenticationStateProvider(
			new RecordingLoggerFactory(), auth0, Interval);
		SetUser(provider, claims);
		var signedOut = WaitForChange(provider);

		// Act
		var changedState = await signedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var currentState = await provider.GetAuthenticationStateAsync();

		// Assert
		changedState.User.Identity!.IsAuthenticated.Should().BeFalse();
		changedState.User.IsInRole("Admin").Should().BeFalse();
		currentState.User.Identity!.IsAuthenticated.Should().BeFalse();
		currentState.User.IsInRole("Admin").Should().BeFalse();
	}

	[Fact]
	public async Task SetAuthenticationState_WhenAuth0StillListsTheUsersRoles_KeepsTheCircuitSignedIn()
	{
		// Arrange
		var auth0 = new FakeAuth0(AdaId, ["Admin", "Author"]);
		using var provider = new Auth0RevalidatingAuthenticationStateProvider(
			new RecordingLoggerFactory(), auth0, Interval);
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		var changes = 0;
		provider.AuthenticationStateChanged += _ => Interlocked.Increment(ref changes);

		// Act
		await auth0.WaitForLookupsAsync(2).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var state = await provider.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeTrue();
		state.User.IsInRole("Admin").Should().BeTrue();
		changes.Should().Be(0);
	}

	[Theory]
	[MemberData(nameof(RoleMappingCases))]
	public async Task GetAuthenticationStateAsync_WhenCircuitUserHasRoleClaims_MapsEachRoleOnce(
		Claim[] roleClaims, string[] expectedRoles)
	{
		// Arrange
		using var provider = new Auth0RevalidatingAuthenticationStateProvider(
			new RecordingLoggerFactory(), new FakeAuth0("auth0|12345", expectedRoles), TimeSpan.FromHours(1));
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, "auth0|12345"), .. roleClaims]);

		// Act
		var state = await provider.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeTrue();
		state.User.FindAll(ClaimTypes.Role).Select(claim => claim.Value).Should().BeEquivalentTo(expectedRoles);
	}

	[Theory]
	[MemberData(nameof(LoggingCases))]
	public async Task SetAuthenticationState_WhenSignedInAndRevalidated_LogsNoClaimValue(string scenario)
	{
		// Arrange
		var auth0 = scenario switch
		{
			"still valid" => new FakeAuth0(AdaId, ["Admin"]),
			"no roles in Auth0" => new FakeAuth0(AdaId, []),
			_ => FakeAuth0.Throwing("Not found: /api/v2/users/auth0|ada/roles")
		};
		var loggerFactory = new RecordingLoggerFactory();
		using var provider = new Auth0RevalidatingAuthenticationStateProvider(loggerFactory, auth0, Interval);
		SetUser(provider, [
			new Claim(ClaimTypes.NameIdentifier, AdaId),
			new Claim(ClaimTypes.Name, "Ada Lovelace"),
			new Claim(ClaimTypes.Email, "ada@example.com"),
			new Claim(ClaimTypes.Role, "Admin")
		]);
		var signedOut = WaitForChange(provider);

		// Act
		await provider.GetAuthenticationStateAsync();
		var revalidated = scenario == "still valid" ? auth0.WaitForLookupsAsync(2) : signedOut;
		await revalidated.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		foreach (var entry in loggerFactory.Entries)
		{
			entry.Should().NotContainAny("auth0|ada", "Ada Lovelace", "ada@example.com", "Admin");
		}
	}

	private static void SetUser(Auth0RevalidatingAuthenticationStateProvider provider, Claim[] claims)
	{
		var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Auth0"));
		((IHostEnvironmentAuthenticationStateProvider)provider)
			.SetAuthenticationState(Task.FromResult(new AuthenticationState(user)));
	}

	private static Task<AuthenticationState> WaitForChange(AuthenticationStateProvider provider)
	{
		var changed = new TaskCompletionSource<AuthenticationState>(TaskCreationOptions.RunContinuationsAsynchronously);
		provider.AuthenticationStateChanged += async task => changed.TrySetResult(await task);
		return changed.Task;
	}

	/// <summary>
	///     Auth0 at the system's edge: lists Roles only for the one user it knows, and throws for any other id, as the
	///     Management API does for a user it doesn't have.
	/// </summary>
	private sealed class FakeAuth0 : IManagementApiClientFactory
	{
		private readonly IManagementApiClient client = Substitute.For<IManagementApiClient>();

		private int lookups;

		public FakeAuth0(string userId, string[] roles, string? failure = null)
		{
			var userRoles = Substitute.For<UserRolesClient>();
			userRoles.ListAsync(Arg.Any<string>(), Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
					Arg.Any<CancellationToken>())
				.Returns(callInfo =>
				{
					CountLookup();
					if (failure is not null || callInfo.ArgAt<string>(0) != userId)
					{
						throw new InvalidOperationException(failure ?? "Not found");
					}

					return Task.FromResult<Pager<Role>>(
						new FakePager<Role>([.. roles.Select((name, i) => new Role { Id = $"rol_{i}", Name = name })]));
				});
			var users = Substitute.For<IUsersClient>();
			users.Roles.Returns(userRoles);
			client.Users.Returns(users);
		}

		public static FakeAuth0 Throwing(string message) => new(AdaId, [], message);

		public Task<IManagementApiClient> CreateAsync(CancellationToken cancellationToken) => Task.FromResult(client);

		public async Task WaitForLookupsAsync(int count)
		{
			while (Volatile.Read(ref lookups) < count)
			{
				await Task.Delay(10);
			}
		}

		private void CountLookup() => Interlocked.Increment(ref lookups);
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
	///     Records every entry at every level: each logger reports every level as enabled, so the generated logging
	///     calls write, where an NSubstitute logger would report them off and record nothing.
	/// </summary>
	private sealed class RecordingLoggerFactory : ILoggerFactory
	{
		private readonly ConcurrentQueue<string> entries = new();

		public IEnumerable<string> Entries => entries;

		public ILogger CreateLogger(string categoryName) => new RecordingLogger(entries);

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public void Dispose()
		{
		}

		private sealed class RecordingLogger(ConcurrentQueue<string> entries) : ILogger
		{
			public IDisposable? BeginScope<TState>(TState state)
				where TState : notnull => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
				Func<TState, Exception?, string> formatter)
			{
				var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
					? string.Join(" ", pairs.Select(pair => $"{pair.Key}={pair.Value}"))
					: string.Empty;
				entries.Enqueue($"{formatter(state, exception)} | {exception} | {values}");
			}
		}
	}
}

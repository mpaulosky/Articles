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
using Microsoft.AspNetCore.Components.Server;
using Microsoft.Extensions.Logging;

using NSubstitute;

using Web.Components.Features.Articles.Authorization;
using Web.Components.Features.UserManagement.Auth0;
using Web.Services;

using UserRolesClient = Auth0.ManagementApi.Users.IRolesClient;

namespace Web.Tests.Services;

public class Auth0RevalidatingAuthenticationStateProviderTests
{
	private const string AdaId = "auth0|ada";

	private const string CustomRolesClaim = "https://articlesite.com/roles";

	private const string MyBlogRolesClaim = "https://myblog/roles";

	private const string ArticlesRolesClaim = "https://articles/roles";

	private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

	private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

	private static readonly TimeSpan Never = TimeSpan.FromHours(1);

	public static TheoryData<string> UnconfirmedAtSignInCases => new()
	{
		"admin role removed in Auth0",
		"admin role only in the custom claim and none in Auth0",
		"admin role in the myblog claim and only Author in Auth0",
		"admin role in a JSON array in the articles claim and only Author in Auth0",
		"lookup throws",
		"no user id"
	};

	public static TheoryData<string> ChangedDuringSessionCases => new()
	{
		"admin role removed in Auth0",
		"admin role only in the custom claim and none in Auth0",
		"lookup throws",
		"no user id"
	};

	public static TheoryData<string> ConfirmedUserCases => new()
	{
		"admin role claim and Admin in Auth0",
		"lower-case admin in the myblog claim and Admin in Auth0"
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
	[MemberData(nameof(UnconfirmedAtSignInCases))]
	public async Task SetAuthenticationState_WhenAuth0DoesNotConfirmTheUser_StartsTheCircuitSignedOut(string scenario)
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
			"admin role in the myblog claim and only Author in Auth0" => (
				[new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(MyBlogRolesClaim, "Admin")],
				new FakeAuth0(AdaId, ["Author"])),
			"admin role in a JSON array in the articles claim and only Author in Auth0" => (
				[new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ArticlesRolesClaim, "[\"Author\",\"Admin\"]")],
				new FakeAuth0(AdaId, ["Author"])),
			"lookup throws" => (
				[new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")],
				FakeAuth0.Throwing("Not found")),
			_ => (
				[new Claim(ClaimTypes.Role, "Admin")],
				new FakeAuth0(AdaId, ["Admin"]))
		};
		using var provider = NewProvider(auth0, Never);
		SetUser(provider, claims);

		// Act
		var state = await provider.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeFalse();
	}

	[Theory]
	[MemberData(nameof(ChangedDuringSessionCases))]
	public async Task SetAuthenticationState_WhenAuth0NoLongerConfirmsTheUser_SignsTheCircuitOutWithinTheInterval(
		string scenario)
	{
		// Arrange
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		using var provider = NewProvider(auth0, Interval);
		var signedOut = WaitForSignOut(provider);
		switch (scenario)
		{
			case "admin role only in the custom claim and none in Auth0":
				SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(CustomRolesClaim, "Admin")]);
				break;
			case "no user id":
				// The sign-in check never hands the circuit a user without an id, so only the base class's own setter,
				// which skips that check, puts one in front of the 5-minute check.
				((ServerAuthenticationStateProvider)provider).SetAuthenticationState(Task.FromResult(
					new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
						[new Claim(ClaimTypes.Role, "Admin")], "Auth0")))));
				break;
			default:
				SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
				break;
		}

		var signedIn = await provider.GetAuthenticationStateAsync();

		// Act
		switch (scenario)
		{
			case "admin role removed in Auth0":
				auth0.ListRoles(["Author"]);
				break;
			case "admin role only in the custom claim and none in Auth0":
				auth0.ListRoles([]);
				break;
			case "lookup throws":
				auth0.Fail("Not found");
				break;
		}

		var changedState = await signedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var currentState = await provider.GetAuthenticationStateAsync();

		// Assert
		ArticleAuthorizationService.IsInRole(signedIn.User, "Admin").Should().BeTrue();
		changedState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(changedState.User, "Admin").Should().BeFalse();
		currentState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(currentState.User, "Admin").Should().BeFalse();
	}

	[Theory]
	[MemberData(nameof(ConfirmedUserCases))]
	public async Task SetAuthenticationState_WhenAuth0StillListsTheUsersRoles_KeepsTheCircuitSignedIn(string scenario)
	{
		// Arrange
		var roleClaim = scenario == "admin role claim and Admin in Auth0"
			? new Claim(ClaimTypes.Role, "Admin")
			: new Claim(MyBlogRolesClaim, "admin");
		var auth0 = new FakeAuth0(AdaId, ["Admin", "Author"]);
		using var provider = NewProvider(auth0, Interval);
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), roleClaim]);
		var changes = 0;
		provider.AuthenticationStateChanged += _ => Interlocked.Increment(ref changes);

		// Act
		await auth0.WaitForLookupsAsync(3).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var state = await provider.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeTrue();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeTrue();
		changes.Should().Be(0);
	}

	[Fact]
	public async Task SetAuthenticationState_WhenAuth0DoesNotAnswerInTime_StartsTheCircuitSignedOut()
	{
		// Arrange: Auth0 never answers, so only the sign-in check's own time limit can end the wait.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.Hang();
		using var provider = NewProvider(auth0, Never, signInTimeout: TimeSpan.FromMilliseconds(100));
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);

		// Act
		var state = await provider.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeFalse();
	}

	[Fact]
	public async Task SetAuthenticationState_WhenCalledOnTheProviderItself_ConfirmsTheUserWithAuth0()
	{
		// Arrange: Auth0 lists no Role for Ada, whose cookie still says Admin. The call goes through the provider's own
		// type, not the interface Blazor uses, so it must be checked all the same.
		var auth0 = new FakeAuth0(AdaId, []);
		using var provider = NewProvider(auth0, Never);
		var user = new ClaimsPrincipal(new ClaimsIdentity(
			[new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")], "Auth0"));

		// Act
		provider.SetAuthenticationState(Task.FromResult(new AuthenticationState(user)));
		var state = await provider.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeFalse();
	}

	[Fact]
	public async Task SetAuthenticationState_WhenAuth0RemovesTheRoleBetweenTwoCircuits_StartsTheSecondSignedOut()
	{
		// Arrange
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		using var first = NewProvider(auth0, Never);
		using var second = NewProvider(auth0, Never);
		Claim[] claims = [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")];
		SetUser(first, claims);
		var firstState = await first.GetAuthenticationStateAsync();

		// Act
		auth0.ListRoles(["Author"]);
		SetUser(second, claims);
		var secondState = await second.GetAuthenticationStateAsync();

		// Assert
		firstState.User.IsInRole("Admin").Should().BeTrue();
		secondState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(secondState.User, "Admin").Should().BeFalse();
	}

	[Theory]
	[MemberData(nameof(RoleMappingCases))]
	public async Task GetAuthenticationStateAsync_WhenCircuitUserHasRoleClaims_MapsEachRoleOnce(
		Claim[] roleClaims, string[] expectedRoles)
	{
		// Arrange
		using var provider = NewProvider(new FakeAuth0("auth0|12345", expectedRoles), Never);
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
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		var loggerFactory = new RecordingLoggerFactory();
		using var provider = NewProvider(auth0, Interval, loggerFactory);
		var signedOut = WaitForSignOut(provider);
		SetUser(provider, [
			new Claim(ClaimTypes.NameIdentifier, AdaId),
			new Claim(ClaimTypes.Name, "Ada Lovelace"),
			new Claim(ClaimTypes.Email, "ada@example.com"),
			new Claim(ClaimTypes.Role, "Admin")
		]);
		await provider.GetAuthenticationStateAsync();

		// Act
		switch (scenario)
		{
			case "still valid":
				await auth0.WaitForLookupsAsync(2).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
				break;
			case "no roles in Auth0":
				auth0.ListRoles([]);
				await signedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
				break;
			default:
				auth0.Fail("Not found: /api/v2/users/auth0|ada/roles");
				await signedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
				break;
		}

		// Assert
		foreach (var entry in loggerFactory.Entries)
		{
			entry.Should().NotContainAny("auth0|ada", "Ada Lovelace", "ada@example.com", "Admin");
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(59)]
	public async Task SetAuthenticationState_SecondSignInWithinAMinute_AsksAuth0Once(int secondsLater)
	{
		// Arrange
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		var clock = new FakeClock();
		var signInRoles = new Auth0SignInRolesCache(clock);
		using var first = NewProvider(auth0, Never, signInRoles: signInRoles);
		using var second = NewProvider(auth0, Never, signInRoles: signInRoles);
		SetUser(first, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		await first.GetAuthenticationStateAsync();
		clock.Advance(TimeSpan.FromSeconds(secondsLater));

		// Act
		SetUser(second, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		var state = await second.GetAuthenticationStateAsync();

		// Assert
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeTrue();
		auth0.Lookups.Should().Be(1);
	}

	[Fact]
	public async Task SetAuthenticationState_SignInAMinuteAfterTheLastLookup_AsksAuth0Again()
	{
		// Arrange
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		var clock = new FakeClock();
		var signInRoles = new Auth0SignInRolesCache(clock);
		using var first = NewProvider(auth0, Never, signInRoles: signInRoles);
		using var second = NewProvider(auth0, Never, signInRoles: signInRoles);
		SetUser(first, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		await first.GetAuthenticationStateAsync();
		auth0.ListRoles([]);
		clock.Advance(TimeSpan.FromSeconds(60));

		// Act
		SetUser(second, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		var state = await second.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeFalse();
		auth0.Lookups.Should().Be(2);
	}

	[Theory]
	[InlineData("admin role removed in Auth0")]
	[InlineData("lookup throws")]
	public async Task SetAuthenticationState_AfterRevalidationFailedToConfirmTheUser_StartsTheNextCircuitSignedOut(
		string scenario)
	{
		// Arrange
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		var signInRoles = new Auth0SignInRolesCache(new FakeClock());
		using var first = NewProvider(auth0, Interval, signInRoles: signInRoles);
		using var second = NewProvider(auth0, Never, signInRoles: signInRoles);
		var signedOut = WaitForSignOut(first);
		SetUser(first, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		(await first.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated.Should().BeTrue();
		if (scenario == "lookup throws")
		{
			auth0.Fail("Not found");
		}
		else
		{
			auth0.ListRoles([]);
		}

		await signedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Act
		SetUser(second, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		var state = await second.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeFalse();
	}

	[Fact]
	public async Task SetAuthenticationState_AfterASignInLookupFailed_AsksAuth0Again()
	{
		// Arrange
		var auth0 = FakeAuth0.Throwing("Not found");
		var signInRoles = new Auth0SignInRolesCache(new FakeClock());
		using var first = NewProvider(auth0, Never, signInRoles: signInRoles);
		using var second = NewProvider(auth0, Never, signInRoles: signInRoles);
		SetUser(first, [new Claim(ClaimTypes.NameIdentifier, AdaId)]);
		(await first.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated.Should().BeFalse();
		auth0.Recover();

		// Act
		SetUser(second, [new Claim(ClaimTypes.NameIdentifier, AdaId)]);
		var state = await second.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeTrue();
		auth0.Lookups.Should().Be(2);
	}

	private static Auth0RevalidatingAuthenticationStateProvider NewProvider(
		FakeAuth0 auth0,
		TimeSpan interval,
		RecordingLoggerFactory? loggerFactory = null,
		TimeSpan? signInTimeout = null,
		Auth0SignInRolesCache? signInRoles = null) =>
		new(loggerFactory ?? new RecordingLoggerFactory(), auth0, signInRoles ?? new Auth0SignInRolesCache(new FakeClock()),
			interval, signInTimeout ?? WaitLimit);

	private static void SetUser(Auth0RevalidatingAuthenticationStateProvider provider, Claim[] claims)
	{
		var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "Auth0"));
		((IHostEnvironmentAuthenticationStateProvider)provider)
			.SetAuthenticationState(Task.FromResult(new AuthenticationState(user)));
	}

	private static Task<AuthenticationState> WaitForSignOut(AuthenticationStateProvider provider)
	{
		var signedOut = new TaskCompletionSource<AuthenticationState>(TaskCreationOptions.RunContinuationsAsynchronously);
		provider.AuthenticationStateChanged += async task =>
		{
			var state = await task;
			if (state.User.Identity?.IsAuthenticated != true)
			{
				signedOut.TrySetResult(state);
			}
		};
		return signedOut.Task;
	}

	/// <summary>
	///     Auth0 at the system's edge: lists Roles only for the one user it knows, and throws for any other id, as the
	///     Management API does for a user it doesn't have.
	/// </summary>
	private sealed class FakeAuth0 : IManagementApiClientFactory
	{
		private readonly IManagementApiClient client = Substitute.For<IManagementApiClient>();

		private int lookups;

		private volatile string[] roles;

		private volatile string? failure;

		private volatile bool hang;

		public FakeAuth0(string userId, string[] roles, string? failure = null)
		{
			this.roles = roles;
			this.failure = failure;
			var userRoles = Substitute.For<UserRolesClient>();
			userRoles.ListAsync(Arg.Any<string>(), Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
					Arg.Any<CancellationToken>())
				.Returns(callInfo =>
				{
					CountLookup();
					if (hang)
					{
						return NeverAnswerAsync(callInfo.ArgAt<CancellationToken>(3));
					}

					if (this.failure is not null || callInfo.ArgAt<string>(0) != userId)
					{
						throw new InvalidOperationException(this.failure ?? "Not found");
					}

					return Task.FromResult<Pager<Role>>(
						new FakePager<Role>([.. this.roles.Select((name, i) => new Role { Id = $"rol_{i}", Name = name })]));
				});
			var users = Substitute.For<IUsersClient>();
			users.Roles.Returns(userRoles);
			client.Users.Returns(users);
		}

		public int Lookups => Volatile.Read(ref lookups);

		public static FakeAuth0 Throwing(string message) => new(AdaId, [], message);

		public void ListRoles(string[] newRoles) => roles = newRoles;

		public void Fail(string message) => failure = message;

		public void Recover() => failure = null;

		/// <summary>
		///     Auth0 stops answering; a lookup waits until its cancellation token fires, as an HTTP call does.
		/// </summary>
		public void Hang() => hang = true;

		public Task<IManagementApiClient> CreateAsync(CancellationToken cancellationToken) => Task.FromResult(client);

		public async Task WaitForLookupsAsync(int count)
		{
			while (Volatile.Read(ref lookups) < count)
			{
				await Task.Delay(10);
			}
		}

		private void CountLookup() => Interlocked.Increment(ref lookups);

		private static async Task<Pager<Role>> NeverAnswerAsync(CancellationToken cancellationToken)
		{
			await Task.Delay(Timeout.Infinite, cancellationToken);
			throw new InvalidOperationException("Unreachable: the delay never ends without cancellation.");
		}
	}

	/// <summary>
	///     A clock that moves only when the test moves it.
	/// </summary>
	private sealed class FakeClock : TimeProvider
	{
		private DateTimeOffset now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

		public override DateTimeOffset GetUtcNow() => now;

		public void Advance(TimeSpan by) => now += by;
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

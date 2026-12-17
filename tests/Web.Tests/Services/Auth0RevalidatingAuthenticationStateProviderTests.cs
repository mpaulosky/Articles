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

	private const string BobId = "auth0|bob";

	private const string CustomRolesClaim = "https://articlesite.com/roles";

	private const string MyBlogRolesClaim = "https://myblog/roles";

	private const string ArticlesRolesClaim = "https://articles/roles";

	private const string SessionExpiresClaim = "https://articlesite.com/session_expires_utc";

	/// <summary>
	///     14 days after <see cref="FakeClock" />'s start, so no test signs out for an expiry it doesn't set up.
	/// </summary>
	private const string UnexpiredSession = "2026-12-30T12:00:00.0000000+00:00";

	/// <summary>
	///     The words every log entry for a check that got no free lookup slot carries, at sign-in and at revalidation.
	/// </summary>
	private const string NoFreeSlotEntry = "no free lookup slot";

	/// <summary>
	///     The words only the log entry of a revalidation that got no free lookup slot and kept the circuit carries.
	/// </summary>
	private const string KeptCircuitEntry = "keeping the circuit";

	/// <summary>
	///     The words only the log entry of the revalidation that signs the circuit out carries, as the third in a row
	///     that got no free lookup slot.
	/// </summary>
	private const string NoFreeSlotCapEntry = "three times in a row";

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

	public static TheoryData<string> LoggingCases => new()
	{
		"still valid", "no roles in Auth0", "lookup throws", "no free lookup slot",
		"no free lookup slot three revalidations in a row", "user blocked", "session expired"
	};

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
						[new Claim(ClaimTypes.Role, "Admin"), new Claim(SessionExpiresClaim, UnexpiredSession)],
						"Auth0")))));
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
			[
				new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin"),
				new Claim(SessionExpiresClaim, UnexpiredSession)
			],
			"Auth0"));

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
		var roleLookups = scenario is "no free lookup slot" or "no free lookup slot three revalidations in a row"
			? new Auth0RoleLookups(1, TimeSpan.FromMilliseconds(100), WaitLimit)
			: new Auth0RoleLookups();
		var clock = new FakeClock();
		using var provider = NewProvider(auth0, Interval, loggerFactory, roleLookups: roleLookups, clock: clock);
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
			case "no free lookup slot":
				// Another circuit's lookup, for another user, holds the one slot until one of Ada's revalidations got
				// no free slot.
				auth0.ListRoles(BobId, ["Author"]);
				auth0.Hold(BobId);
				using (var other = NewProvider(auth0, Never, roleLookups: roleLookups))
				{
					SetUser(other, [new Claim(ClaimTypes.NameIdentifier, BobId), new Claim(ClaimTypes.Role, "Author")]);
					await loggerFactory.WaitForEntryAsync(NoFreeSlotEntry)
						.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
					auth0.Release();
				}

				break;
			case "no free lookup slot three revalidations in a row":
				// Another circuit's lookup, for another user, holds the one slot until Ada's circuit is signed out.
				auth0.ListRoles(BobId, ["Author"]);
				auth0.Hold(BobId);
				using (var other = NewProvider(auth0, Never, roleLookups: roleLookups))
				{
					SetUser(other, [new Claim(ClaimTypes.NameIdentifier, BobId), new Claim(ClaimTypes.Role, "Author")]);
					await signedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
					auth0.Release();
				}

				break;
			case "user blocked":
				auth0.Block(true);
				await signedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
				break;
			case "session expired":
				// 14 days on, the clock reads the expiry of the claim SetUser gave Ada.
				clock.Advance(TimeSpan.FromDays(14));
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

	[Fact]
	public async Task SetAuthenticationState_TwoCircuitsSignInAtOnce_AsksAuth0Once()
	{
		// Arrange: a page load's two circuits check the same user while Auth0 has not yet answered the first.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.Hold();
		var signInRoles = new Auth0SignInRolesCache(new FakeClock());
		var roleLookups = new Auth0RoleLookups();
		using var first = NewProvider(auth0, Never, signInRoles: signInRoles, roleLookups: roleLookups);
		using var second = NewProvider(auth0, Never, signInRoles: signInRoles, roleLookups: roleLookups);
		Claim[] claims = [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")];

		// Act
		SetUser(first, claims);
		await auth0.WaitForLookupsAsync(1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		SetUser(second, claims);
		auth0.Release();
		var firstState = await first.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var secondState = await second.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		ArticleAuthorizationService.IsInRole(firstState.User, "Admin").Should().BeTrue();
		ArticleAuthorizationService.IsInRole(secondState.User, "Admin").Should().BeTrue();
		auth0.Lookups.Should().Be(1);
	}

	[Fact]
	public async Task SetAuthenticationState_WhenALookupSharedByTwoCircuitsFails_StartsBothSignedOutAndAsksAgainNext()
	{
		// Arrange
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.Hold();
		var signInRoles = new Auth0SignInRolesCache(new FakeClock());
		var roleLookups = new Auth0RoleLookups();
		using var first = NewProvider(auth0, Never, signInRoles: signInRoles, roleLookups: roleLookups);
		using var second = NewProvider(auth0, Never, signInRoles: signInRoles, roleLookups: roleLookups);
		using var third = NewProvider(auth0, Never, signInRoles: signInRoles, roleLookups: roleLookups);
		Claim[] claims = [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")];
		SetUser(first, claims);
		await auth0.WaitForLookupsAsync(1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		SetUser(second, claims);

		// Act
		auth0.Fail("Not found");
		auth0.Release();
		var firstState = await first.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var secondState = await second.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var lookupsWhileFailing = auth0.Lookups;
		auth0.Recover();
		SetUser(third, claims);
		var thirdState = await third.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		firstState.User.Identity!.IsAuthenticated.Should().BeFalse();
		secondState.User.Identity!.IsAuthenticated.Should().BeFalse();
		lookupsWhileFailing.Should().Be(1);
		ArticleAuthorizationService.IsInRole(thirdState.User, "Admin").Should().BeTrue();
		auth0.Lookups.Should().Be(2);
	}

	[Fact]
	public async Task SetAuthenticationState_WhenOneCircuitSharingALookupTimesOut_StillConfirmsTheOther()
	{
		// Arrange: the first circuit gives up after 100 ms, while the lookup it started is still held.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.Hold();
		var signInRoles = new Auth0SignInRolesCache(new FakeClock());
		var roleLookups = new Auth0RoleLookups();
		using var first = NewProvider(auth0, Never, signInTimeout: TimeSpan.FromMilliseconds(100),
			signInRoles: signInRoles, roleLookups: roleLookups);
		using var second = NewProvider(auth0, Never, signInTimeout: WaitLimit, signInRoles: signInRoles,
			roleLookups: roleLookups);
		Claim[] claims = [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")];
		SetUser(first, claims);
		await auth0.WaitForLookupsAsync(1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		SetUser(second, claims);

		// Act
		var firstState = await first.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		auth0.Release();
		var secondState = await second.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		firstState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(secondState.User, "Admin").Should().BeTrue();
		auth0.Lookups.Should().Be(1);
	}

	[Fact]
	public async Task SetAuthenticationState_ManyUsersSignInAtOnce_AsksAuth0AtMostFourAtATime()
	{
		// Arrange: six users, each with a Role of their own, so another user's answer can't confirm anyone.
		string[] userIds = ["auth0|u1", "auth0|u2", "auth0|u3", "auth0|u4", "auth0|u5", "auth0|u6"];
		string[] roles = ["Role1", "Role2", "Role3", "Role4", "Role5", "Role6"];
		var auth0 = new FakeAuth0(userIds[0], [roles[0]]);
		for (var i = 1; i < userIds.Length; i++)
		{
			auth0.ListRoles(userIds[i], [roles[i]]);
		}

		auth0.Hold();
		var roleLookups = new Auth0RoleLookups();
		var providers = userIds.Select(_ => NewProvider(auth0, Never, roleLookups: roleLookups)).ToList();

		try
		{
			// Act
			for (var i = 0; i < userIds.Length; i++)
			{
				SetUser(providers[i],
					[new Claim(ClaimTypes.NameIdentifier, userIds[i]), new Claim(ClaimTypes.Role, roles[i])]);
			}

			await auth0.WaitForRunningAsync(4).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
			await GiveChecksTimeToStartAsync();
			var runningWhileHeld = auth0.Running;
			auth0.Release();
			var states = new List<AuthenticationState>();
			foreach (var provider in providers)
			{
				states.Add(await provider.GetAuthenticationStateAsync()
					.WaitAsync(WaitLimit, TestContext.Current.CancellationToken));
			}

			// Assert
			runningWhileHeld.Should().Be(4);
			for (var i = 0; i < userIds.Length; i++)
			{
				ArticleAuthorizationService.IsInRole(states[i].User, roles[i]).Should().BeTrue();
			}

			auth0.Lookups.Should().Be(6);
			auth0.MostRunningAtOnce.Should().Be(4);
		}
		finally
		{
			foreach (var provider in providers)
			{
				((IDisposable)provider).Dispose();
			}
		}
	}

	[Fact]
	public async Task SetAuthenticationState_WhenNoLookupSlotFreesUpInTimeAtSignIn_StartsTheCircuitSignedOut()
	{
		// Arrange: one slot, which Ada's held lookup takes.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.ListRoles(BobId, ["Author"]);
		var roleLookups = new Auth0RoleLookups(1, TimeSpan.FromMilliseconds(100), WaitLimit);
		using var ada = NewProvider(auth0, Never, roleLookups: roleLookups);
		using var bob = NewProvider(auth0, Never, roleLookups: roleLookups);
		Claim[] adaClaims = [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")];
		Claim[] bobClaims = [new Claim(ClaimTypes.NameIdentifier, BobId), new Claim(ClaimTypes.Role, "Author")];

		// Act
		auth0.Hold(AdaId);
		SetUser(ada, adaClaims);
		await auth0.WaitForLookupsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobLookupsBefore = auth0.LookupsFor(BobId);
		SetUser(bob, bobClaims);
		var bobState = await bob.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobLookupsWhileTheSlotWasHeld = auth0.LookupsFor(BobId) - bobLookupsBefore;
		auth0.Release();

		// Assert
		bobState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(bobState.User, "Author").Should().BeFalse();
		bobLookupsWhileTheSlotWasHeld.Should().Be(0);
	}

	[Fact]
	public async Task
		SetAuthenticationState_WhenNoLookupSlotFreesUpInTimeAtRevalidation_KeepsTheCircuitAndAsksAuth0Again()
	{
		// Arrange: one slot. Bob's circuit is signed in as Author and revalidates every Interval.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.ListRoles(BobId, ["Author"]);
		var roleLookups = new Auth0RoleLookups(1, TimeSpan.FromMilliseconds(100), WaitLimit);
		var bobLog = new RecordingLoggerFactory();
		using var ada = NewProvider(auth0, Never, roleLookups: roleLookups);
		using var bob = NewProvider(auth0, Interval, bobLog, roleLookups: roleLookups);
		SetUser(bob, [new Claim(ClaimTypes.NameIdentifier, BobId), new Claim(ClaimTypes.Role, "Author")]);
		ArticleAuthorizationService.IsInRole((await bob.GetAuthenticationStateAsync()).User, "Author")
			.Should().BeTrue();
		var bobSignedOut = WaitForSignOut(bob);
		var bobStateChanges = 0;
		bob.AuthenticationStateChanged += _ => Interlocked.Increment(ref bobStateChanges);

		// Act: Ada's held sign-in lookup takes the slot, and two of Bob's revalidations in a row get none in time.
		auth0.Hold(AdaId);
		SetUser(ada, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		await auth0.WaitForLookupsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobLookupsBefore = auth0.LookupsFor(BobId);

		// The second entry comes an Interval and a slot wait after the first: long enough for a sign-out that
		// followed the first to reach the circuit, and the read ends before a third in a row, which would sign Bob out.
		await Task.WhenAny(bobLog.WaitForEntriesAsync(NoFreeSlotEntry, 2), bobSignedOut)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobStateWhileHeld = await bob.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobStateChangesWhileHeld = Volatile.Read(ref bobStateChanges);
		var bobLookupsWhileHeld = auth0.LookupsFor(BobId) - bobLookupsBefore;

		// The slot frees, and Auth0 no longer lists Bob's Role: the next revalidation has to ask it to find out.
		auth0.ListRoles(BobId, []);
		auth0.Release();
		var bobStateAfterRelease = await bobSignedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobLookupsAfterRelease = auth0.LookupsFor(BobId) - bobLookupsBefore;

		// Assert
		bobStateWhileHeld.User.Identity!.IsAuthenticated.Should().BeTrue();
		ArticleAuthorizationService.IsInRole(bobStateWhileHeld.User, "Author").Should().BeTrue();
		bobStateChangesWhileHeld.Should().Be(0);
		bobLookupsWhileHeld.Should().Be(0);
		bobStateAfterRelease.User.Identity!.IsAuthenticated.Should().BeFalse();
		bobLookupsAfterRelease.Should().BeGreaterThanOrEqualTo(1);
	}

	[Fact]
	public async Task
		SetAuthenticationState_WhenNoLookupSlotFreesUpForThreeRevalidationsInARow_SignsTheCircuitOutAtTheThird()
	{
		// Arrange: one slot. Bob's circuit is signed in as Author and revalidates every Interval.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.ListRoles(BobId, ["Author"]);
		var roleLookups = new Auth0RoleLookups(1, TimeSpan.FromMilliseconds(100), WaitLimit);
		var bobLog = new RecordingLoggerFactory();
		using var ada = NewProvider(auth0, Never, roleLookups: roleLookups);
		using var bob = NewProvider(auth0, Interval, bobLog, roleLookups: roleLookups);
		SetUser(bob, [new Claim(ClaimTypes.NameIdentifier, BobId), new Claim(ClaimTypes.Role, "Author")]);
		ArticleAuthorizationService.IsInRole((await bob.GetAuthenticationStateAsync()).User, "Author")
			.Should().BeTrue();
		var bobSignedOut = WaitForSignOut(bob);
		var bobStateChanges = 0;
		bob.AuthenticationStateChanged += _ => Interlocked.Increment(ref bobStateChanges);

		// Act: Ada's held sign-in lookup takes the slot and keeps it until Bob is signed out. Each "keeping the
		// circuit" entry in Bob's log is one revalidation that got no slot in time and kept the circuit.
		auth0.Hold(AdaId);
		SetUser(ada, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		await auth0.WaitForLookupsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobLookupsBefore = auth0.LookupsFor(BobId);
		await Task.WhenAny(bobLog.WaitForEntriesAsync(KeptCircuitEntry, 2), bobSignedOut)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobStateAfterTwo = await bob.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobStateChangesAfterTwo = Volatile.Read(ref bobStateChanges);

		var bobStateAtSignOut = await bobSignedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var keptEntriesAtSignOut = bobLog.Count(KeptCircuitEntry);
		var capEntriesAtSignOut = bobLog.Count(NoFreeSlotCapEntry);
		var bobLookupsWhileHeld = auth0.LookupsFor(BobId) - bobLookupsBefore;
		auth0.Release();

		// Assert
		bobStateAfterTwo.User.Identity!.IsAuthenticated.Should().BeTrue();
		ArticleAuthorizationService.IsInRole(bobStateAfterTwo.User, "Author").Should().BeTrue();
		bobStateChangesAfterTwo.Should().Be(0);
		keptEntriesAtSignOut.Should().Be(2);
		capEntriesAtSignOut.Should().Be(1);
		bobStateAtSignOut.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(bobStateAtSignOut.User, "Author").Should().BeFalse();
		bobLookupsWhileHeld.Should().Be(0);
	}

	[Fact]
	public async Task SetAuthenticationState_WhenAuth0AnswersARevalidationBetweenNoFreeLookupSlots_KeepsTheCircuit()
	{
		// Arrange: one slot. Bob's circuit is signed in as Author, which Auth0 lists throughout, and revalidates
		// every Interval.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.ListRoles(BobId, ["Author"]);
		var roleLookups = new Auth0RoleLookups(1, TimeSpan.FromMilliseconds(100), WaitLimit);
		var bobLog = new RecordingLoggerFactory();
		using var ada = NewProvider(auth0, Never, roleLookups: roleLookups);
		using var adaAgain = NewProvider(auth0, Never, roleLookups: roleLookups);
		using var bob = NewProvider(auth0, Interval, bobLog, roleLookups: roleLookups);
		Claim[] adaClaims = [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")];
		SetUser(bob, [new Claim(ClaimTypes.NameIdentifier, BobId), new Claim(ClaimTypes.Role, "Author")]);
		ArticleAuthorizationService.IsInRole((await bob.GetAuthenticationStateAsync()).User, "Author")
			.Should().BeTrue();
		var bobSignedOut = WaitForSignOut(bob);
		var bobStateChanges = 0;
		bob.AuthenticationStateChanged += _ => Interlocked.Increment(ref bobStateChanges);

		// Act: Ada's held sign-in lookup takes the slot until two of Bob's revalidations in a row kept the circuit.
		auth0.Hold(AdaId);
		SetUser(ada, adaClaims);
		await auth0.WaitForLookupsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await Task.WhenAny(bobLog.WaitForEntriesAsync(KeptCircuitEntry, 2), bobSignedOut)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// The slot frees, and Auth0 answers at least one more of Bob's revalidations.
		var bobLookupsBeforeRelease = auth0.LookupsFor(BobId);
		auth0.Release();
		await auth0.WaitForLookupsAsync(BobId, bobLookupsBeforeRelease + 1)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// A fresh sign-in of Ada's holds the slot again, until two more of Bob's revalidations kept the circuit, or
		// one signed him out.
		auth0.Hold(AdaId);
		SetUser(adaAgain, adaClaims);
		await auth0.WaitForLookupsAsync(AdaId, 2).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await Task.WhenAny(bobLog.WaitForEntriesAsync(KeptCircuitEntry, 4), bobSignedOut)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobState = await bob.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var bobStateChangesAtTheEnd = Volatile.Read(ref bobStateChanges);
		var capEntries = bobLog.Count(NoFreeSlotCapEntry);
		auth0.Release();

		// Assert
		bobState.User.Identity!.IsAuthenticated.Should().BeTrue();
		ArticleAuthorizationService.IsInRole(bobState.User, "Author").Should().BeTrue();
		bobStateChangesAtTheEnd.Should().Be(0);
		capEntries.Should().Be(0);
	}

	[Fact]
	public async Task
		SetAuthenticationState_AfterRevalidationGotNoFreeLookupSlot_DoesNotReuseTheCachedLookupAtTheNextSignIn()
	{
		// Arrange: one slot and one sign-in cache, on a clock that stands still, for Ada's two circuits. Her first
		// circuit signed in as Admin, which put her lookup in the cache, and revalidates every Interval.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.ListRoles(BobId, ["Author"]);
		var signInRoles = new Auth0SignInRolesCache(new FakeClock());
		var roleLookups = new Auth0RoleLookups(1, TimeSpan.FromMilliseconds(100), WaitLimit);
		var firstLog = new RecordingLoggerFactory();
		using var first = NewProvider(auth0, Interval, firstLog, signInRoles: signInRoles, roleLookups: roleLookups);
		using var second = NewProvider(auth0, Never, signInRoles: signInRoles, roleLookups: roleLookups);
		using var bob = NewProvider(auth0, Never, roleLookups: roleLookups);
		Claim[] adaClaims = [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")];
		SetUser(first, adaClaims);
		ArticleAuthorizationService.IsInRole((await first.GetAuthenticationStateAsync()).User, "Admin")
			.Should().BeTrue();

		// Bob's held sign-in lookup takes the slot, and at least one of Ada's revalidations gets none in time.
		auth0.Hold(BobId);
		SetUser(bob, [new Claim(ClaimTypes.NameIdentifier, BobId), new Claim(ClaimTypes.Role, "Author")]);
		await auth0.WaitForLookupsAsync(BobId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await firstLog.WaitForEntryAsync(NoFreeSlotEntry).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Act: the slot is still held.
		SetUser(second, adaClaims);
		var secondState = await second.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		auth0.Release();

		// Assert
		secondState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(secondState.User, "Admin").Should().BeFalse();
	}

	[Theory]
	[InlineData("lookup throws")]
	[InlineData("lookup hangs past its time limit")]
	public async Task SetAuthenticationState_AfterALookupFailsOrHangsPastItsLimit_FreesItsSlotForTheNextUser(
		string scenario)
	{
		// Arrange: one slot, and a lookup may run for 100 ms at most.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.ListRoles(BobId, ["Author"]);
		var roleLookups = new Auth0RoleLookups(1, TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100));
		using var ada = NewProvider(auth0, Never, signInTimeout: TimeSpan.FromSeconds(1), roleLookups: roleLookups);
		using var bob = NewProvider(auth0, Never, roleLookups: roleLookups);
		if (scenario == "lookup throws")
		{
			auth0.Fail("Not found");
		}
		else
		{
			auth0.Hang();
		}

		SetUser(ada, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		var adaState = await ada.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		auth0.Recover();

		// Act
		SetUser(bob, [new Claim(ClaimTypes.NameIdentifier, BobId), new Claim(ClaimTypes.Role, "Author")]);
		var bobState = await bob.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		adaState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(bobState.User, "Author").Should().BeTrue();
	}

	[Fact]
	public async Task SetAuthenticationState_WhenRevalidationStartsWhileALookupIsAlreadyAtAuth0_AsksAuth0AfreshOnceItEnds()
	{
		// Arrange: Ada's Roles are in one sign-in cache, so her revalidating circuit starts without a lookup, while
		// another circuit's sign-in lookup for her, sent before that, is still unanswered at Auth0.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		var signInRoles = new Auth0SignInRolesCache(new FakeClock());
		var roleLookups = new Auth0RoleLookups();
		using var earlier = NewProvider(auth0, Never, signInRoles: signInRoles, roleLookups: roleLookups);
		using var signingIn = NewProvider(auth0, Never, roleLookups: roleLookups);
		using var revalidating = NewProvider(auth0, Interval, signInRoles: signInRoles, roleLookups: roleLookups);
		Claim[] claims = [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")];
		SetUser(earlier, claims);
		await earlier.GetAuthenticationStateAsync().WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		auth0.Hold(AdaId);
		SetUser(signingIn, claims);
		await auth0.WaitForLookupsAsync(AdaId, 2).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Act: the revalidation starts after that lookup was sent, so its answer may be from before a Role was removed.
		// The revalidation waits for that lookup to end and then asks afresh.
		SetUser(revalidating, claims);
		var revalidatingState = await revalidating.GetAuthenticationStateAsync()
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var sentItsOwn = auth0.WaitForLookupsAsync(AdaId, 3);
		await Task.WhenAny(sentItsOwn, Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
		var lookupsWhileHeld = auth0.LookupsFor(AdaId);
		var runningWhileHeld = auth0.Running;
		auth0.Release();

		// Her later revalidations go on asking, so the count is only known to be 3 at the moment it gets there.
		await Task.WhenAny(sentItsOwn, Task.Delay(WaitLimit, TestContext.Current.CancellationToken));
		var lookupsReachedThreeAfterRelease = sentItsOwn.IsCompletedSuccessfully;

		// Assert
		ArticleAuthorizationService.IsInRole(revalidatingState.User, "Admin").Should().BeTrue();
		lookupsWhileHeld.Should().Be(2);
		runningWhileHeld.Should().Be(1);
		lookupsReachedThreeAfterRelease.Should().BeTrue();
	}

	[Fact]
	public async Task SetAuthenticationState_WhenAuth0MarksTheUserBlocked_StartsTheCircuitSignedOut()
	{
		// Arrange: Auth0 still lists Admin for Ada, whom an admin has blocked.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.Block(true);
		using var provider = NewProvider(auth0, Never);
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);

		// Act
		var state = await provider.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeFalse();
		auth0.LastUserReadParameters.Should().NotBeNull("the provider must have read the user from Auth0");
		auth0.LastUserReadParameters!.Fields.Should().Be(Optional<string?>.Of("blocked"));
		auth0.LastUserReadParameters.IncludeFields.Should().Be(Optional<bool?>.Of(true));
	}

	[Fact]
	public async Task SetAuthenticationState_WhenAuth0BlocksTheUserAfterSignIn_SignsTheCircuitOutWithinTheInterval()
	{
		// Arrange
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		using var provider = NewProvider(auth0, Interval);
		var signedOut = WaitForSignOut(provider);
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		var signedIn = await provider.GetAuthenticationStateAsync();

		// Act: Auth0 goes on listing Admin for her.
		auth0.Block(true);
		var changedState = await signedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var currentState = await provider.GetAuthenticationStateAsync();

		// Assert
		ArticleAuthorizationService.IsInRole(signedIn.User, "Admin").Should().BeTrue();
		changedState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(changedState.User, "Admin").Should().BeFalse();
		currentState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(currentState.User, "Admin").Should().BeFalse();
	}

	[Fact]
	public async Task SetAuthenticationState_SecondSignInWithinAMinuteOfABlockedLookup_StartsSignedOutAndAsksAuth0Once()
	{
		// Arrange
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.Block(true);
		var clock = new FakeClock();
		var signInRoles = new Auth0SignInRolesCache(clock);
		using var first = NewProvider(auth0, Never, signInRoles: signInRoles);
		using var second = NewProvider(auth0, Never, signInRoles: signInRoles);
		SetUser(first, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		var firstState = await first.GetAuthenticationStateAsync();
		clock.Advance(TimeSpan.FromSeconds(59));

		// Act
		SetUser(second, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);
		var state = await second.GetAuthenticationStateAsync();

		// Assert
		firstState.User.Identity!.IsAuthenticated.Should().BeFalse();
		state.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeFalse();
		auth0.Lookups.Should().Be(1);
		auth0.UserReads.Should().Be(1);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(null)]
	public async Task SetAuthenticationState_WhenAuth0DoesNotMarkTheUserBlocked_StartsTheCircuitSignedIn(bool? blocked)
	{
		// Arrange: Auth0 leaves the flag out for a user nobody ever blocked.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.Block(blocked);
		using var provider = NewProvider(auth0, Never);
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);

		// Act
		var state = await provider.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeTrue();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeTrue();
		auth0.UserReads.Should().Be(1);
	}

	[Fact]
	public async Task SetAuthenticationState_WhenAuth0FailsToReadTheUser_StartsTheCircuitSignedOut()
	{
		// Arrange: the Roles call answers, and the user read next to it throws.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		auth0.FailUserRead("Not found: /api/v2/users/auth0|ada");
		using var provider = NewProvider(auth0, Never);
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")]);

		// Act
		var state = await provider.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeFalse();
	}

	[Theory]
	[InlineData(1, true)]
	[InlineData(0, false)]
	[InlineData(-1, false)]
	public async Task SetAuthenticationState_WhenTheSessionExpiryIsNear_StartsSignedInOnlyBeforeIt(
		int secondsLeft, bool signedIn)
	{
		// Arrange: the provider's clock reads 2026-12-16T12:00:00Z.
		var expiry = secondsLeft switch
		{
			1 => "2026-12-16T12:00:01.0000000+00:00",
			0 => "2026-12-16T12:00:00.0000000+00:00",
			_ => "2026-12-16T11:59:59.0000000+00:00"
		};
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		using var provider = NewProvider(auth0, Never, clock: new FakeClock());
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")], [expiry]);

		// Act
		var state = await provider.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().Be(signedIn);
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().Be(signedIn);
	}

	[Theory]
	[InlineData("no expiry claim")]
	[InlineData("not a date")]
	[InlineData("two expiry claims, both in the future")]
	public async Task SetAuthenticationState_WhenTheSessionExpiryClaimIsMissingOrUnreadable_StartsTheCircuitSignedOut(
		string scenario)
	{
		// Arrange
		string[] expiries = scenario switch
		{
			"no expiry claim" => [],
			"not a date" => ["not a date"],
			_ => ["2026-12-30T12:00:00.0000000+00:00", "2026-12-31T12:00:00.0000000+00:00"]
		};
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		using var provider = NewProvider(auth0, Never);
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")], expiries);

		// Act
		var state = await provider.GetAuthenticationStateAsync();

		// Assert
		state.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(state.User, "Admin").Should().BeFalse();
	}

	[Fact]
	public async Task SetAuthenticationState_WhenTheSessionExpiresAfterSignIn_SignsTheCircuitOutWithinTheInterval()
	{
		// Arrange: the clock starts at 2026-12-16T12:00:00Z, 14 days before the expiry.
		var auth0 = new FakeAuth0(AdaId, ["Admin"]);
		var clock = new FakeClock();
		using var provider = NewProvider(auth0, Interval, clock: clock);
		var signedOut = WaitForSignOut(provider);
		SetUser(provider, [new Claim(ClaimTypes.NameIdentifier, AdaId), new Claim(ClaimTypes.Role, "Admin")],
			["2026-12-30T12:00:00.0000000+00:00"]);
		var signedIn = await provider.GetAuthenticationStateAsync();
		await auth0.WaitForLookupsAsync(2).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var stillSignedIn = await provider.GetAuthenticationStateAsync();

		// Act: the clock reaches exactly the expiry.
		clock.Advance(TimeSpan.FromDays(14));
		var changedState = await signedOut.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var currentState = await provider.GetAuthenticationStateAsync();

		// Assert
		ArticleAuthorizationService.IsInRole(signedIn.User, "Admin").Should().BeTrue();
		ArticleAuthorizationService.IsInRole(stillSignedIn.User, "Admin").Should().BeTrue();
		changedState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(changedState.User, "Admin").Should().BeFalse();
		currentState.User.Identity!.IsAuthenticated.Should().BeFalse();
		ArticleAuthorizationService.IsInRole(currentState.User, "Admin").Should().BeFalse();
	}

	private static Auth0RevalidatingAuthenticationStateProvider NewProvider(
		FakeAuth0 auth0,
		TimeSpan interval,
		RecordingLoggerFactory? loggerFactory = null,
		TimeSpan? signInTimeout = null,
		Auth0SignInRolesCache? signInRoles = null,
		Auth0RoleLookups? roleLookups = null,
		TimeProvider? clock = null) =>
		new(loggerFactory ?? new RecordingLoggerFactory(), auth0, signInRoles ?? new Auth0SignInRolesCache(new FakeClock()),
			roleLookups ?? new Auth0RoleLookups(), interval, signInTimeout ?? WaitLimit, clock ?? new FakeClock());

	/// <summary>
	///     Long enough for a check that has been set going to reach Auth0, when nothing holds it back.
	/// </summary>
	private static Task GiveChecksTimeToStartAsync() =>
		Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

	/// <summary>
	///     Hands the provider a user with these claims and one expiry claim per entry of
	///     <paramref name="sessionExpiries" />: <see cref="UnexpiredSession" /> alone when none are given.
	/// </summary>
	private static void SetUser(
		Auth0RevalidatingAuthenticationStateProvider provider, Claim[] claims, string[]? sessionExpiries = null)
	{
		var expiryClaims = (sessionExpiries ?? [UnexpiredSession])
			.Select(value => new Claim(SessionExpiresClaim, value));
		var user = new ClaimsPrincipal(new ClaimsIdentity([.. claims, .. expiryClaims], "Auth0"));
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
	///     Auth0 at the system's edge: lists Roles per user id and answers the user read, with the <c>blocked</c> flag,
	///     for the users it knows, and throws for any other id, as the Management API does for a user it doesn't have.
	/// </summary>
	private sealed class FakeAuth0 : IManagementApiClientFactory
	{
		private const string EveryUser = "*";

		private readonly IManagementApiClient client = Substitute.For<IManagementApiClient>();

		private readonly string firstUserId;

		private readonly ConcurrentDictionary<string, string[]> rolesByUser = new(StringComparer.Ordinal);

		private readonly ConcurrentDictionary<string, bool> blockedByUser = new(StringComparer.Ordinal);

		private readonly ConcurrentDictionary<string, int> lookupsByUser = new(StringComparer.Ordinal);

		private readonly ConcurrentDictionary<string, TaskCompletionSource> holds = new(StringComparer.Ordinal);

		private readonly Lock runningLock = new();

		private int lookups;

		private int userReads;

		private int running;

		private int mostRunningAtOnce;

		private volatile string? failure;

		private volatile string? userReadFailure;

		private volatile bool hang;

		private volatile GetUserRequestParameters? lastUserReadParameters;

		public FakeAuth0(string userId, string[] roles, string? failure = null)
		{
			firstUserId = userId;
			rolesByUser[userId] = roles;
			this.failure = failure;
			var userRoles = Substitute.For<UserRolesClient>();
			userRoles.ListAsync(Arg.Any<string>(), Arg.Any<ListUserRolesRequestParameters>(), Arg.Any<RequestOptions>(),
					Arg.Any<CancellationToken>())
				.Returns(callInfo => AnswerAsync(callInfo.ArgAt<string>(0), callInfo.ArgAt<CancellationToken>(3)));
			var users = Substitute.For<IUsersClient>();
			users.Roles.Returns(userRoles);
			users.GetAsync(Arg.Any<string>(), Arg.Any<GetUserRequestParameters>(), Arg.Any<RequestOptions>(),
					Arg.Any<CancellationToken>())
				.Returns(callInfo =>
				{
					lastUserReadParameters = callInfo.ArgAt<GetUserRequestParameters>(1);
					return new WithRawResponseTask<GetUserResponseContent>(
						ReadUserAsync(callInfo.ArgAt<string>(0), callInfo.ArgAt<CancellationToken>(3)));
				});
			client.Users.Returns(users);
		}

		/// <summary>How many lookups Auth0 got: one per Roles call, with the user read next to it counted in.</summary>
		public int Lookups => Volatile.Read(ref lookups);

		/// <summary>How many user reads Auth0 got.</summary>
		public int UserReads => Volatile.Read(ref userReads);

		/// <summary>The parameters of the last user read Auth0 got, or <see langword="null" /> before the first.</summary>
		public GetUserRequestParameters? LastUserReadParameters => lastUserReadParameters;

		/// <summary>How many lookups Auth0 is answering right now.</summary>
		public int Running => Volatile.Read(ref running);

		/// <summary>The most lookups Auth0 was ever answering at the same time.</summary>
		public int MostRunningAtOnce => Volatile.Read(ref mostRunningAtOnce);

		public static FakeAuth0 Throwing(string message) => new(AdaId, [], message);

		public int LookupsFor(string userId) => lookupsByUser.GetValueOrDefault(userId);

		public void ListRoles(string[] newRoles) => rolesByUser[firstUserId] = newRoles;

		public void ListRoles(string userId, string[] newRoles) => rolesByUser[userId] = newRoles;

		/// <summary>
		///     Sets the first user's <c>blocked</c> flag; <see langword="null" /> leaves it out of the user read's answer,
		///     as Auth0 does for a user nobody ever blocked.
		/// </summary>
		public void Block(bool? blocked)
		{
			if (blocked is { } flag)
			{
				blockedByUser[firstUserId] = flag;
			}
			else
			{
				blockedByUser.TryRemove(firstUserId, out _);
			}
		}

		public void Fail(string message) => failure = message;

		/// <summary>
		///     Only the user read throws from now on; the Roles call still answers.
		/// </summary>
		public void FailUserRead(string message) => userReadFailure = message;

		public void Recover()
		{
			failure = null;
			hang = false;
		}

		/// <summary>
		///     Auth0 stops answering; a lookup waits until its cancellation token fires, as an HTTP call does.
		/// </summary>
		public void Hang() => hang = true;

		/// <summary>
		///     Auth0 holds every lookup from now on until <see cref="Release" />; a held lookup ends when its
		///     cancellation token fires, as an HTTP call does.
		/// </summary>
		public void Hold() => Hold(EveryUser);

		/// <summary>
		///     Auth0 holds the lookups for one user id; the other users' lookups still answer.
		/// </summary>
		public void Hold(string userId) =>
			holds[userId] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <summary>
		///     Ends every hold: the held lookups answer, with whatever Auth0 lists or fails with by now.
		/// </summary>
		public void Release()
		{
			foreach (var userId in holds.Keys)
			{
				if (holds.TryRemove(userId, out var hold))
				{
					hold.SetResult();
				}
			}
		}

		public Task<IManagementApiClient> CreateAsync(CancellationToken cancellationToken) => Task.FromResult(client);

		public async Task WaitForLookupsAsync(int count)
		{
			while (Volatile.Read(ref lookups) < count)
			{
				await Task.Delay(10);
			}
		}

		public async Task WaitForLookupsAsync(string userId, int count)
		{
			while (LookupsFor(userId) < count)
			{
				await Task.Delay(10);
			}
		}

		public async Task WaitForRunningAsync(int count)
		{
			while (Running < count)
			{
				await Task.Delay(10);
			}
		}

		private async Task<Pager<Role>> AnswerAsync(string userId, CancellationToken cancellationToken)
		{
			Interlocked.Increment(ref lookups);
			lookupsByUser.AddOrUpdate(userId, 1, (_, count) => count + 1);
			lock (runningLock)
			{
				running++;
				mostRunningAtOnce = Math.Max(mostRunningAtOnce, running);
			}

			try
			{
				if (hang)
				{
					await Task.Delay(Timeout.Infinite, cancellationToken);
				}

				if (holds.TryGetValue(userId, out var hold) || holds.TryGetValue(EveryUser, out hold))
				{
					await hold.Task.WaitAsync(cancellationToken);
				}

				if (failure is not null || !rolesByUser.TryGetValue(userId, out var roles))
				{
					throw new InvalidOperationException(failure ?? "Not found");
				}

				return new FakePager<Role>([.. roles.Select((name, i) => new Role { Id = $"rol_{i}", Name = name })]);
			}
			finally
			{
				lock (runningLock)
				{
					running--;
				}
			}
		}

		/// <summary>
		///     The user read: held, hung and failed as the Roles call is, and part of the same lookup, so it isn't
		///     counted as one of its own.
		/// </summary>
		private async Task<WithRawResponse<GetUserResponseContent>> ReadUserAsync(
			string userId, CancellationToken cancellationToken)
		{
			Interlocked.Increment(ref userReads);
			if (hang)
			{
				await Task.Delay(Timeout.Infinite, cancellationToken);
			}

			if (holds.TryGetValue(userId, out var hold) || holds.TryGetValue(EveryUser, out hold))
			{
				await hold.Task.WaitAsync(cancellationToken);
			}

			if (failure is not null || userReadFailure is not null || !rolesByUser.ContainsKey(userId))
			{
				throw new InvalidOperationException(failure ?? userReadFailure ?? "Not found");
			}

			return new WithRawResponse<GetUserResponseContent>
			{
				Data = new GetUserResponseContent
				{
					Blocked = blockedByUser.TryGetValue(userId, out var blocked) ? blocked : null
				},
				RawResponse = null!
			};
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

		/// <summary>Waits until an entry holding <paramref name="text" /> has been recorded.</summary>
		public async Task WaitForEntryAsync(string text)
		{
			while (!entries.Any(entry => entry.Contains(text, StringComparison.Ordinal)))
			{
				await Task.Delay(10);
			}
		}

		/// <summary>
		///     Waits until <paramref name="count" /> entries holding <paramref name="text" /> have been recorded.
		/// </summary>
		public async Task WaitForEntriesAsync(string text, int count)
		{
			while (Count(text) < count)
			{
				await Task.Delay(10);
			}
		}

		/// <summary>How many recorded entries hold <paramref name="text" />.</summary>
		public int Count(string text) => entries.Count(entry => entry.Contains(text, StringComparison.Ordinal));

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

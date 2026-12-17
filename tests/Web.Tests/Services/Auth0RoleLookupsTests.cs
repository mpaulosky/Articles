// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Auth0RoleLookupsTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using FluentAssertions;

using Web.Services;

namespace Web.Tests.Services;

public class Auth0RoleLookupsTests
{
	private const string AdaId = "auth0|ada";

	private const string BobId = "auth0|bob";

	private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);

	[Fact]
	public async Task ListRolesAsync_WhenRevalidationStartsWhileALookupWaitsForASlot_JoinsItAndAsksAuth0Once()
	{
		// Arrange: one slot, which Bob's lookup holds until the test lets it go.
		var lookups = new Auth0RoleLookups(1, WaitLimit, WaitLimit);
		var bobEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var bobMayAnswer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var bobAnswer = lookups.ListRolesAsync(
			BobId,
			async (_, _) =>
			{
				bobEntered.SetResult();
				await bobMayAnswer.Task;
				return new Auth0RoleLookups.Listing(new HashSet<string> { "Author" }, false);
			},
			mayJoinSent: true,
			TestContext.Current.CancellationToken);
		await bobEntered.Task.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var adaLookups = 0;
		Task<Auth0RoleLookups.Listing> CountingLookup(string userId, CancellationToken cancellationToken)
		{
			Interlocked.Increment(ref adaLookups);
			return Task.FromResult(new Auth0RoleLookups.Listing(new HashSet<string> { "Admin" }, false));
		}

		// Act: Ada's sign-in lookup waits for the slot, its request not yet sent, when her revalidation starts.
		var signInAnswer = lookups.ListRolesAsync(
			AdaId, CountingLookup, mayJoinSent: true, TestContext.Current.CancellationToken);

		// Long enough for the sign-in lookup to reach its wait for the slot. The test passes without this wait too,
		// whichever call runs first: Bob holds the slot, so the sign-in lookup can't be sent. The wait is only there
		// so that code marking a lookup sent before it has its slot is caught.
		await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
		var revalidationAnswer = lookups.ListRolesAsync(
			AdaId, CountingLookup, mayJoinSent: false, TestContext.Current.CancellationToken);
		bobMayAnswer.SetResult();
		await bobAnswer.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await signInAnswer.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var revalidation = await revalidationAnswer.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		Volatile.Read(ref adaLookups).Should().Be(1);
		revalidation.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
		revalidation.Roles.Should().BeEquivalentTo(["Admin"]);
	}

	[Fact]
	public async Task ListRolesAsync_WhenRevalidationStartsWhileTheUsersLookupIsAtAuth0_LeavesTheFreeSlotToAnotherUser()
	{
		// Arrange: two slots, and Ada's sign-in lookup held at Auth0 in one of them.
		var lookups = new Auth0RoleLookups(2, TimeSpan.FromMilliseconds(200), WaitLimit);
		var auth0 = new FakeAuth0();
		auth0.Answer(AdaId, 1, "Admin");
		auth0.Answer(AdaId, 2, "Admin");
		auth0.Answer(BobId, 1, "Author");
		auth0.Hold(AdaId, 1);

		// A second request for Ada sent during the hold would stay at Auth0 as well, keeping its slot.
		auth0.Hold(AdaId, 2);
		var adaSignIn = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		await auth0.WaitForCallsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Act: Ada's revalidation starts after that request was sent, then Bob's lookup asks for a slot.
		var adaRevalidation = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken);

		// Long enough for a lookup of the revalidation's own to take the second slot, if it starts one.
		await Task.WhenAny(
			auth0.WaitForCallsAsync(AdaId, 2),
			Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken));
		var bob = await lookups
			.ListRolesAsync(BobId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var adaCallsWhileHeld = auth0.CallsFor(AdaId);
		var adaSignInEndedWhileHeld = adaSignIn.IsCompleted;
		auth0.Release(AdaId, 1);
		auth0.Release(AdaId, 2);
		await adaSignIn.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await adaRevalidation.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		bob.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
		bob.Roles.Should().BeEquivalentTo(["Author"]);
		adaSignInEndedWhileHeld.Should().BeFalse();
		adaCallsWhileHeld.Should().Be(1);
	}

	[Theory]
	[InlineData("answers")]
	[InlineData("throws")]
	public async Task ListRolesAsync_WhenRevalidationsStartAfterTheLookupWasSent_ShareOneFollowUpAfterItEnds(
		string runningLookupEnds)
	{
		// Arrange: Ada's sign-in lookup is held at Auth0, and the lookup after it lists another Role.
		var lookups = new Auth0RoleLookups(4, WaitLimit, WaitLimit);
		var auth0 = new FakeAuth0();
		if (runningLookupEnds == "answers")
		{
			auth0.Answer(AdaId, 1, "Admin");
		}
		else
		{
			auth0.Throw(AdaId, 1);
		}

		auth0.Answer(AdaId, 2, "Author");
		auth0.Hold(AdaId, 1);
		var signInAnswer = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		await auth0.WaitForCallsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Act: three revalidations start after that request was sent.
		Task<Auth0RoleLookups.Answer>[] revalidationAnswers =
		[
			lookups.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken),
			lookups.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken),
			lookups.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken)
		];

		// Long enough for a follow-up sent before the running lookup ends to reach Auth0.
		await Task.WhenAny(
			auth0.WaitForCallsAsync(AdaId, 2),
			Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken));
		var callsWhileHeld = auth0.CallsFor(AdaId);
		auth0.Release(AdaId, 1);
		var signIn = await signInAnswer.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var revalidations = await Task.WhenAll(revalidationAnswers)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Long enough for a second follow-up to reach Auth0, if each revalidation started its own.
		await Task.WhenAny(
			auth0.WaitForCallsAsync(AdaId, 3),
			Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken));

		// Assert
		callsWhileHeld.Should().Be(1);
		auth0.CallsFor(AdaId).Should().Be(2);
		auth0.MostRunningAtOnceFor(AdaId).Should().Be(1);
		revalidations.Should().HaveCount(3);
		foreach (var revalidation in revalidations)
		{
			revalidation.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
			revalidation.Roles.Should().BeEquivalentTo(["Author"]);
		}

		if (runningLookupEnds == "answers")
		{
			signIn.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
			signIn.Roles.Should().BeEquivalentTo(["Admin"]);
		}
		else
		{
			signIn.Outcome.Should().Be(Auth0RoleLookups.Outcome.Failed);
			signIn.Roles.Should().BeNull();
		}
	}

	[Fact]
	public async Task ListRolesAsync_WhenRevalidationStartsAfterTheFollowUpWasSent_WaitsForANewerFollowUp()
	{
		// Arrange: Ada's sign-in lookup (call 1) is held at Auth0, and revalidation A waits for the follow-up.
		var lookups = new Auth0RoleLookups(4, WaitLimit, WaitLimit);
		var auth0 = new FakeAuth0();
		auth0.Answer(AdaId, 1, "Admin");
		auth0.Answer(AdaId, 2, "Author");
		auth0.Answer(AdaId, 3, "Reader");
		auth0.Hold(AdaId, 1);
		auth0.Hold(AdaId, 2);
		var signInAnswer = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		await auth0.WaitForCallsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var revalidationA = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken);

		// Long enough for a follow-up sent before the sign-in lookup ends to reach Auth0.
		await Task.WhenAny(
			auth0.WaitForCallsAsync(AdaId, 2),
			Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken));
		var callsWhileTheSignInLookupWasHeld = auth0.CallsFor(AdaId);

		// Act: the follow-up's request (call 2) is held at Auth0 when revalidation B starts.
		auth0.Release(AdaId, 1);
		await auth0.WaitForCallsAsync(AdaId, 2).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var revalidationB = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken);
		auth0.Release(AdaId, 2);
		await signInAnswer.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var answerA = await revalidationA.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var answerB = await revalidationB.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		callsWhileTheSignInLookupWasHeld.Should().Be(1);
		answerA.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
		answerA.Roles.Should().BeEquivalentTo(["Author"]);
		answerB.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
		answerB.Roles.Should().BeEquivalentTo(["Reader"]);
		auth0.CallsFor(AdaId).Should().Be(3);
		auth0.MostRunningAtOnceFor(AdaId).Should().Be(1);
	}

	[Theory]
	[InlineData("lists Roles")]
	[InlineData("blocked")]
	[InlineData("throws")]
	[InlineData("no free slot")]
	public async Task ListRolesAsync_WhenSignInChecksForOneUserRunAtOnce_ShareOneLookupAndItsAnswer(string lookupEnds)
	{
		// Arrange
		var auth0 = new FakeAuth0();
		foreach (var call in new[] { 1, 2, 3 })
		{
			switch (lookupEnds)
			{
				case "blocked":
					auth0.AnswerBlocked(AdaId, call, "Admin");
					break;
				case "throws":
					auth0.Throw(AdaId, call);
					break;
				default:
					auth0.Answer(AdaId, call, "Admin");
					break;
			}
		}

		// Act: three sign-in checks for Ada, the later two started while the first one's lookup runs.
		var answers = lookupEnds == "no free slot"
			? await ThreeSignInChecksWithoutAFreeSlotAsync(auth0)
			: await ThreeSignInChecksWhileTheFirstIsAtAuth0Async(auth0);

		// Assert
		answers.Should().HaveCount(3);
		foreach (var answer in answers)
		{
			switch (lookupEnds)
			{
				case "lists Roles":
					answer.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
					answer.Roles.Should().BeEquivalentTo(["Admin"]);
					answer.Blocked.Should().BeFalse();
					break;
				case "blocked":
					answer.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
					answer.Roles.Should().BeEquivalentTo(["Admin"]);
					answer.Blocked.Should().BeTrue();
					break;
				case "throws":
					answer.Outcome.Should().Be(Auth0RoleLookups.Outcome.Failed);
					answer.Roles.Should().BeNull();
					answer.Blocked.Should().BeFalse();
					break;
				default:
					answer.Outcome.Should().Be(Auth0RoleLookups.Outcome.NoFreeSlot);
					answer.Roles.Should().BeNull();
					answer.Blocked.Should().BeFalse();
					break;
			}
		}

		auth0.CallsFor(AdaId).Should().Be(lookupEnds == "no free slot" ? 0 : 1);
	}

	[Fact]
	public async Task ListRolesAsync_WhenTheRunningLookupOutlastsTheSlotWait_StartsTheFollowUpsSlotWaitWhenItEnds()
	{
		// Arrange: one slot, which Ada's sign-in lookup holds at Auth0, and a 500 ms wait for a free one.
		var slotWait = TimeSpan.FromMilliseconds(500);
		var lookups = new Auth0RoleLookups(1, slotWait, WaitLimit);
		var auth0 = new FakeAuth0();
		auth0.Answer(AdaId, 1, "Admin");
		auth0.Answer(AdaId, 2, "Author");
		auth0.Answer(BobId, 1, "Reader");
		auth0.Hold(AdaId, 1);
		auth0.Hold(BobId, 1);
		var signInAnswer = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		await auth0.WaitForCallsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Act: her revalidation waits for the follow-up while the lookup stays at Auth0 for over twice that wait.
		var revalidationAnswer = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken);
		await Task.Delay(TimeSpan.FromMilliseconds(1100), TestContext.Current.CancellationToken);
		var revalidationEndedWhileHeld = revalidationAnswer.IsCompleted;

		// Bob's lookup is next for the slot and keeps it for a moment, so the follow-up finds no slot free when it
		// starts: a wait counted from when the follow-up was queued would be over by then.
		var bobAnswer = lookups.ListRolesAsync(
			BobId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);

		// Long enough for Bob's lookup to reach its wait for the slot.
		await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
		auth0.Release(AdaId, 1);
		await auth0.WaitForCallsAsync(BobId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
		auth0.Release(BobId, 1);
		await signInAnswer.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await bobAnswer.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var revalidation = await revalidationAnswer.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		revalidationEndedWhileHeld.Should().BeFalse();
		revalidation.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
		revalidation.Roles.Should().BeEquivalentTo(["Author"]);
	}

	[Theory]
	[InlineData("a sign-in check that answered", true)]
	[InlineData("a sign-in check that answered", false)]
	[InlineData("a sign-in check that threw", true)]
	[InlineData("a sign-in check that threw", false)]
	[InlineData("a revalidation's follow-up that answered", true)]
	[InlineData("a revalidation's follow-up that answered", false)]
	public async Task ListRolesAsync_WhenTheUsersLastLookupHasEnded_AsksAuth0Again(string ranBefore, bool laterIsSignIn)
	{
		// Arrange: every lookup Ada had running has ended, and Auth0 lists Reader for her from now on.
		var lookups = new Auth0RoleLookups(4, WaitLimit, WaitLimit);
		var auth0 = new FakeAuth0();
		int callsBefore;
		switch (ranBefore)
		{
			case "a sign-in check that answered":
				auth0.Answer(AdaId, 1, "Admin");
				auth0.Answer(AdaId, 2, "Reader");
				await lookups
					.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken)
					.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
				callsBefore = 1;
				break;
			case "a sign-in check that threw":
				auth0.Throw(AdaId, 1);
				auth0.Answer(AdaId, 2, "Reader");
				await lookups
					.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken)
					.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
				callsBefore = 1;
				break;
			default:
				auth0.Answer(AdaId, 1, "Admin");
				auth0.Answer(AdaId, 2, "Author");
				auth0.Answer(AdaId, 3, "Reader");
				auth0.Hold(AdaId, 1);
				var signIn = lookups.ListRolesAsync(
					AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
				await auth0.WaitForCallsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
				var revalidation = lookups.ListRolesAsync(
					AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken);
				auth0.Release(AdaId, 1);
				await signIn.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
				var followUp = await revalidation.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
				followUp.Roles.Should().BeEquivalentTo(["Author"]);
				callsBefore = 2;
				break;
		}

		auth0.CallsFor(AdaId).Should().Be(callsBefore);

		// Act
		var later = await lookups
			.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: laterIsSignIn, TestContext.Current.CancellationToken)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		later.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
		later.Roles.Should().BeEquivalentTo(["Reader"]);
		(auth0.CallsFor(AdaId) - callsBefore).Should().Be(1);
	}

	[Theory]
	[InlineData("joined the running lookup")]
	[InlineData("waits for the follow-up")]
	public async Task ListRolesAsync_WhenOneCallerIsCancelled_StopsOnlyItsOwnWait(string cancelledCallerWaits)
	{
		// Arrange: Ada's lookup is held at Auth0. The caller that gives up is the one that started what it waits
		// for: the running lookup, or the follow-up a second revalidation then joins.
		var lookups = new Auth0RoleLookups(4, WaitLimit, WaitLimit);
		var auth0 = new FakeAuth0();
		auth0.Answer(AdaId, 1, "Admin");
		auth0.Answer(AdaId, 2, "Author");
		auth0.Hold(AdaId, 1);
		using var givesUp = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		Task<Auth0RoleLookups.Answer> cancelled;
		Task<Auth0RoleLookups.Answer> other;
		if (cancelledCallerWaits == "joined the running lookup")
		{
			cancelled = lookups.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: true, givesUp.Token);
			await auth0.WaitForCallsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
			other = lookups.ListRolesAsync(
				AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		}
		else
		{
			_ = lookups.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
			await auth0.WaitForCallsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
			cancelled = lookups.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: false, givesUp.Token);
			other = lookups.ListRolesAsync(
				AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken);
		}

		// Long enough for a second request sent while the first is held to reach Auth0.
		await Task.WhenAny(
			auth0.WaitForCallsAsync(AdaId, 2),
			Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken));
		var callsWhileHeld = auth0.CallsFor(AdaId);

		// Act
		await givesUp.CancelAsync();
		var waitOfTheCancelled = async () => await cancelled.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await waitOfTheCancelled.Should().ThrowAsync<OperationCanceledException>();
		auth0.Release(AdaId, 1);
		var answer = await other.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Long enough for one lookup more than expected to reach Auth0.
		var expectedCalls = cancelledCallerWaits == "joined the running lookup" ? 1 : 2;
		await Task.WhenAny(
			auth0.WaitForCallsAsync(AdaId, expectedCalls + 1),
			Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken));

		// Assert
		callsWhileHeld.Should().Be(1);
		answer.Outcome.Should().Be(Auth0RoleLookups.Outcome.Listed);
		answer.Roles.Should().BeEquivalentTo(cancelledCallerWaits == "joined the running lookup" ? ["Admin"] : ["Author"]);
		auth0.CallsFor(AdaId).Should().Be(expectedCalls);
	}

	[Fact]
	public async Task ListRolesAsync_WhenTheLookupThrowsOutsideItsRequest_EndsFailedInsteadOfLeavingItsCallersWaiting()
	{
		// Arrange: a slot wait no semaphore accepts, so the lookup throws while asking for its slot, before the part
		// of it that turns a failed request into an answer.
		var lookups = new Auth0RoleLookups(4, TimeSpan.FromMilliseconds(-5), WaitLimit);
		var auth0 = new FakeAuth0();
		auth0.Answer(AdaId, 1, "Admin");

		// Act: a sign-in check and a second one that joins it, then a revalidation once they've ended.
		var first = lookups.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		var second = lookups.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		var signIns = await Task.WhenAll(first, second).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var revalidation = await lookups
			.ListRolesAsync(AdaId, auth0.ListAsync, mayJoinSent: false, TestContext.Current.CancellationToken)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);

		// Assert
		signIns.Should().HaveCount(2);
		foreach (var answer in signIns.Append(revalidation))
		{
			answer.Outcome.Should().Be(Auth0RoleLookups.Outcome.Failed);
			answer.Roles.Should().BeNull();
			answer.Blocked.Should().BeFalse();
		}

		auth0.CallsFor(AdaId).Should().Be(0);
	}

	/// <summary>
	///     Three sign-in checks for Ada: the first one's lookup is held at Auth0 while the other two start, long enough
	///     for a lookup of their own, or a retry after the answer, to reach Auth0 too.
	/// </summary>
	private static async Task<Auth0RoleLookups.Answer[]> ThreeSignInChecksWhileTheFirstIsAtAuth0Async(FakeAuth0 auth0)
	{
		var lookups = new Auth0RoleLookups(4, WaitLimit, WaitLimit);
		auth0.Hold(AdaId, 1);
		var first = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		await auth0.WaitForCallsAsync(AdaId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var second = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		var third = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		await Task.WhenAny(
			auth0.WaitForCallsAsync(AdaId, 2),
			Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken));
		auth0.Release(AdaId, 1);
		var answers = await Task.WhenAll(first, second, third)
			.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await Task.WhenAny(
			auth0.WaitForCallsAsync(AdaId, 2),
			Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken));
		return answers;
	}

	/// <summary>
	///     Three sign-in checks for Ada while Bob's held lookup takes the only slot: the first waits 400 ms for it, and
	///     the other two start halfway through that wait. Bob's lookup lets the slot go as soon as the first check has
	///     given up, when a lookup of the later checks' own, or a retry, would still get it and reach Auth0.
	/// </summary>
	private static async Task<Auth0RoleLookups.Answer[]> ThreeSignInChecksWithoutAFreeSlotAsync(FakeAuth0 auth0)
	{
		var lookups = new Auth0RoleLookups(1, TimeSpan.FromMilliseconds(400), WaitLimit);
		auth0.Answer(BobId, 1, "Author");
		auth0.Hold(BobId, 1);
		var bob = lookups.ListRolesAsync(
			BobId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		await auth0.WaitForCallsAsync(BobId, 1).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var first = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
		var second = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		var third = lookups.ListRolesAsync(
			AdaId, auth0.ListAsync, mayJoinSent: true, TestContext.Current.CancellationToken);
		var firstAnswer = await first.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		auth0.Release(BobId, 1);
		await bob.WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		var laterAnswers = await Task.WhenAll(second, third).WaitAsync(WaitLimit, TestContext.Current.CancellationToken);
		await Task.WhenAny(
			auth0.WaitForCallsAsync(AdaId, 1),
			Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken));
		return [firstAnswer, .. laterAnswers];
	}

	/// <summary>
	///     Auth0 for these tests: each user's calls are numbered from 1, and a call answers with the Roles set for its
	///     number, or throws. A held call stays at Auth0 until it's released or its token is cancelled, as a real
	///     request would.
	/// </summary>
	private sealed class FakeAuth0
	{
		private readonly Lock gate = new();

		private readonly Dictionary<string, int> calls = new(StringComparer.Ordinal);

		private readonly Dictionary<string, int> running = new(StringComparer.Ordinal);

		private readonly Dictionary<string, int> mostRunningAtOnce = new(StringComparer.Ordinal);

		private readonly Dictionary<(string UserId, int Call), Auth0RoleLookups.Listing?> answers = [];

		private readonly Dictionary<(string UserId, int Call), TaskCompletionSource> holds = [];

		public void Answer(string userId, int call, params string[] roles) =>
			answers[(userId, call)] = new Auth0RoleLookups.Listing(new HashSet<string>(roles), false);

		public void AnswerBlocked(string userId, int call, params string[] roles) =>
			answers[(userId, call)] = new Auth0RoleLookups.Listing(new HashSet<string>(roles), true);

		public void Throw(string userId, int call) => answers[(userId, call)] = null;

		public void Hold(string userId, int call) =>
			holds[(userId, call)] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		public void Release(string userId, int call) => holds[(userId, call)].TrySetResult();

		public int CallsFor(string userId)
		{
			lock (gate)
			{
				return calls.GetValueOrDefault(userId);
			}
		}

		public int MostRunningAtOnceFor(string userId)
		{
			lock (gate)
			{
				return mostRunningAtOnce.GetValueOrDefault(userId);
			}
		}

		public async Task WaitForCallsAsync(string userId, int count)
		{
			while (CallsFor(userId) < count)
			{
				await Task.Delay(10);
			}
		}

		public async Task<Auth0RoleLookups.Listing> ListAsync(string userId, CancellationToken cancellationToken)
		{
			int call;
			lock (gate)
			{
				call = calls.GetValueOrDefault(userId) + 1;
				calls[userId] = call;
				var runningNow = running.GetValueOrDefault(userId) + 1;
				running[userId] = runningNow;
				mostRunningAtOnce[userId] = Math.Max(mostRunningAtOnce.GetValueOrDefault(userId), runningNow);
			}

			try
			{
				// A request whose token is already cancelled fails, as an HTTP call does.
				cancellationToken.ThrowIfCancellationRequested();
				if (holds.TryGetValue((userId, call), out var hold))
				{
					await hold.Task.WaitAsync(cancellationToken);
				}

				return answers[(userId, call)]
					?? throw new InvalidOperationException("Auth0 answered with an error.");
			}
			finally
			{
				lock (gate)
				{
					running[userId]--;
				}
			}
		}
	}
}

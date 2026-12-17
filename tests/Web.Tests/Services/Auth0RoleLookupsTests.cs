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
}

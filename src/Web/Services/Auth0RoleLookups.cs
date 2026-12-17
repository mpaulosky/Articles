// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Auth0RoleLookups.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

namespace Web.Services;

/// <summary>
///     Runs the Management API lookups of a user's Roles and <c>blocked</c> flag for every circuit's sign-in check and
///     revalidation, so that checks for one user share a lookup and no more than <see cref="DefaultLimit" /> lookups
///     run at once across the app.
/// </summary>
/// <remarks>
///     A page load starts two circuits whose sign-in checks can both miss <see cref="Auth0SignInRolesCache" /> at the
///     same moment, and the tenant's Management API rate limit is shared with user management: once it's used up, every
///     lookup fails, and its check fails closed and signs its circuit out. A check that starts while a lookup for the
///     same user id is running waits for that lookup's answer, but for one case: a check that needs an answer from
///     after it started (a revalidation) waits only for a lookup whose request hasn't gone to Auth0 yet, since an
///     answer already on its way can be from before a Role was removed or the user was blocked. When the running
///     lookup's request has gone, the revalidation waits for the user's follow-up lookup instead: the one lookup
///     that every such revalidation for the user shares, which starts, and only then asks for a slot, when the
///     running lookup ends, however it ended. It then takes the running lookup's place, so a user id has one running
///     lookup and one follow-up at most, and one user never holds more than one slot, whatever the number of their
///     circuits.
///     A lookup, the Roles call and the user read together, waits up to ten seconds for a free slot, then runs under
///     its own ten-second time limit, never under one caller's token, so a caller that gives up doesn't end it for the
///     others. A lookup that gets no free slot in that time ends as <see cref="Outcome.NoFreeSlot" />, without asking
///     Auth0, and its caller decides what that means: a sign-in check starts its circuit signed out, and a revalidation
///     keeps its circuit and asks again at its next interval. It frees its slot however it ends, and a lookup that has
///     ended is never handed to a later check. It holds only user ids and the lookups now running or waiting as a
///     follow-up, and logs nothing.
/// </remarks>
#pragma warning disable CA1001 // A SemaphoreSlim holds something to dispose only once its AvailableWaitHandle is read,
// which nothing here does; disposing it at shutdown would make a lookup still running throw instead of failing closed.
internal sealed class Auth0RoleLookups
#pragma warning restore CA1001
{
	/// <summary>How many lookups may run at once across the app.</summary>
	public const int DefaultLimit = 4;

	private static readonly TimeSpan DefaultSlotWait = TimeSpan.FromSeconds(10);

	private static readonly TimeSpan DefaultLookupTimeLimit = TimeSpan.FromSeconds(10);

	private readonly Lock recordLock = new();

	/// <summary>Each user id's one running lookup.</summary>
	private readonly Dictionary<string, SharedLookup> running = new(StringComparer.Ordinal);

	/// <summary>Each user id's one follow-up, which starts when that user's running lookup ends.</summary>
	private readonly Dictionary<string, SharedLookup> followUps = new(StringComparer.Ordinal);

	private readonly SemaphoreSlim slots;

	private readonly TimeSpan slotWait;

	private readonly TimeSpan lookupTimeLimit;

	public Auth0RoleLookups()
		: this(DefaultLimit, DefaultSlotWait, DefaultLookupTimeLimit)
	{
	}

	/// <summary>
	///     Builds it with another limit, wait for a free slot and time limit for one lookup, for tests.
	/// </summary>
	internal Auth0RoleLookups(int limit, TimeSpan slotWait, TimeSpan lookupTimeLimit)
	{
		slots = new SemaphoreSlim(limit, limit);
		this.slotWait = slotWait;
		this.lookupTimeLimit = lookupTimeLimit;
	}

	/// <summary>How a lookup ended.</summary>
	internal enum Outcome
	{
		/// <summary>Auth0 listed the user's Roles and answered whether the user is blocked.</summary>
		Listed,

		/// <summary>No slot came free in time, so Auth0 was never asked.</summary>
		NoFreeSlot,

		/// <summary>The lookup threw, was cancelled or ran past its time limit.</summary>
		Failed
	}

	/// <summary>
	///     The user's Roles and <c>blocked</c> flag from the lookup now running for <paramref name="userId" />, or from
	///     <paramref name="lookup" /> when none is. When <paramref name="mayJoinSent" /> is <see langword="false" />
	///     and the running lookup's request has already gone to Auth0, they come from the user's follow-up lookup,
	///     which every such caller shares and which starts when the running lookup ends: the answer is then from a
	///     request sent after this call, and the user still has one request at Auth0 at a time. Throws
	///     <see cref="OperationCanceledException" /> only when <paramref name="cancellationToken" /> is cancelled,
	///     which ends this caller's wait and not the lookup or the follow-up; any other failure comes back as the
	///     <see cref="Outcome" />, with no Roles and not blocked.
	/// </summary>
	public Task<Answer> ListRolesAsync(
		string userId,
		Func<string, CancellationToken, Task<Listing>> lookup,
		bool mayJoinSent,
		CancellationToken cancellationToken)
	{
		SharedLookup? shared;

		lock (recordLock)
		{
			if (!running.TryGetValue(userId, out shared))
			{
				// It starts on another thread, which needs this lock to leave the record: the lookup can't end, and
				// try to leave the record, before it's in it.
				shared = new SharedLookup(lookup);
				running[userId] = shared;
				Start(userId, shared);
			}
			else if (shared.Sent && !mayJoinSent)
			{
				// The running lookup's answer can be from before this call, and a lookup of this call's own would
				// take a second slot for the user: it waits for the one follow-up, which starts when that lookup ends.
				if (!followUps.TryGetValue(userId, out shared))
				{
					shared = new SharedLookup(lookup);
					followUps[userId] = shared;
				}
			}
		}

		return shared.Answer.WaitAsync(cancellationToken);
	}

	/// <summary>
	///     Starts <paramref name="shared" /> on the thread pool, under no caller's token.
	/// </summary>
	private void Start(string userId, SharedLookup shared) =>
		_ = Task.Run(() => RunAsync(userId, shared), CancellationToken.None);

	private async Task RunAsync(string userId, SharedLookup self)
	{
		// Whatever throws from here on, the lookup still leaves the record and still answers: a lookup left in the
		// record without an answer would keep every later check for the user waiting, and a revalidation that waits
		// for good never takes a removed Role or a block from the circuit.
		var answer = new Answer(Outcome.Failed, null, false);

		try
		{
			answer = await AskAsync(userId, self).ConfigureAwait(false);
		}
#pragma warning disable CA1031 // Fails closed, as AskAsync does for a failed request; the exception isn't kept.
		catch (Exception)
#pragma warning restore CA1031
		{
			// The answer stays Failed.
		}
		finally
		{
			try
			{
				LeaveRecord(userId);
			}
			finally
			{
				self.End(answer);
			}
		}
	}

	/// <summary>
	///     Takes the user's ended lookup out of the record, before its answer is out, so a later check never gets an
	///     ended lookup. The user's follow-up, if any check waits for one, takes its place and starts only now, with
	///     the slot already free: its wait for a slot counts from here, and its request leaves after every check
	///     waiting for it had started.
	/// </summary>
	private void LeaveRecord(string userId)
	{
		lock (recordLock)
		{
			if (followUps.Remove(userId, out var followUp))
			{
				running[userId] = followUp;
				Start(userId, followUp);
			}
			else
			{
				running.Remove(userId);
			}
		}
	}

	private async Task<Answer> AskAsync(string userId, SharedLookup self)
	{
		if (!await slots.WaitAsync(slotWait).ConfigureAwait(false))
		{
			return new Answer(Outcome.NoFreeSlot, null, false);
		}

		try
		{
			using var timeLimit = new CancellationTokenSource(lookupTimeLimit);

			// Marked before the request leaves: a check that joined earlier gets an answer from after it started.
			lock (recordLock)
			{
				self.Sent = true;
			}

			// WaitAsync ends the wait, and frees the slot, even when a lookup ignores its token.
			var listing = await self.Lookup(userId, timeLimit.Token).WaitAsync(timeLimit.Token).ConfigureAwait(false);
			return new Answer(Outcome.Listed, listing.Roles, listing.Blocked);
		}
#pragma warning disable CA1031 // Fails closed on any failure, for every check waiting on this lookup. The exception
		// isn't kept: its message can hold the user id from the request's URL.
		catch (Exception)
#pragma warning restore CA1031
		{
			return new Answer(Outcome.Failed, null, false);
		}
		finally
		{
			slots.Release();
		}
	}

	/// <summary>
	///     What one lookup read from Auth0: the user's Roles, and whether an administrator blocked the user.
	/// </summary>
	internal readonly record struct Listing(IReadOnlySet<string> Roles, bool Blocked);

	/// <summary>
	///     A lookup's <see cref="Outcome" />, and, when it's <see cref="Outcome.Listed" />, the Roles Auth0 listed and
	///     whether it marks the user blocked.
	/// </summary>
	internal readonly record struct Answer(Outcome Outcome, IReadOnlySet<string>? Roles, bool Blocked);

	/// <summary>
	///     One lookup in the record, running or waiting as a follow-up: what it asks Auth0 with, the answer its checks
	///     wait for, and whether its request has gone to Auth0 (read and written under <see cref="recordLock" />).
	/// </summary>
	private sealed class SharedLookup(Func<string, CancellationToken, Task<Listing>> lookup)
	{
		// Its checks go on from the answer on other threads, never inside the lookup that gives it.
		private readonly TaskCompletionSource<Answer> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Func<string, CancellationToken, Task<Listing>> Lookup { get; } = lookup;

		public Task<Answer> Answer => answer.Task;

		public bool Sent { get; set; }

		public void End(Answer ended) => answer.SetResult(ended);
	}
}

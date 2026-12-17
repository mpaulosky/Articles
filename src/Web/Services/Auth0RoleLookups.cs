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
///     Runs the Management API lookups of a user's Roles for every circuit's sign-in check and revalidation, so that
///     checks for one user share a lookup and no more than <see cref="DefaultLimit" /> lookups run at once across the
///     app.
/// </summary>
/// <remarks>
///     A page load starts two circuits whose sign-in checks can both miss <see cref="Auth0SignInRolesCache" /> at the
///     same moment, and the tenant's Management API rate limit is shared with user management: once it's used up,
///     every check fails closed and signs its circuit out. A check that starts while a lookup for the same user id is
///     running waits for that lookup's answer. A lookup waits up to ten seconds for a free slot, then runs under its
///     own ten-second time limit, never under one caller's token, so a caller that gives up doesn't end it for the
///     others. It frees its slot however it ends, and a lookup that has ended is never handed to a later check. It
///     holds only user ids and the lookups now running, and logs nothing.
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

	private readonly Lock runningLock = new();

	private readonly Dictionary<string, Task<Result>> running = new(StringComparer.Ordinal);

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
		/// <summary>Auth0 listed the user's Roles.</summary>
		Listed,

		/// <summary>No slot came free in time, so Auth0 was never asked.</summary>
		NoFreeSlot,

		/// <summary>The lookup threw, was cancelled or ran past its time limit.</summary>
		Failed
	}

	/// <summary>
	///     The user's Roles from the lookup now running for <paramref name="userId" />, or from
	///     <paramref name="lookup" /> when none is. Throws <see cref="OperationCanceledException" /> only when
	///     <paramref name="cancellationToken" /> is cancelled, which ends this caller's wait and not the lookup; any
	///     other failure comes back as the <see cref="Outcome" />, with no Roles.
	/// </summary>
	public Task<Result> ListRolesAsync(
		string userId,
		Func<string, CancellationToken, Task<IReadOnlySet<string>>> lookup,
		CancellationToken cancellationToken)
	{
		Task<Result>? shared;

		lock (runningLock)
		{
			if (!running.TryGetValue(userId, out shared))
			{
				// Task.Run, so the lookup can't end, and try to leave the record, before it's in it.
				shared = Task.Run(() => RunAsync(userId, lookup), CancellationToken.None);
				running[userId] = shared;
			}
		}

		return shared.WaitAsync(cancellationToken);
	}

	private async Task<Result> RunAsync(
		string userId,
		Func<string, CancellationToken, Task<IReadOnlySet<string>>> lookup)
	{
		try
		{
			if (!await slots.WaitAsync(slotWait).ConfigureAwait(false))
			{
				return new Result(Outcome.NoFreeSlot, null);
			}

			try
			{
				using var timeLimit = new CancellationTokenSource(lookupTimeLimit);

				// WaitAsync ends the wait, and frees the slot, even when a lookup ignores its token.
				var roles = await lookup(userId, timeLimit.Token).WaitAsync(timeLimit.Token).ConfigureAwait(false);
				return new Result(Outcome.Listed, roles);
			}
#pragma warning disable CA1031 // Fails closed on any failure, for every check waiting on this lookup. The exception
			// isn't kept: its message can hold the user id from the request's URL.
			catch (Exception)
#pragma warning restore CA1031
			{
				return new Result(Outcome.Failed, null);
			}
			finally
			{
				slots.Release();
			}
		}
		finally
		{
			// Leaves the record before the task ends, so a later check starts a lookup of its own.
			lock (runningLock)
			{
				running.Remove(userId);
			}
		}
	}

	/// <summary>
	///     A lookup's <see cref="Outcome" />, and the Roles Auth0 listed when it's <see cref="Outcome.Listed" />.
	/// </summary>
	internal readonly record struct Result(Outcome Outcome, IReadOnlySet<string>? Roles);
}

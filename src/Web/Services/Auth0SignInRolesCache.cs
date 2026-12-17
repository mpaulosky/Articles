// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Auth0SignInRolesCache.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace Web.Services;

/// <summary>
///     Auth0's Roles and <c>blocked</c> flag for each user, as the Management API last answered, kept for
///     <see cref="Lifetime" /> so the sign-in check of each new circuit doesn't ask Auth0 again: a page load starts
///     two circuits, and without it Auth0 rate-limits the lookups.
/// </summary>
/// <remarks>
///     Only the sign-in check reads it. The revalidation always asks Auth0 and stores what it hears, or drops the user
///     when Auth0 doesn't answer, so a Role removed in Auth0, or a user blocked there, counts as before for at most
///     <see cref="Lifetime" /> at sign-in, or until the circuit's next revalidation. It holds user ids, Role names and
///     the flag only, in memory, and drops expired entries whenever it stores one.
/// </remarks>
internal sealed class Auth0SignInRolesCache
{
	/// <summary>How long a lookup's Roles and <c>blocked</c> flag count for a sign-in.</summary>
	public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

	private readonly ConcurrentDictionary<string, Entry> entries = new(StringComparer.Ordinal);

	private readonly TimeProvider timeProvider;

	public Auth0SignInRolesCache()
		: this(TimeProvider.System)
	{
	}

	/// <summary>
	///     Builds the cache on another clock, for tests.
	/// </summary>
	internal Auth0SignInRolesCache(TimeProvider timeProvider) => this.timeProvider = timeProvider;

	/// <summary>
	///     The user's Roles, and whether Auth0 marks them blocked, from a lookup less than <see cref="Lifetime" /> ago.
	/// </summary>
	public bool TryGet(string userId, [NotNullWhen(true)] out IReadOnlySet<string>? roles, out bool blocked)
	{
		if (entries.TryGetValue(userId, out var entry) && timeProvider.GetUtcNow() < entry.ExpiresAt)
		{
			roles = entry.Roles;
			blocked = entry.Blocked;
			return true;
		}

		roles = null;
		blocked = false;
		return false;
	}

	/// <summary>
	///     Stores the Roles Auth0 just listed for the user, and whether it marks them blocked.
	/// </summary>
	public void Set(string userId, IReadOnlySet<string> roles, bool blocked)
	{
		var now = timeProvider.GetUtcNow();
		foreach (var (key, entry) in entries)
		{
			if (entry.ExpiresAt <= now)
			{
				entries.TryRemove(new KeyValuePair<string, Entry>(key, entry));
			}
		}

		entries[userId] = new Entry(roles, blocked, now + Lifetime);
	}

	/// <summary>
	///     Drops the user, so their next sign-in asks Auth0.
	/// </summary>
	public void Remove(string userId) => entries.TryRemove(userId, out _);

	private sealed record Entry(IReadOnlySet<string> Roles, bool Blocked, DateTimeOffset ExpiresAt);
}

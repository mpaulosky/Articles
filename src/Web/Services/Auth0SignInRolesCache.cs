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
///     Auth0's Roles for each user, as the Management API last listed them, kept for <see cref="Lifetime" /> so the
///     sign-in check of each new circuit doesn't ask Auth0 again: a page load starts two circuits, and without it Auth0
///     rate-limits the lookups.
/// </summary>
/// <remarks>
///     Only the sign-in check reads it. The revalidation always asks Auth0 and stores what it hears, or drops the user
///     when Auth0 doesn't answer, so a Role removed in Auth0 counts for at most <see cref="Lifetime" /> at sign-in, or
///     until the circuit's next revalidation. It holds user ids and Role names only, in memory, and drops expired
///     entries whenever it stores one.
/// </remarks>
internal sealed class Auth0SignInRolesCache
{
	/// <summary>How long a lookup's Roles count for a sign-in.</summary>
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
	///     The user's Roles from a lookup less than <see cref="Lifetime" /> ago.
	/// </summary>
	public bool TryGet(string userId, [NotNullWhen(true)] out IReadOnlySet<string>? roles)
	{
		if (entries.TryGetValue(userId, out var entry) && timeProvider.GetUtcNow() < entry.ExpiresAt)
		{
			roles = entry.Roles;
			return true;
		}

		roles = null;
		return false;
	}

	/// <summary>
	///     Stores the Roles Auth0 just listed for the user.
	/// </summary>
	public void Set(string userId, IReadOnlySet<string> roles)
	{
		var now = timeProvider.GetUtcNow();
		foreach (var (key, entry) in entries)
		{
			if (entry.ExpiresAt <= now)
			{
				entries.TryRemove(new KeyValuePair<string, Entry>(key, entry));
			}
		}

		entries[userId] = new Entry(roles, now + Lifetime);
	}

	/// <summary>
	///     Drops the user, so their next sign-in asks Auth0.
	/// </summary>
	public void Remove(string userId) => entries.TryRemove(userId, out _);

	private sealed record Entry(IReadOnlySet<string> Roles, DateTimeOffset ExpiresAt);
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     UploadRepository.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using Microsoft.EntityFrameworkCore;

using Web.Components.Features.Articles.Entities;

namespace Web.Data;

/// <summary>
///     Provides repository operations for <see cref="Upload" /> persistence. Every call creates its own context
///     and disposes it, so it shares no change tracker with the other repositories of its scope: a save here
///     writes only the <see cref="Upload" />, and a save that fails leaves nothing for a later save to retry.
/// </summary>
public sealed class UploadRepository : IUploadRepository
{
	private readonly IDbContextFactory<ArticlesMongoDbContext> _contextFactory;

	/// <summary>
	///     Initializes a new instance of the <see cref="UploadRepository" /> class.
	/// </summary>
	/// <param name="contextFactory">The factory of MongoDB data contexts.</param>
	public UploadRepository(IDbContextFactory<ArticlesMongoDbContext> contextFactory)
	{
		_contextFactory = contextFactory ?? throw new ArgumentNullException(nameof(contextFactory));
	}

	/// <inheritdoc />
	public async Task AddAsync(Upload upload, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(upload);

		var context = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
		await using (context.ConfigureAwait(false))
		{
			await context.Uploads.AddAsync(upload, cancellationToken).ConfigureAwait(false);
			await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task<Upload?> GetByFileNameAsync(string fileName, CancellationToken cancellationToken = default)
	{
		var context = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
		await using (context.ConfigureAwait(false))
		{
			return await context.Uploads
				.AsNoTracking()
				.FirstOrDefaultAsync(upload => upload.FileName == fileName, cancellationToken)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task DeleteByFileNameAsync(string fileName, CancellationToken cancellationToken = default)
	{
		var context = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
		await using (context.ConfigureAwait(false))
		{
			// The stored record is found first, and only then removed: removing a record that isn't stored fails.
			var stored = await context.Uploads
				.FirstOrDefaultAsync(upload => upload.FileName == fileName, cancellationToken)
				.ConfigureAwait(false);
			if (stored is null)
			{
				return;
			}

			context.Uploads.Remove(stored);
			try
			{
				await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (DbUpdateConcurrencyException)
			{
				// Another request deleted the record between the find and this save. This context tracks only
				// that one record, so the record is gone, which is what the caller asked for.
			}
		}
	}
}

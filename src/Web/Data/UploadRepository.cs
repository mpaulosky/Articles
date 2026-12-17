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
///     Provides repository operations for <see cref="Upload" /> persistence. A saved record is detached once the
///     save completes, so the context it shares with the other repositories tracks nothing afterwards.
/// </summary>
public sealed class UploadRepository : IUploadRepository
{
	private readonly ArticlesMongoDbContext _context;

	/// <summary>
	///     Initializes a new instance of the <see cref="UploadRepository" /> class.
	/// </summary>
	/// <param name="context">The MongoDB data context.</param>
	public UploadRepository(ArticlesMongoDbContext context)
	{
		_context = context ?? throw new ArgumentNullException(nameof(context));
	}

	/// <inheritdoc />
	public async Task AddAsync(Upload upload, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(upload);

		var entry = await _context.Uploads.AddAsync(upload, cancellationToken).ConfigureAwait(false);
		await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		entry.State = EntityState.Detached;
	}

	/// <inheritdoc />
	public async Task<Upload?> GetByFileNameAsync(string fileName, CancellationToken cancellationToken = default)
	{
		return await _context.Uploads
			.AsNoTracking()
			.FirstOrDefaultAsync(upload => upload.FileName == fileName, cancellationToken)
			.ConfigureAwait(false);
	}
}

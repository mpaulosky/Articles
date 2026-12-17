// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     ArticleRepository.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using Microsoft.EntityFrameworkCore;

using MongoDB.Bson;

using Web.Components.Features.Articles.Entities;

namespace Web.Data;

/// <summary>
///     Provides repository operations for article persistence. Each method that saves clears the context's change
///     tracker once the save completes, so the context never tracks two Articles at once: an <c>ArticleImage</c> is
///     keyed by its file name, and two Articles may list the same file.
/// </summary>
public sealed class ArticleRepository
{
	private readonly ArticlesMongoDbContext _context;

	/// <summary>
	///     Initializes a new instance of the <see cref="ArticleRepository" /> class.
	/// </summary>
	/// <param name="context">The MongoDB data context.</param>
	public ArticleRepository(ArticlesMongoDbContext context)
	{
		_context = context ?? throw new ArgumentNullException(nameof(context));
	}

	/// <summary>
	///     Adds a new article to the repository.
	/// </summary>
	/// <param name="article">The article to create.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The created article.</returns>
	public async Task<Article> AddAsync(Article article, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(article);

		await _context.Articles.AddAsync(article, cancellationToken).ConfigureAwait(false);
		await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		_context.ChangeTracker.Clear();
		return article;
	}

	/// <summary>
	///     Gets all articles ordered by creation date.
	/// </summary>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The articles in the repository.</returns>
	public async Task<List<Article>> GetAllAsync(CancellationToken cancellationToken = default)
	{
		return await _context.Articles
			.AsNoTracking()
			.OrderBy(article => article.CreatedAt)
			.ToListAsync(cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>
	///     Gets a single article by identifier.
	/// </summary>
	/// <param name="id">The article identifier.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The article if it exists; otherwise, null.</returns>
	public async Task<Article?> GetByIdAsync(ObjectId id, CancellationToken cancellationToken = default)
	{
		return await _context.Articles
			.AsNoTracking()
			.FirstOrDefaultAsync(article => article.Id == id, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>
	///     Gets a single article by slug.
	/// </summary>
	/// <param name="slug">The article slug.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The article if it exists; otherwise, null.</returns>
	public async Task<Article?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default)
	{
		return await _context.Articles
			.AsNoTracking()
			.FirstOrDefaultAsync(article => article.Slug == slug, cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>
	///     Tells whether any Article other than <paramref name="excludedArticleId" /> lists
	///     <paramref name="fileName" /> in its <see cref="Article.ArticleImages" />. It counts every Article: Draft or
	///     Published, Archived or not. The whole file name is matched regardless of case, so an Article that lists
	///     <c>X.jpg</c> counts as listing <c>x.jpg</c>.
	/// </summary>
	/// <param name="fileName">The stored file name of the uploaded image.</param>
	/// <param name="excludedArticleId">The Article whose own images don't count.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns><c>true</c> when another Article lists the file; otherwise, <c>false</c>.</returns>
	public async Task<bool> IsImageReferencedByOtherArticleAsync(
		string fileName,
		ObjectId excludedArticleId,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

		return await _context.Articles
			.AsNoTracking()
			.AnyAsync(
				article => article.Id != excludedArticleId
					&& article.ArticleImages.Any(
						image => string.Equals(image.FileName, fileName, StringComparison.OrdinalIgnoreCase)),
				cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>
	///     Updates an existing article.
	/// </summary>
	/// <param name="article">The article to update.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The updated article.</returns>
	public async Task<Article> UpdateAsync(Article article, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(article);

		var trackedEntity = _context.Articles.Local.FirstOrDefault(a => a.Id == article.Id);
		if (trackedEntity != null && !ReferenceEquals(trackedEntity, article))
		{
			_context.Entry(trackedEntity).State = EntityState.Detached;
		}

		_context.Articles.Update(article);
		await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		_context.ChangeTracker.Clear();
		return article;
	}

	/// <summary>
	///     Deletes an existing article by identifier.
	/// </summary>
	/// <param name="id">The article identifier.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>True when the article was deleted; otherwise, false.</returns>
	public async Task<bool> DeleteAsync(ObjectId id, CancellationToken cancellationToken = default)
	{
		var article = await _context.Articles
			.FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken)
			.ConfigureAwait(false);

		if (article is null)
		{
			return false;
		}

		_context.Articles.Remove(article);
		await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		_context.ChangeTracker.Clear();
		return true;
	}
}

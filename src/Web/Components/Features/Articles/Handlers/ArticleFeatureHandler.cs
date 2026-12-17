// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     ArticleFeatureHandler.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using System.Security.Claims;

using Domain.Abstractions;

using FluentValidation;

using Microsoft.AspNetCore.Components.Authorization;

using MongoDB.Bson;

using Web.Components.Features.Articles.Authorization;
using Web.Components.Features.Articles.Commands;
using Web.Components.Features.Articles.Entities;
using Web.Components.Features.Articles.Models;
using Web.Components.Features.Articles.Queries;
using Web.Components.Features.Articles.Services;
using Web.Data;

namespace Web.Components.Features.Articles.Handlers;

/// <summary>
///     Handles the article CQRS feature contract for create, read, update, and delete operations.
///     Every command that writes (Create, Update, Delete, Publish, Unpublish, Archive and Unarchive) checks the
///     rights of the server's own signed-in user, read from <see cref="AuthenticationStateProvider" />; without
///     one, nobody is signed in and they are refused. The queries check no rights.
/// </summary>
internal sealed class ArticleFeatureHandler(
	ArticleRepository repository,
	IValidator<CreateArticleCommand>? createValidator = null,
	IValidator<UpdateArticleCommand>? updateValidator = null,
	IFileStorage? fileStorage = null,
	AuthenticationStateProvider? authenticationStateProvider = null,
	IUploadRepository? uploadRepository = null)
	: IRequestHandler<CreateArticleCommand, Result<ArticleDto>>,
		IRequestHandler<GetArticlesQuery, Result<IReadOnlyList<ArticleDto>>>,
		IRequestHandler<GetArticleByIdQuery, Result<ArticleDto>>,
		IRequestHandler<GetArticleBySlugQuery, Result<ArticleDto>>,
		IRequestHandler<UpdateArticleCommand, Result<ArticleDto>>,
		IRequestHandler<DeleteArticleCommand, Result>,
		IRequestHandler<PublishArticleCommand, Result<ArticleDto>>,
		IRequestHandler<UnpublishArticleCommand, Result<ArticleDto>>,
		IRequestHandler<ArchiveArticleCommand, Result<ArticleDto>>,
		IRequestHandler<UnarchiveArticleCommand, Result<ArticleDto>>
{
	private const string EditRefused = "You don't have permission to change this article.";
	private const string CreateRefused = "You don't have permission to create articles.";
	private const string CreateAsAnotherRefused = "You can only create articles as yourself.";
	private const string ArchiveRefused = "Only administrators can archive or unarchive articles.";

	/// <inheritdoc />
	public async Task<Result<ArticleDto>> Handle(CreateArticleCommand request, CancellationToken cancellationToken)
	{
		var validationResult = createValidator is null
			? null
			: await createValidator.ValidateAsync(request, cancellationToken).ConfigureAwait(false);
		if (validationResult is { IsValid: false })
		{
			var message = validationResult.Errors.FirstOrDefault()?.ErrorMessage ?? "Article data is invalid.";
			return Result.Fail<ArticleDto>(message, ResultErrorCode.Validation);
		}

		var user = await GetCurrentUserAsync().ConfigureAwait(false);
		if (!ArticleAuthorizationService.CanCreateArticle(user))
		{
			return Result.Fail<ArticleDto>(CreateRefused, ResultErrorCode.Unauthorized);
		}

		// An Admin gets no exception: the Author snapshot is always the signed-in user's own. A blank id
		// identifies nobody, so a user without one creates nothing.
		var userId = ArticleAuthorizationService.GetCurrentUserId(user);
		if (request.Author is not { } author
			|| string.IsNullOrWhiteSpace(userId)
			|| !string.Equals(author.UserId, userId, StringComparison.Ordinal))
		{
			return Result.Fail<ArticleDto>(CreateAsAnotherRefused, ResultErrorCode.Unauthorized);
		}

		try
		{
			var article = Article.Create(request.Title, request.Content, author, request.Slug);
			if (request.Category is not null)
			{
				article.AssignCategory(request.Category);
			}

			var created = await repository.AddAsync(article, cancellationToken).ConfigureAwait(false);
			return Result.Ok(ArticleDto.FromEntity(created));
		}
		catch (ArgumentException ex)
		{
			return Result.Fail<ArticleDto>(ex.Message, ResultErrorCode.Validation);
		}
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<ArticleDto>>> Handle(GetArticlesQuery request,
		CancellationToken cancellationToken)
	{
		var articles = await repository.GetAllAsync(cancellationToken).ConfigureAwait(false);
		var dtoList = articles.Select(ArticleDto.FromEntity).ToList();
		return Result.Ok<IReadOnlyList<ArticleDto>>(dtoList.AsReadOnly());
	}

	/// <inheritdoc />
	public async Task<Result<ArticleDto>> Handle(GetArticleByIdQuery request, CancellationToken cancellationToken)
	{
		if (!ObjectId.TryParse(request.Id, out var id))
		{
			return Result.Fail<ArticleDto>("The article id is not valid.", ResultErrorCode.Validation);
		}

		var article = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
		if (article is null)
		{
			return Result.Fail<ArticleDto>("Article not found.", ResultErrorCode.NotFound);
		}

		return Result.Ok(ArticleDto.FromEntity(article));
	}

	/// <inheritdoc />
	public async Task<Result<ArticleDto>> Handle(GetArticleBySlugQuery request, CancellationToken cancellationToken)
	{
		var article = await repository.GetBySlugAsync(request.Slug, cancellationToken).ConfigureAwait(false);
		if (article is null)
		{
			return Result.Fail<ArticleDto>("Article not found.", ResultErrorCode.NotFound);
		}

		return Result.Ok(ArticleDto.FromEntity(article));
	}

	/// <inheritdoc />
	public async Task<Result<ArticleDto>> Handle(UpdateArticleCommand request, CancellationToken cancellationToken)
	{
		var validationResult = updateValidator is null
			? null
			: await updateValidator.ValidateAsync(request, cancellationToken).ConfigureAwait(false);
		if (validationResult is { IsValid: false })
		{
			var message = validationResult.Errors.FirstOrDefault()?.ErrorMessage ?? "Article data is invalid.";
			return Result.Fail<ArticleDto>(message, ResultErrorCode.Validation);
		}

		if (!ObjectId.TryParse(request.Id, out var id))
		{
			return Result.Fail<ArticleDto>("The article id is not valid.", ResultErrorCode.Validation);
		}

		var article = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
		if (article is null)
		{
			return Result.Fail<ArticleDto>("Article not found.", ResultErrorCode.NotFound);
		}

		if (await RefuseUnlessCanEditAsync(article).ConfigureAwait(false) is { } refused)
		{
			return refused;
		}

		try
		{
			var previousImages = article.ArticleImages;
			article.Update(request.Title, request.Content, request.Category, request.ClearCategory, request.Slug);
			var updated = await repository.UpdateAsync(article, cancellationToken).ConfigureAwait(false);
			await DeleteOrphanedImagesAsync(updated.Id, previousImages, updated.ArticleImages, cancellationToken)
				.ConfigureAwait(false);
			return Result.Ok(ArticleDto.FromEntity(updated));
		}
		catch (ArgumentException ex)
		{
			return Result.Fail<ArticleDto>(ex.Message, ResultErrorCode.Validation);
		}
	}

	/// <inheritdoc />
	public async Task<Result> Handle(DeleteArticleCommand request, CancellationToken cancellationToken)
	{
		if (!ObjectId.TryParse(request.Id, out var id))
		{
			return Result.Fail("The article id is not valid.", ResultErrorCode.Validation);
		}

		var article = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
		if (article is null)
		{
			return Result.Fail("Article not found.", ResultErrorCode.NotFound);
		}

		if (await RefuseUnlessCanEditAsync(article).ConfigureAwait(false) is not null)
		{
			return Result.Fail(EditRefused, ResultErrorCode.Unauthorized);
		}

		var deleted = await repository.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
		if (!deleted)
		{
			return Result.Fail("Article not found.", ResultErrorCode.NotFound);
		}

		await DeleteOrphanedImagesAsync(id, article.ArticleImages, [], cancellationToken).ConfigureAwait(false);
		return Result.Ok();
	}

	/// <summary>
	///     Removes uploaded images that <paramref name="previousImages" /> referenced but
	///     <paramref name="updatedImages" /> no longer does, once that change is actually persisted. A removed file
	///     is deleted only when all of these hold: no Article other than <paramref name="articleId" /> still lists
	///     it in its ArticleImages, in any state; an <see cref="Upload" /> record exists for it; and the signed-in
	///     user is that record's uploader or an Admin. So a file with no record is always kept, whoever removes it,
	///     and the right to edit the Article alone never deletes another user's upload. File names are compared regardless
	///     of case, and the file is looked up and deleted under its lowercase name. Once a file is deleted, its
	///     <see cref="Upload" /> record is deleted too, under that same name; the record of a file that's kept, or
	///     whose deletion fails, stays.
	/// </summary>
	private async Task DeleteOrphanedImagesAsync(
		ObjectId articleId,
		IReadOnlyList<ArticleImage> previousImages,
		IReadOnlyList<ArticleImage> updatedImages,
		CancellationToken cancellationToken)
	{
		if (fileStorage is null || uploadRepository is null)
		{
			return;
		}

		var user = await GetCurrentUserAsync().ConfigureAwait(false);
		foreach (var fileName in ArticleImageParser.FindRemoved(previousImages, updatedImages))
		{
			if (await repository.IsImageReferencedByOtherArticleAsync(fileName, articleId, cancellationToken)
				.ConfigureAwait(false))
			{
				continue;
			}

			var upload = await uploadRepository.GetByFileNameAsync(fileName, cancellationToken)
				.ConfigureAwait(false);
			if (upload is null || !IsUploaderOrAdmin(user, upload))
			{
				continue;
			}

			await fileStorage.DeleteFile(fileName).ConfigureAwait(false);
			await uploadRepository.DeleteByFileNameAsync(fileName, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	///     Says whether <paramref name="user" /> may cause the file of <paramref name="upload" /> to be deleted: an
	///     Admin, or the user whose non-blank id is the recorded uploader's, compared ordinally.
	/// </summary>
	private static bool IsUploaderOrAdmin(ClaimsPrincipal? user, Upload upload)
	{
		if (ArticleAuthorizationService.IsInRole(user, "Admin"))
		{
			return true;
		}

		// A blank id identifies nobody, so it uploaded nothing: two blank ids never match.
		var userId = ArticleAuthorizationService.GetCurrentUserId(user);
		return !string.IsNullOrWhiteSpace(userId)
			&& string.Equals(upload.UploaderUserId, userId, StringComparison.Ordinal);
	}

	/// <summary>
	///     Gets the server's signed-in user, or <c>null</c> when the handler was given no sign-in state.
	/// </summary>
	private async Task<ClaimsPrincipal?> GetCurrentUserAsync()
	{
		if (authenticationStateProvider is null)
		{
			return null;
		}

		// A handler keeps no state between requests: it reads the user afresh on every call, so it can't go stale.
#pragma warning disable BL0013
		var state = await authenticationStateProvider.GetAuthenticationStateAsync().ConfigureAwait(false);
#pragma warning restore BL0013
		return state.User;
	}

	/// <summary>
	///     Refuses the command unless the signed-in user may edit <paramref name="article" />: an Admin or its own
	///     Author. Returns <c>null</c> when the user is allowed.
	/// </summary>
	private async Task<Result<ArticleDto>?> RefuseUnlessCanEditAsync(Article article)
	{
		var user = await GetCurrentUserAsync().ConfigureAwait(false);
		return ArticleAuthorizationService.CanEditArticle(user, ArticleDto.FromEntity(article))
			? null
			: Result.Fail<ArticleDto>(EditRefused, ResultErrorCode.Unauthorized);
	}

	/// <summary>
	///     Refuses the command unless the signed-in user may Archive or Unarchive <paramref name="article" />: an
	///     Admin. Returns <c>null</c> when the user is allowed.
	/// </summary>
	private async Task<Result<ArticleDto>?> RefuseUnlessCanArchiveAsync(Article article)
	{
		var user = await GetCurrentUserAsync().ConfigureAwait(false);
		return ArticleAuthorizationService.CanArchiveArticle(user, ArticleDto.FromEntity(article))
			? null
			: Result.Fail<ArticleDto>(ArchiveRefused, ResultErrorCode.Unauthorized);
	}

	/// <inheritdoc />
	public async Task<Result<ArticleDto>> Handle(PublishArticleCommand request, CancellationToken cancellationToken)
	{
		if (!ObjectId.TryParse(request.Id, out var id))
		{
			return Result.Fail<ArticleDto>("The article id is not valid.", ResultErrorCode.Validation);
		}

		var article = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
		if (article is null)
		{
			return Result.Fail<ArticleDto>("Article not found.", ResultErrorCode.NotFound);
		}

		if (await RefuseUnlessCanEditAsync(article).ConfigureAwait(false) is { } refused)
		{
			return refused;
		}

		article.Publish();
		var updated = await repository.UpdateAsync(article, cancellationToken).ConfigureAwait(false);
		return Result.Ok(ArticleDto.FromEntity(updated));
	}

	/// <inheritdoc />
	public async Task<Result<ArticleDto>> Handle(UnpublishArticleCommand request, CancellationToken cancellationToken)
	{
		if (!ObjectId.TryParse(request.Id, out var id))
		{
			return Result.Fail<ArticleDto>("The article id is not valid.", ResultErrorCode.Validation);
		}

		var article = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
		if (article is null)
		{
			return Result.Fail<ArticleDto>("Article not found.", ResultErrorCode.NotFound);
		}

		if (await RefuseUnlessCanEditAsync(article).ConfigureAwait(false) is { } refused)
		{
			return refused;
		}

		article.Unpublish();
		var updated = await repository.UpdateAsync(article, cancellationToken).ConfigureAwait(false);
		return Result.Ok(ArticleDto.FromEntity(updated));
	}

	/// <inheritdoc />
	public async Task<Result<ArticleDto>> Handle(ArchiveArticleCommand request, CancellationToken cancellationToken)
	{
		if (!ObjectId.TryParse(request.Id, out var id))
		{
			return Result.Fail<ArticleDto>("The article id is not valid.", ResultErrorCode.Validation);
		}

		var article = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
		if (article is null)
		{
			return Result.Fail<ArticleDto>("Article not found.", ResultErrorCode.NotFound);
		}

		if (await RefuseUnlessCanArchiveAsync(article).ConfigureAwait(false) is { } refused)
		{
			return refused;
		}

		article.Archive();
		var updated = await repository.UpdateAsync(article, cancellationToken).ConfigureAwait(false);
		return Result.Ok(ArticleDto.FromEntity(updated));
	}

	/// <inheritdoc />
	public async Task<Result<ArticleDto>> Handle(UnarchiveArticleCommand request, CancellationToken cancellationToken)
	{
		if (!ObjectId.TryParse(request.Id, out var id))
		{
			return Result.Fail<ArticleDto>("The article id is not valid.", ResultErrorCode.Validation);
		}

		var article = await repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
		if (article is null)
		{
			return Result.Fail<ArticleDto>("Article not found.", ResultErrorCode.NotFound);
		}

		if (await RefuseUnlessCanArchiveAsync(article).ConfigureAwait(false) is { } refused)
		{
			return refused;
		}

		article.Unarchive();
		var updated = await repository.UpdateAsync(article, cancellationToken).ConfigureAwait(false);
		return Result.Ok(ArticleDto.FromEntity(updated));
	}
}

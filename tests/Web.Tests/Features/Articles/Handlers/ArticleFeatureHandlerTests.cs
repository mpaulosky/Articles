// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     ArticleFeatureHandlerTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using System.Security.Claims;

using Domain.Abstractions;

using FluentAssertions;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using MongoDB.Bson;

using Web.Components.Features.Articles.Commands;
using Web.Components.Features.Articles.Entities;
using Web.Components.Features.Articles.Handlers;
using Web.Components.Features.Articles.Queries;
using Web.Components.Features.Articles.Services;
using Web.Components.Features.Articles.Validators;
using Web.Components.Features.Categories.Models;
using Web.Data;
using Web.TestData;

namespace Web.Tests.Features.Articles.Handlers;

public class ArticleFeatureHandlerTests
{
	[Fact]
	public async Task CreateArticleCommandCreatesArticleAndReturnsDtoAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateSignedInUser("user-42", "Author"));
		var category = CategoryTestData.Dto(categoryName: "Technology", slug: "technology");
		var command = ArticleTestData.CreateCommand(
			title: "My first article",
			slug: "my-first-article",
			content: "This is the article body.",
			author: AuthorTestData.Create(userId: "user-42", name: "Ada Lovelace", email: "ada@example.com"),
			category: category);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value.Should().NotBeNull();
		result.Value!.Title.Should().Be("My first article");
		result.Value.Content.Should().Contain("article body");
		result.Value.Author.Name.Should().Be("Ada Lovelace");
		result.Value.Category.CategoryName.Should().Be("Technology");
	}

	[Fact]
	public async Task GetArticlesQueryReturnsArticlesOrderedByCreatedDateAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateSignedInUser("user-10", "Author"));
		var secondHandler = CreateHandler(context, CreateSignedInUser("user-20", "Author"));
		var first = ArticleTestData.CreateCommand(
			title: "First article",
			slug: "first-article",
			content: "Body one",
			author: AuthorTestData.Create(userId: "user-10", name: "First Author", email: "one@example.com"),
			category: CategoryTestData.Dto(categoryName: "General", slug: "general"));
		var second = ArticleTestData.CreateCommand(
			title: "Second article",
			slug: "second-article",
			content: "Body two",
			author: AuthorTestData.Create(userId: "user-20", name: "Second Author", email: "two@example.com"),
			category: CategoryTestData.Dto(categoryName: "News", slug: "news"));
		await handler.Handle(first, TestContext.Current.CancellationToken);
		await secondHandler.Handle(second, TestContext.Current.CancellationToken);

		// Act
		var result = await handler.Handle(new GetArticlesQuery(), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value.Should().HaveCount(2);
		result.Value!.Select(article => article.Title).Should().ContainInOrder("First article", "Second article");
	}

	[Fact]
	public async Task CreateArticleCommandReturnsValidationFailureForInvalidInputAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context), new CreateArticleCommandValidator());
		var command = new CreateArticleCommand("A", "a", "short", null!);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
	}

	[Fact]
	public async Task GetArticleByIdQueryReturnsValidationFailureForInvalidIdAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));

		// Act
		var result =
			await handler.Handle(new GetArticleByIdQuery("not-an-object-id"), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
	}

	[Fact]
	public async Task GetArticleByIdQueryReturnsNotFoundWhenArticleDoesNotExistAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var randomId = ObjectId.GenerateNewId().ToString();

		// Act
		var result = await handler.Handle(new GetArticleByIdQuery(randomId), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.NotFound);
		result.Error.Should().Be("Article not found.");
	}

	[Fact]
	public async Task GetArticleByIdQueryReturnsArticleWhenFoundAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateSignedInUser("author-1", "Author"));
		var createCommand = ArticleTestData.CreateCommand(
			title: "Existing Article",
			slug: "existing-article",
			content: "Existing Content",
			author: AuthorTestData.Create(userId: "author-1", name: "Author One", email: "author@example.com"));
		var createdResult = await handler.Handle(createCommand, TestContext.Current.CancellationToken);
		var articleId = createdResult.Value!.Id;

		// Act
		var result = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value.Should().NotBeNull();
		result.Value!.Id.Should().Be(articleId);
		result.Value.Title.Should().Be("Existing Article");
	}

	[Fact]
	public async Task GetArticleBySlugQueryReturnsNotFoundWhenArticleDoesNotExistAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));

		// Act
		var result =
			await handler.Handle(new GetArticleBySlugQuery("missing-slug"), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.NotFound);
		result.Error.Should().Be("Article not found.");
	}

	[Fact]
	public async Task GetArticleBySlugQueryReturnsArticleWhenFoundAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateSignedInUser("author-1", "Author"));
		var createCommand = ArticleTestData.CreateCommand(
			title: "Existing Article",
			slug: "existing-article",
			content: "Existing Content",
			author: AuthorTestData.Create(userId: "author-1", name: "Author One", email: "author@example.com"));
		var createdResult = await handler.Handle(createCommand, TestContext.Current.CancellationToken);
		var articleId = createdResult.Value!.Id;

		// Act
		var result =
			await handler.Handle(new GetArticleBySlugQuery("existing-article"), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value.Should().NotBeNull();
		result.Value!.Id.Should().Be(articleId);
		result.Value.Title.Should().Be("Existing Article");
	}

	[Fact]
	public async Task UpdateArticleCommandReturnsValidationFailureForInvalidInputAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context), updateValidator: new UpdateArticleCommandValidator());
		var command = ArticleTestData.UpdateCommand(ObjectId.GenerateNewId().ToString(), title: "", slug: "test-slug", content: "short");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
	}

	[Fact]
	public async Task UpdateArticleCommandReturnsValidationFailureForInvalidIdAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = ArticleTestData.UpdateCommand("invalid-id", title: "Valid Title", slug: "valid-title", content: "Valid Content here");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
		result.Error.Should().Be("The article id is not valid.");
	}

	[Fact]
	public async Task UpdateArticleCommandReturnsNotFoundWhenArticleDoesNotExistAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = ArticleTestData.UpdateCommand(ObjectId.GenerateNewId().ToString(), title: "Valid Title", slug: "valid-title", content: "Valid Content here");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.NotFound);
		result.Error.Should().Be("Article not found.");
	}

	[Fact]
	public async Task UpdateArticleCommandUpdatesArticleSuccessfullyAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateSignedInUser("user-1", "Author"));
		var category1 = CategoryTestData.Dto(categoryName: "Cat1", slug: "cat1");
		var category2 = CategoryTestData.Dto(categoryName: "Cat2", slug: "cat2");

		var createCommand = ArticleTestData.CreateCommand(
			title: "Initial Title",
			slug: "initial-title",
			content: "Initial Content",
			category: category1);
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);

		var updateCommand = ArticleTestData.UpdateCommand(
			created.Value!.Id,
			title: "Updated Title",
			slug: "updated-title",
			content: "Updated Content",
			category: category2);

		// Act
		var updateResult = await handler.Handle(updateCommand, TestContext.Current.CancellationToken);

		// Assert
		updateResult.Success.Should().BeTrue();
		updateResult.Value!.Title.Should().Be("Updated Title");
		updateResult.Value.Content.Should().Be("Updated Content");
		updateResult.Value.Category.CategoryName.Should().Be("Cat2");
	}

	[Fact]
	public async Task UpdateArticleCommandClearsCategorySuccessfullyAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateSignedInUser("user-1", "Author"));
		var category = CategoryTestData.Dto(categoryName: "Cat1", slug: "cat1");

		var createCommand = ArticleTestData.CreateCommand(
			title: "Initial Title",
			slug: "initial-title",
			content: "Initial Content",
			category: category);
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);

		var updateCommand = ArticleTestData.UpdateCommand(
			created.Value!.Id,
			title: "Updated Title",
			slug: "updated-title",
			content: "Updated Content",
			category: null,
			clearCategory: true);

		// Act
		var updateResult = await handler.Handle(updateCommand, TestContext.Current.CancellationToken);

		// Assert
		updateResult.Success.Should().BeTrue();
		updateResult.Value!.Category.Should().BeEquivalentTo(CategoryDto.Empty);
	}

	[Fact]
	public async Task DeleteArticleCommandReturnsValidationFailureForInvalidIdAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new DeleteArticleCommand("invalid-id");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
		result.Error.Should().Be("The article id is not valid.");
	}

	[Fact]
	public async Task DeleteArticleCommandReturnsNotFoundWhenArticleDoesNotExistAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new DeleteArticleCommand(ObjectId.GenerateNewId().ToString());

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.NotFound);
		result.Error.Should().Be("Article not found.");
	}

	[Fact]
	public async Task DeleteArticleCommandDeletesArticleSuccessfullyAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateSignedInUser("user-1", "Author"));
		var createCommand = ArticleTestData.CreateCommand(title: "To Delete", slug: "to-delete", content: "Content to delete");
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);

		var command = new DeleteArticleCommand(created.Value!.Id);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		var getResult = await handler.Handle(new GetArticleByIdQuery(created.Value.Id), TestContext.Current.CancellationToken);
		getResult.Success.Should().BeFalse();
		getResult.ErrorCode.Should().Be(ResultErrorCode.NotFound);
	}

	[Fact]
	public async Task PublishArticleCommandPublishesArticleAndSetsPublishedOnAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateAdminUser());
		var createCommand = ArticleTestData.CreateCommand(
			title: "Draft Article",
			slug: "draft-article",
			content: "Draft content",
			author: AuthorTestData.Create(userId: "admin-1"));
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);

		var command = new PublishArticleCommand(created.Value!.Id);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsPublished.Should().BeTrue();
		result.Value.PublishedOn.Should().NotBeNull();
	}

	[Fact]
	public async Task PublishArticleCommandReturnsNotFoundWhenArticleDoesNotExistAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new PublishArticleCommand(ObjectId.GenerateNewId().ToString());

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.NotFound);
	}

	[Fact]
	public async Task PublishArticleCommandReturnsValidationFailureForInvalidIdAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new PublishArticleCommand("invalid-id");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
	}

	[Fact]
	public async Task UnpublishArticleCommandUnpublishesArticleAndClearsPublishedOnAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateAdminUser());
		var createCommand = ArticleTestData.CreateCommand(
			title: "Live Article",
			slug: "live-article",
			content: "Live content",
			author: AuthorTestData.Create(userId: "admin-1"));
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);
		await handler.Handle(new PublishArticleCommand(created.Value!.Id), TestContext.Current.CancellationToken);

		var command = new UnpublishArticleCommand(created.Value.Id);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsPublished.Should().BeFalse();
		result.Value.PublishedOn.Should().BeNull();
	}

	[Fact]
	public async Task UnpublishArticleCommandReturnsNotFoundWhenArticleDoesNotExistAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new UnpublishArticleCommand(ObjectId.GenerateNewId().ToString());

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.NotFound);
	}

	[Fact]
	public async Task UnpublishArticleCommandReturnsValidationFailureForInvalidIdAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new UnpublishArticleCommand("invalid-id");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
	}

	[Fact]
	public async Task ArchiveArticleCommandArchivesArticleAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateAdminUser());
		var createCommand = ArticleTestData.CreateCommand(
			title: "Article To Archive",
			slug: "article-to-archive",
			content: "Content",
			author: AuthorTestData.Create(userId: "admin-1"));
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);

		var command = new ArchiveArticleCommand(created.Value!.Id);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsArchived.Should().BeTrue();
	}

	[Fact]
	public async Task ArchiveArticleCommandDoesNotChangePublishedStateAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateAdminUser());
		var createCommand = ArticleTestData.CreateCommand(
			title: "Live Archived Article",
			slug: "live-archived-article",
			content: "Content",
			author: AuthorTestData.Create(userId: "admin-1"));
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);
		await handler.Handle(new PublishArticleCommand(created.Value!.Id), TestContext.Current.CancellationToken);

		var command = new ArchiveArticleCommand(created.Value.Id);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsArchived.Should().BeTrue();
		result.Value.IsPublished.Should().BeTrue();
	}

	[Fact]
	public async Task ArchiveArticleCommandIsIdempotentWhenArticleIsAlreadyArchivedAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateAdminUser());
		var createCommand = ArticleTestData.CreateCommand(
			title: "Already Archived Article",
			slug: "already-archived-article",
			content: "Content",
			author: AuthorTestData.Create(userId: "admin-1"));
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);
		await handler.Handle(new ArchiveArticleCommand(created.Value!.Id), TestContext.Current.CancellationToken);

		var command = new ArchiveArticleCommand(created.Value.Id);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsArchived.Should().BeTrue();
	}

	[Fact]
	public async Task ArchiveArticleCommandReturnsNotFoundWhenArticleDoesNotExistAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new ArchiveArticleCommand(ObjectId.GenerateNewId().ToString());

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.NotFound);
	}

	[Fact]
	public async Task ArchiveArticleCommandReturnsValidationFailureForInvalidIdAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new ArchiveArticleCommand("invalid-id");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
	}

	[Fact]
	public async Task UnarchiveArticleCommandUnarchivesArticleAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateAdminUser());
		var createCommand = ArticleTestData.CreateCommand(
			title: "Article To Unarchive",
			slug: "article-to-unarchive",
			content: "Content",
			author: AuthorTestData.Create(userId: "admin-1"));
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);
		await handler.Handle(new ArchiveArticleCommand(created.Value!.Id), TestContext.Current.CancellationToken);

		var command = new UnarchiveArticleCommand(created.Value.Id);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsArchived.Should().BeFalse();
	}

	[Fact]
	public async Task UnarchiveArticleCommandIsIdempotentWhenArticleIsAlreadyUnarchivedAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateAdminUser());
		var createCommand = ArticleTestData.CreateCommand(
			title: "Already Unarchived Article",
			slug: "already-unarchived-article",
			content: "Content",
			author: AuthorTestData.Create(userId: "admin-1"));
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);

		var command = new UnarchiveArticleCommand(created.Value!.Id);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsArchived.Should().BeFalse();
	}

	[Fact]
	public async Task UnarchiveArticleCommandReturnsNotFoundWhenArticleDoesNotExistAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new UnarchiveArticleCommand(ObjectId.GenerateNewId().ToString());

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.NotFound);
	}

	[Fact]
	public async Task UnarchiveArticleCommandReturnsValidationFailureForInvalidIdAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));
		var command = new UnarchiveArticleCommand("invalid-id");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
	}

	[Fact]
	public async Task UpdateArticleCommandDeletesImagesRemovedFromContentAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var fileStorage = new RecordingFileStorage();
		var handler = CreateHandler(context, CreateSignedInUser("user-1", "Author"), fileStorage);
		var createCommand = ArticleTestData.CreateCommand(
			title: "Initial Title",
			slug: "initial-title",
			content: "Before ![](https://example.com/uploads/kept.jpg) and ![](https://example.com/uploads/removed.jpg) after");
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);

		var updateCommand = ArticleTestData.UpdateCommand(
			created.Value!.Id,
			title: "Updated Title",
			slug: "updated-title",
			content: "Before ![](https://example.com/uploads/kept.jpg) after");

		// Act
		var updateResult = await handler.Handle(updateCommand, TestContext.Current.CancellationToken);

		// Assert
		updateResult.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().Equal("removed.jpg");
	}

	[Fact]
	public async Task UpdateArticleCommandDeletesNothingWhenNoImagesAreRemovedAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var fileStorage = new RecordingFileStorage();
		var handler = CreateHandler(context, CreateSignedInUser("user-1", "Author"), fileStorage);
		var createCommand = ArticleTestData.CreateCommand(
			title: "Initial Title",
			slug: "initial-title",
			content: "Has ![](https://example.com/uploads/kept.jpg) image");
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);

		var updateCommand = ArticleTestData.UpdateCommand(
			created.Value!.Id,
			title: "Updated Title",
			slug: "updated-title",
			content: "Has ![](https://example.com/uploads/kept.jpg) image, still");

		// Act
		var updateResult = await handler.Handle(updateCommand, TestContext.Current.CancellationToken);

		// Assert
		updateResult.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().BeEmpty();
	}

	[Fact]
	public async Task DeleteArticleCommandDeletesAllOfTheArticlesImagesAsync()
	{
		// Arrange
		await using var context = CreateContext();
		var fileStorage = new RecordingFileStorage();
		var handler = CreateHandler(context, CreateSignedInUser("user-1", "Author"), fileStorage);
		var createCommand = ArticleTestData.CreateCommand(
			title: "To Delete",
			slug: "to-delete",
			content: "Has ![](https://example.com/uploads/first.jpg) and ![](https://example.com/uploads/second.jpg)");
		var created = await handler.Handle(createCommand, TestContext.Current.CancellationToken);

		var command = new DeleteArticleCommand(created.Value!.Id);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().BeEquivalentTo(["first.jpg", "second.jpg"]);
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task Handle_UpdateOrDeleteRemovingAFileAnotherArticleReferences_KeepsTheFile(string commandName)
	{
		// Arrange
		var databaseName = Guid.NewGuid().ToString();
		var firstId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-a",
			slug: "first-article",
			content: "First ![](/uploads/x.jpg) body");
		var secondId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-b",
			slug: "second-article",
			content: "Second ![](/uploads/x.jpg) body");
		var fileStorage = new RecordingFileStorage();
		await using var context = CreateContext(databaseName);
		var handler = CreateHandler(context, CreateSignedInUser("author-b", "Author"), fileStorage);

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, secondId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().BeEmpty();
		await using var readContext = CreateContext(databaseName);
		var first = await CreateHandler(readContext, CreateSignedInUser("author-a", "Author"))
			.Handle(new GetArticleByIdQuery(firstId), TestContext.Current.CancellationToken);
		first.Value!.Content.Should().Be("First ![](/uploads/x.jpg) body");
		var stored = await new ArticleRepository(readContext)
			.GetByIdAsync(ObjectId.Parse(firstId), TestContext.Current.CancellationToken);
		stored!.ArticleImages.Select(image => image.FileName).Should().Equal("x.jpg");
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task Handle_UpdateOrDeleteRemovingAFileNoOtherArticleReferences_DeletesTheFile(string commandName)
	{
		// Arrange
		var databaseName = Guid.NewGuid().ToString();
		await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-a",
			slug: "first-article",
			content: "First ![](/uploads/ay.jpg) body");
		var secondId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-b",
			slug: "second-article",
			content: "Second ![](/uploads/y.jpg) body");
		var fileStorage = new RecordingFileStorage();
		await using var context = CreateContext(databaseName);
		var handler = CreateHandler(context, CreateSignedInUser("author-b", "Author"), fileStorage);

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, secondId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().Equal("y.jpg");
	}

	[Theory]
	[InlineData("Reader")]
	[InlineData("Author")]
	[InlineData("Anonymous")]
	public async Task Handle_ArchiveArticleCommandFromNonAdmin_ReturnsUnauthorizedAndLeavesArticleNotArchived(
		string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(context, authorUserId: "author-1");
		var handler = CreateHandler(context, CreateUser(userKind, userId: "author-1"));

		// Act
		var result = await handler.Handle(new ArchiveArticleCommand(articleId), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		var stored = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);
		stored.Value!.IsArchived.Should().BeFalse();
	}

	[Theory]
	[InlineData("Reader")]
	[InlineData("Author")]
	[InlineData("Anonymous")]
	public async Task Handle_UnarchiveArticleCommandFromNonAdmin_ReturnsUnauthorizedAndLeavesArticleArchived(
		string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(context, authorUserId: "author-1");
		var archived = await CreateHandler(context, CreateAdminUser())
			.Handle(new ArchiveArticleCommand(articleId), TestContext.Current.CancellationToken);
		archived.Success.Should().BeTrue();
		var handler = CreateHandler(context, CreateUser(userKind, userId: "author-1"));

		// Act
		var result = await handler.Handle(new UnarchiveArticleCommand(articleId), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		var stored = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);
		stored.Value!.IsArchived.Should().BeTrue();
	}

	[Theory]
	[InlineData("Reader")]
	[InlineData("Author")]
	[InlineData("Anonymous")]
	public async Task Handle_PublishArticleCommandFromUserWhoCannotEdit_ReturnsUnauthorizedAndLeavesArticleDraft(
		string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(context, authorUserId: "author-2");
		var handler = CreateHandler(context, CreateUser(userKind, userId: "author-1"));

		// Act
		var result = await handler.Handle(new PublishArticleCommand(articleId), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		var stored = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);
		stored.Value!.IsPublished.Should().BeFalse();
		stored.Value.PublishedOn.Should().BeNull();
	}

	[Theory]
	[InlineData("Reader")]
	[InlineData("Author")]
	[InlineData("Anonymous")]
	public async Task Handle_UnpublishArticleCommandFromUserWhoCannotEdit_ReturnsUnauthorizedAndLeavesArticlePublished(
		string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(context, authorUserId: "author-2");
		var published = await CreateHandler(context, CreateAdminUser())
			.Handle(new PublishArticleCommand(articleId), TestContext.Current.CancellationToken);
		published.Success.Should().BeTrue();
		var handler = CreateHandler(context, CreateUser(userKind, userId: "author-1"));

		// Act
		var result = await handler.Handle(new UnpublishArticleCommand(articleId), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		var stored = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);
		stored.Value!.IsPublished.Should().BeTrue();
	}

	[Fact]
	public async Task Handle_PublishAndUnpublishArticleCommandFromOwnAuthor_Succeeds()
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(context, authorUserId: "author-1");
		var handler = CreateHandler(context, CreateUser("Author", userId: "author-1"));

		// Act
		var published = await handler.Handle(new PublishArticleCommand(articleId), TestContext.Current.CancellationToken);
		var unpublished = await handler.Handle(
			new UnpublishArticleCommand(articleId),
			TestContext.Current.CancellationToken);

		// Assert
		published.Success.Should().BeTrue();
		published.Value!.IsPublished.Should().BeTrue();
		published.Value.PublishedOn.Should().NotBeNull();
		unpublished.Success.Should().BeTrue();
		unpublished.Value!.IsPublished.Should().BeFalse();
		unpublished.Value.PublishedOn.Should().BeNull();
	}

	[Theory]
	[InlineData("Reader")]
	[InlineData("Author")]
	[InlineData("Anonymous")]
	public async Task Handle_UpdateArticleCommandFromUserWhoCannotEdit_ReturnsUnauthorizedAndLeavesArticleUnchanged(
		string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(context, authorUserId: "author-2");
		var handler = CreateHandler(context, CreateUser(userKind, userId: "author-1"));
		var command = ArticleTestData.UpdateCommand(
			articleId,
			title: "Updated Title",
			slug: "updated-title",
			content: "Updated content here.");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("You don't have permission to change this article.");
		var stored = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);
		stored.Value!.Title.Should().Be("My first article");
		stored.Value.Content.Should().Be("This is the article body.");
	}

	[Theory]
	[InlineData("Reader")]
	[InlineData("Author")]
	[InlineData("Anonymous")]
	public async Task Handle_DeleteArticleCommandFromUserWhoCannotEdit_ReturnsUnauthorizedAndKeepsArticleAndImages(
		string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(
			context,
			authorUserId: "author-2",
			content: "Has ![](https://example.com/uploads/kept.jpg) image");
		var fileStorage = new RecordingFileStorage();
		var handler = CreateHandler(context, CreateUser(userKind, userId: "author-1"), fileStorage);

		// Act
		var result = await handler.Handle(new DeleteArticleCommand(articleId), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("You don't have permission to change this article.");
		var stored = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);
		stored.Success.Should().BeTrue();
		stored.Value!.Id.Should().Be(articleId);
		fileStorage.DeletedFileNames.Should().BeEmpty();
	}

	[Theory]
	[InlineData("Admin")]
	[InlineData("Author")]
	public async Task Handle_UpdateArticleCommandFromAdminOrOwnAuthor_UpdatesArticle(string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(context, authorUserId: "author-1");
		var handler = CreateHandler(context, CreateUser(userKind, userId: "author-1"));
		var command = ArticleTestData.UpdateCommand(
			articleId,
			title: "Updated Title",
			slug: "updated-title",
			content: "Updated content here.");

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		var stored = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);
		stored.Value!.Title.Should().Be("Updated Title");
	}

	[Theory]
	[InlineData("Admin")]
	[InlineData("Author")]
	public async Task Handle_DeleteArticleCommandFromAdminOrOwnAuthor_DeletesArticle(string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(context, authorUserId: "author-1");
		var handler = CreateHandler(context, CreateUser(userKind, userId: "author-1"));

		// Act
		var result = await handler.Handle(new DeleteArticleCommand(articleId), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		var stored = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);
		stored.Success.Should().BeFalse();
		stored.ErrorCode.Should().Be(ResultErrorCode.NotFound);
	}

	[Theory]
	[InlineData("Reader")]
	[InlineData("Anonymous")]
	public async Task Handle_CreateArticleCommandFromUserWhoCannotCreate_ReturnsUnauthorizedAndStoresNothing(
		string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateUser(userKind, userId: "reader-1"));
		var command = ArticleTestData.CreateCommand(author: AuthorTestData.Create(userId: "reader-1"));

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("You don't have permission to create articles.");
		var stored = await handler.Handle(new GetArticlesQuery(), TestContext.Current.CancellationToken);
		stored.Value.Should().BeEmpty();
	}

	[Theory]
	[InlineData("Author")]
	[InlineData("Admin")]
	public async Task Handle_CreateArticleCommandWithAnotherUsersAuthorSnapshot_ReturnsUnauthorizedAndStoresNothing(
		string userKind)
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateUser(userKind, userId: "author-1"));
		var command = ArticleTestData.CreateCommand(author: AuthorTestData.Create(userId: "author-2"));

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("You can only create articles as yourself.");
		var stored = await handler.Handle(new GetArticlesQuery(), TestContext.Current.CancellationToken);
		stored.Value.Should().BeEmpty();
	}

	[Fact]
	public async Task Handle_CreateArticleCommandWithoutAuthorSnapshot_ReturnsUnauthorizedAndStoresNothing()
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateUser("Author", userId: "author-1"));
		var command = new CreateArticleCommand("My first article", "my-first-article", "This is the article body.", null!);

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("You can only create articles as yourself.");
		var stored = await handler.Handle(new GetArticlesQuery(), TestContext.Current.CancellationToken);
		stored.Value.Should().BeEmpty();
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public async Task Handle_CreateArticleCommandFromAuthorWithBlankUserId_ReturnsUnauthorizedAndStoresNothing(
		string blankUserId)
	{
		// Arrange
		await using var context = CreateContext();
		var handler = CreateHandler(context, CreateSignedInUser(blankUserId, "Author"));
		var command = ArticleTestData.CreateCommand(author: AuthorTestData.Create(userId: blankUserId));

		// Act
		var result = await handler.Handle(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("You can only create articles as yourself.");
		var stored = await handler.Handle(new GetArticlesQuery(), TestContext.Current.CancellationToken);
		stored.Value.Should().BeEmpty();
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	[InlineData("Publish")]
	public async Task Handle_EditCommandFromAuthorWithBlankUserIdOnArticleWithBlankAuthorId_ReturnsUnauthorized(
		string commandName)
	{
		// Arrange
		await using var context = CreateContext();
		var article = Article.Create(
			"My first article",
			"This is the article body.",
			AuthorTestData.Create(userId: string.Empty),
			"my-first-article");
		await new ArticleRepository(context).AddAsync(article, TestContext.Current.CancellationToken);
		var articleId = article.Id.ToString();
		var handler = CreateHandler(context, CreateSignedInUser(string.Empty, "Author"));

		// Act
		Result result = commandName switch
		{
			"Update" => await handler.Handle(
				ArticleTestData.UpdateCommand(articleId, title: "Updated Title", content: "Updated content here."),
				TestContext.Current.CancellationToken),
			"Delete" => await handler.Handle(new DeleteArticleCommand(articleId), TestContext.Current.CancellationToken),
			"Publish" => await handler.Handle(new PublishArticleCommand(articleId), TestContext.Current.CancellationToken),
			_ => throw new ArgumentOutOfRangeException(nameof(commandName), commandName, "Unknown command.")
		};

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
		result.Error.Should().Be("You don't have permission to change this article.");
		var stored = await handler.Handle(new GetArticleByIdQuery(articleId), TestContext.Current.CancellationToken);
		stored.Value!.Title.Should().Be("My first article");
		stored.Value.IsPublished.Should().BeFalse();
	}

	[Theory]
	[InlineData("Archive")]
	[InlineData("Unarchive")]
	[InlineData("Publish")]
	[InlineData("Unpublish")]
	[InlineData("Update")]
	[InlineData("Delete")]
	[InlineData("Create")]
	public async Task Handle_StateChangingCommandWithoutSignInState_ReturnsUnauthorized(string commandName)
	{
		// Arrange
		await using var context = CreateContext();
		var articleId = await CreateArticleAsync(context, authorUserId: "author-1");
		var handler = new ArticleFeatureHandler(new ArticleRepository(context));

		// Act
		Result result = commandName switch
		{
			"Archive" => await handler.Handle(new ArchiveArticleCommand(articleId), TestContext.Current.CancellationToken),
			"Unarchive" => await handler.Handle(
				new UnarchiveArticleCommand(articleId),
				TestContext.Current.CancellationToken),
			"Publish" => await handler.Handle(new PublishArticleCommand(articleId), TestContext.Current.CancellationToken),
			"Unpublish" => await handler.Handle(
				new UnpublishArticleCommand(articleId),
				TestContext.Current.CancellationToken),
			"Update" => await handler.Handle(
				ArticleTestData.UpdateCommand(articleId, title: "Updated Title", content: "Updated content here."),
				TestContext.Current.CancellationToken),
			"Delete" => await handler.Handle(new DeleteArticleCommand(articleId), TestContext.Current.CancellationToken),
			"Create" => await handler.Handle(
				ArticleTestData.CreateCommand(title: "Second article", slug: "second-article"),
				TestContext.Current.CancellationToken),
			_ => throw new ArgumentOutOfRangeException(nameof(commandName), commandName, "Unknown command.")
		};

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Unauthorized);
	}

	private static ArticlesMongoDbContext CreateContext()
	{
		var options = new DbContextOptionsBuilder<ArticlesMongoDbContext>()
			.UseInMemoryDatabase(Guid.NewGuid().ToString())
			.Options;

		return new ArticlesMongoDbContext(options);
	}

	/// <summary>
	///     Creates a context on the named in-memory database, so several contexts share one store. One context can't
	///     track two Articles that list the same file, since an ArticleImage's key is its file name, so each request
	///     gets its own, as in the app.
	/// </summary>
	private static ArticlesMongoDbContext CreateContext(string databaseName)
	{
		var options = new DbContextOptionsBuilder<ArticlesMongoDbContext>()
			.UseInMemoryDatabase(databaseName)
			.Options;

		return new ArticlesMongoDbContext(options);
	}

	/// <summary>
	///     Creates a Draft Article written by <paramref name="authorUserId" /> on its own context of the named
	///     database and returns its id.
	/// </summary>
	private static async Task<string> CreateArticleInDatabaseAsync(
		string databaseName,
		string authorUserId,
		string slug,
		string content)
	{
		await using var context = CreateContext(databaseName);
		var handler = CreateHandler(context, CreateSignedInUser(authorUserId, "Author"));
		var created = await handler.Handle(
			ArticleTestData.CreateCommand(slug: slug, content: content, author: AuthorTestData.Create(userId: authorUserId)),
			TestContext.Current.CancellationToken);

		return created.Value!.Id;
	}

	/// <summary>
	///     Removes every image of the Article <paramref name="articleId" />, by an Update to Content without them or by
	///     deleting the Article, as <paramref name="commandName" /> says.
	/// </summary>
	private static async Task<Result> RemoveTheArticlesImagesAsync(
		ArticleFeatureHandler handler,
		string commandName,
		string articleId)
	{
		return commandName switch
		{
			"Update" => await handler.Handle(
				ArticleTestData.UpdateCommand(articleId, slug: "second-article", content: "Second body, without the image."),
				TestContext.Current.CancellationToken),
			"Delete" => await handler.Handle(new DeleteArticleCommand(articleId), TestContext.Current.CancellationToken),
			_ => throw new ArgumentOutOfRangeException(nameof(commandName), commandName, "Unknown command.")
		};
	}

	/// <summary>
	///     Builds the handler as the app's DI does, with <paramref name="user" /> as the server's signed-in user.
	/// </summary>
	private static ArticleFeatureHandler CreateHandler(
		ArticlesMongoDbContext context,
		ClaimsPrincipal user,
		IFileStorage? fileStorage = null)
	{
		var services = new ServiceCollection()
			.AddSingleton<AuthenticationStateProvider>(new FixedAuthenticationStateProvider(user));
		if (fileStorage is not null)
		{
			services.AddSingleton(fileStorage);
		}

		return ActivatorUtilities.CreateInstance<ArticleFeatureHandler>(
			services.BuildServiceProvider(),
			new ArticleRepository(context));
	}

	/// <summary>
	///     Creates a Draft, not Archived Article written by <paramref name="authorUserId" /> and returns its id.
	/// </summary>
	private static async Task<string> CreateArticleAsync(
		ArticlesMongoDbContext context,
		string authorUserId,
		string content = "This is the article body.")
	{
		var handler = CreateHandler(context, CreateSignedInUser(authorUserId, "Author"));
		var created = await handler.Handle(
			ArticleTestData.CreateCommand(content: content, author: AuthorTestData.Create(userId: authorUserId)),
			TestContext.Current.CancellationToken);

		return created.Value!.Id;
	}

	private static ClaimsPrincipal CreateAdminUser()
	{
		return CreateSignedInUser("admin-1", "Admin");
	}

	private static ClaimsPrincipal CreateUser(string userKind, string userId)
	{
		return userKind switch
		{
			"Reader" => CreateSignedInUser("reader-1", "Reader"),
			"Author" => CreateSignedInUser(userId, "Author"),
			"Admin" => CreateAdminUser(),
			"Anonymous" => new ClaimsPrincipal(new ClaimsIdentity()),
			_ => throw new ArgumentOutOfRangeException(nameof(userKind), userKind, "Unknown kind of user.")
		};
	}

	private static ClaimsPrincipal CreateSignedInUser(string userId, string role)
	{
		Claim[] claims = [new(ClaimTypes.NameIdentifier, userId), new(ClaimTypes.Role, role)];
		return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
	}

	private sealed class FixedAuthenticationStateProvider(ClaimsPrincipal user) : AuthenticationStateProvider
	{
		public override Task<AuthenticationState> GetAuthenticationStateAsync()
		{
			return Task.FromResult(new AuthenticationState(user));
		}
	}

	private sealed class RecordingFileStorage : IFileStorage
	{
		public List<string> DeletedFileNames { get; } = [];

		public Task<string> AddFile(FileData fileData) => Task.FromResult(Guid.NewGuid().ToString());

		public Task DeleteFile(string fileName)
		{
			DeletedFileNames.Add(fileName);
			return Task.CompletedTask;
		}
	}
}

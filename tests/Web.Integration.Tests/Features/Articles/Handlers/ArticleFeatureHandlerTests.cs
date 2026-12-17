// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     ArticleFeatureHandlerTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Integration.Tests
// =============================================

using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

using MongoDB.Driver;

using Web.Components.Features.Articles.Commands;
using Web.Components.Features.Articles.Entities;
using Web.Components.Features.Articles.Handlers;
using Web.Components.Features.Articles.Queries;
using Web.Components.Features.Articles.Services;
using Web.Components.Features.Categories.Models;
using Web.Integration.Tests.Fixtures;
using Web.TestData;

namespace Web.Integration.Tests.Features.Articles.Handlers;

/// <summary>
///     Exercises <c>ArticleFeatureHandler</c> through the real mediator pipeline (as wired in
///     <c>Program.cs</c>: <c>AddMyMediator</c> plus <c>LoggingBehavior</c>) against a real MongoDB
///     container, instead of calling the handler directly. Business-logic edge cases (NotFound,
///     idempotency, category swaps, etc.) are already covered at the unit level in
///     <c>Web.Tests</c>; these tests confirm the pipeline wiring itself works for every request
///     type the handler serves. The tests of uploaded images another Article still lists call the handler
///     itself, on a context per request, as separate requests would. The tests of who may delete an upload
///     also store <c>Upload</c> records, through <c>UploadRepository</c> on the same database.
/// </summary>
[Collection(MongoTestCollectionDefinition.Name)]
public class ArticleFeatureHandlerTests
{
	private readonly MongoContainerFixture _fixture;

	public ArticleFeatureHandlerTests(MongoContainerFixture fixture)
	{
		_fixture = fixture;
	}

	[Fact]
	public async Task SendAsync_CreateArticleCommand_PersistsArticleAgainstTheRealMongoContainerAsync()
	{
		// Arrange
		await using var host = CreateHost();
		var command = ArticleTestData.CreateCommand(
			title: "First Article",
			slug: "first-article",
			category: CategoryDto.Empty);

		// Act
		var result = await host.Mediator.Send(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.Title.Should().Be("First Article");
	}

	[Fact]
	public async Task SendAsync_CreateArticleCommand_ReturnsValidationFailure_WhenTitleIsEmptyAsync()
	{
		// Arrange
		await using var host = CreateHost();
		var command = ArticleTestData.CreateCommand(
			title: string.Empty,
			slug: "first-article",
			category: CategoryDto.Empty);

		// Act
		var result = await host.Mediator.Send(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
	}

	[Fact]
	public async Task SendAsync_GetArticlesQuery_ReturnsSeededArticlesAsync()
	{
		// Arrange
		await using var host = CreateHost();
		await host.Mediator.Send(CreateCommand("first-article"), TestContext.Current.CancellationToken);
		await host.Mediator.Send(CreateCommand("second-article"), TestContext.Current.CancellationToken);

		// Act
		var result = await host.Mediator.Send(new GetArticlesQuery(), TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value.Should().HaveCount(2);
	}

	[Fact]
	public async Task SendAsync_GetArticleByIdQuery_ReturnsArticle_WhenFoundAsync()
	{
		// Arrange
		await using var host = CreateHost();
		var created = await host.Mediator.Send(CreateCommand("first-article"), TestContext.Current.CancellationToken);

		// Act
		var result = await host.Mediator.Send(
			new GetArticleByIdQuery(created.Value!.Id),
			TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.Id.Should().Be(created.Value.Id);
	}

	[Fact]
	public async Task SendAsync_GetArticleByIdQuery_ReturnsNotFound_WhenMissingAsync()
	{
		// Arrange
		await using var host = CreateHost();

		// Act
		var result = await host.Mediator.Send(
			new GetArticleByIdQuery(ObjectId.GenerateNewId().ToString()),
			TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.NotFound);
	}

	[Fact]
	public async Task SendAsync_GetArticleBySlugQuery_ReturnsArticle_WhenFoundAsync()
	{
		// Arrange
		await using var host = CreateHost();
		await host.Mediator.Send(CreateCommand("first-article"), TestContext.Current.CancellationToken);

		// Act
		var result = await host.Mediator.Send(
			new GetArticleBySlugQuery("first-article"),
			TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.Slug.Should().Be("first-article");
	}

	[Fact]
	public async Task SendAsync_UpdateArticleCommand_PersistsChangesAgainstTheRealMongoContainerAsync()
	{
		// Arrange
		await using var host = CreateHost();
		var created = await host.Mediator.Send(CreateCommand("first-article"), TestContext.Current.CancellationToken);
		var command = ArticleTestData.UpdateCommand(created.Value!.Id, title: "Updated Title", slug: "first-article", content: "Updated content.");

		// Act
		var result = await host.Mediator.Send(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.Title.Should().Be("Updated Title");
	}

	[Fact]
	public async Task SendAsync_UpdateArticleCommand_ReturnsValidationFailure_WhenTitleIsEmptyAsync()
	{
		// Arrange
		await using var host = CreateHost();
		var created = await host.Mediator.Send(CreateCommand("first-article"), TestContext.Current.CancellationToken);
		var command = ArticleTestData.UpdateCommand(created.Value!.Id, title: string.Empty, slug: "first-article", content: "Updated content.");

		// Act
		var result = await host.Mediator.Send(command, TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeFalse();
		result.ErrorCode.Should().Be(ResultErrorCode.Validation);
	}

	[Fact]
	public async Task SendAsync_DeleteArticleCommand_RemovesArticleAgainstTheRealMongoContainerAsync()
	{
		// Arrange
		await using var host = CreateHost();
		var created = await host.Mediator.Send(CreateCommand("first-article"), TestContext.Current.CancellationToken);

		// Act
		var result = await host.Mediator.Send(
			new DeleteArticleCommand(created.Value!.Id),
			TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		var lookup = await host.Mediator.Send(
			new GetArticleByIdQuery(created.Value.Id),
			TestContext.Current.CancellationToken);
		lookup.ErrorCode.Should().Be(ResultErrorCode.NotFound);
	}

	[Fact]
	public async Task SendAsync_PublishArticleCommand_SetsPublishedOnAgainstTheRealMongoContainerAsync()
	{
		// Arrange
		await using var host = CreateHost(CreateAdminUser());
		var created = await host.Mediator.Send(CreateCommand("first-article", authorUserId: "admin-1"), TestContext.Current.CancellationToken);

		// Act
		var result = await host.Mediator.Send(
			new PublishArticleCommand(created.Value!.Id),
			TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsPublished.Should().BeTrue();
		result.Value.PublishedOn.Should().NotBeNull();
	}

	[Fact]
	public async Task SendAsync_UnpublishArticleCommand_ClearsPublishedOnAgainstTheRealMongoContainerAsync()
	{
		// Arrange
		await using var host = CreateHost(CreateAdminUser());
		var created = await host.Mediator.Send(CreateCommand("first-article", authorUserId: "admin-1"), TestContext.Current.CancellationToken);
		await host.Mediator.Send(new PublishArticleCommand(created.Value!.Id), TestContext.Current.CancellationToken);

		// Act
		var result = await host.Mediator.Send(
			new UnpublishArticleCommand(created.Value.Id),
			TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsPublished.Should().BeFalse();
		result.Value.PublishedOn.Should().BeNull();
	}

	[Fact]
	public async Task SendAsync_ArchiveArticleCommand_SetsIsArchivedAgainstTheRealMongoContainerAsync()
	{
		// Arrange
		await using var host = CreateHost(CreateAdminUser());
		var created = await host.Mediator.Send(CreateCommand("first-article", authorUserId: "admin-1"), TestContext.Current.CancellationToken);

		// Act
		var result = await host.Mediator.Send(
			new ArchiveArticleCommand(created.Value!.Id),
			TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsArchived.Should().BeTrue();
	}

	[Fact]
	public async Task SendAsync_UnarchiveArticleCommand_ClearsIsArchivedAgainstTheRealMongoContainerAsync()
	{
		// Arrange
		await using var host = CreateHost(CreateAdminUser());
		var created = await host.Mediator.Send(CreateCommand("first-article", authorUserId: "admin-1"), TestContext.Current.CancellationToken);
		await host.Mediator.Send(new ArchiveArticleCommand(created.Value!.Id), TestContext.Current.CancellationToken);

		// Act
		var result = await host.Mediator.Send(
			new UnarchiveArticleCommand(created.Value.Id),
			TestContext.Current.CancellationToken);

		// Assert
		result.Success.Should().BeTrue();
		result.Value!.IsArchived.Should().BeFalse();
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task Handle_UpdateOrDeleteRemovingAFileAnotherArticleReferences_KeepsTheFileAndItsUploadRecord(
		string commandName)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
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
		await SaveUploadAsync(databaseName, "x.jpg", uploaderUserId: "author-b");
		var fileStorage = new RecordingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser("author-b", "Author"),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, secondId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().BeEmpty();
		await using var readContext = _fixture.CreateContext(databaseName);
		var first = await CreateHandler(readContext, CreateSignedInUser("author-a", "Author"))
			.Handle(new GetArticleByIdQuery(firstId), TestContext.Current.CancellationToken);
		first.Value!.Content.Should().Be("First ![](/uploads/x.jpg) body");
		var stored = await new ArticleRepository(readContext)
			.GetByIdAsync(ObjectId.Parse(firstId), TestContext.Current.CancellationToken);
		stored!.ArticleImages.Select(image => image.FileName).Should().Equal("x.jpg");
		var upload = await CreateUploadRepository(databaseName)
			.GetByFileNameAsync("x.jpg", TestContext.Current.CancellationToken);
		upload.Should().NotBeNull();
		upload!.UploaderUserId.Should().Be("author-b");
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task Handle_UpdateOrDeleteRemovingAFileNoOtherArticleReferences_DeletesTheFile(string commandName)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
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
		await SaveUploadAsync(databaseName, "y.jpg", uploaderUserId: "author-b");
		var fileStorage = new RecordingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser("author-b", "Author"),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, secondId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().Equal("y.jpg");
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task Handle_UpdateOrDeleteRemovingAFileAnotherArticleReferencesInAnotherCase_KeepsTheFile(
		string commandName)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		var firstId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-a",
			slug: "first-article",
			content: "First ![](/uploads/x.jpg) body");
		var secondId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-b",
			slug: "second-article",
			content: "Second ![](/uploads/X.jpg) body");
		var secondFileNames = await ReadStoredImageFileNamesAsync(databaseName, secondId);
		await SaveUploadAsync(databaseName, "x.jpg", uploaderUserId: "author-b");
		var fileStorage = new RecordingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser("author-b", "Author"),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, secondId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().BeEmpty();
		secondFileNames.Should().Equal("x.jpg");
		await using var readContext = _fixture.CreateContext(databaseName);
		var stored = await new ArticleRepository(readContext)
			.GetByIdAsync(ObjectId.Parse(firstId), TestContext.Current.CancellationToken);
		stored!.ArticleImages.Select(image => image.FileName).Should().Equal("x.jpg");
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task Handle_UpdateOrDeleteRemovingAFileStoredInUpperCaseThatAnotherArticleReferences_KeepsTheFile(
		string commandName)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-a",
			slug: "first-article",
			content: "First ![](/uploads/x.jpg) body");
		var secondId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-b",
			slug: "second-article",
			content: "Second ![](/uploads/X.jpg) body");
		await StoreTheFirstImageUnderTheFileNameAsync(databaseName, secondId, "X.jpg");
		await SaveUploadAsync(databaseName, "x.jpg", uploaderUserId: "author-b");
		var fileStorage = new RecordingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser("author-b", "Author"),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, secondId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().BeEmpty();
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task Handle_UpdateOrDeleteRemovingAFileStoredInUpperCase_DeletesTheLowercaseFile(string commandName)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		var articleId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-b",
			slug: "second-article",
			content: "Second ![](/uploads/Y.jpg) body");
		await StoreTheFirstImageUnderTheFileNameAsync(databaseName, articleId, "Y.jpg");
		await SaveUploadAsync(databaseName, "y.jpg", uploaderUserId: "author-b");
		var fileStorage = new RecordingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser("author-b", "Author"),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, articleId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().Equal("y.jpg");
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task Handle_UpdateOrDeleteRemovingAFileStoredInUpperCase_DeletesTheLowercaseFilesUploadRecord(
		string commandName)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		var articleId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-b",
			slug: "second-article",
			content: "Second ![](/uploads/Y.jpg) body");
		await StoreTheFirstImageUnderTheFileNameAsync(databaseName, articleId, "Y.jpg");
		await SaveUploadAsync(databaseName, "y.jpg", uploaderUserId: "author-b");
		var fileStorage = new RecordingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser("author-b", "Author"),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, articleId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().Equal("y.jpg");
		var upload = await CreateUploadRepository(databaseName)
			.GetByFileNameAsync("y.jpg", TestContext.Current.CancellationToken);
		upload.Should().BeNull();
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task
		Handle_UpdateOrDeleteByAnotherAuthorRemovingAnUploadNoOtherArticleLists_KeepsTheFileAndItsUploadRecord(
			string commandName)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		await SaveUploadAsync(databaseName, "z.jpg", uploaderUserId: "author-a");
		var secondId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-b",
			slug: "second-article",
			content: "Second ![](/uploads/z.jpg) body");
		var fileStorage = new RecordingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser("author-b", "Author"),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, secondId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().BeEmpty();
		var upload = await CreateUploadRepository(databaseName)
			.GetByFileNameAsync("z.jpg", TestContext.Current.CancellationToken);
		upload.Should().NotBeNull();
		upload!.UploaderUserId.Should().Be("author-a");
	}

	[Theory]
	[InlineData("Update", "author-a", "Author")]
	[InlineData("Delete", "author-a", "Author")]
	[InlineData("Update", "admin-1", "Admin")]
	[InlineData("Delete", "admin-1", "Admin")]
	public async Task
		Handle_UpdateOrDeleteByTheUploaderOrAnAdminRemovingAnUploadNoOtherArticleLists_DeletesTheFileAndItsUploadRecord(
			string commandName,
			string removerUserId,
			string removerRole)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		await SaveUploadAsync(databaseName, "z.jpg", uploaderUserId: "author-a");
		var secondId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-a",
			slug: "second-article",
			content: "Second ![](/uploads/z.jpg) body");
		var fileStorage = new RecordingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser(removerUserId, removerRole),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, secondId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().Equal("z.jpg");
		var upload = await CreateUploadRepository(databaseName)
			.GetByFileNameAsync("z.jpg", TestContext.Current.CancellationToken);
		upload.Should().BeNull();
	}

	[Theory]
	[InlineData("Update")]
	[InlineData("Delete")]
	public async Task Handle_UpdateOrDeleteWhenDeletingTheFileFails_KeepsTheUploadRecord(string commandName)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		await SaveUploadAsync(databaseName, "z.jpg", uploaderUserId: "author-a");
		var articleId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-a",
			slug: "second-article",
			content: "Second ![](/uploads/z.jpg) body");
		var fileStorage = new FailingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser("author-a", "Author"),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var act = () => RemoveTheArticlesImagesAsync(handler, commandName, articleId);

		// Assert
		(await act.Should().ThrowAsync<IOException>()).WithMessage("The file z.jpg can't be deleted.");
		fileStorage.AttemptedFileNames.Should().Equal("z.jpg");
		var upload = await CreateUploadRepository(databaseName)
			.GetByFileNameAsync("z.jpg", TestContext.Current.CancellationToken);
		upload.Should().NotBeNull();
		upload!.UploaderUserId.Should().Be("author-a");
	}

	[Theory]
	[InlineData("Update", "author-b", "Author")]
	[InlineData("Delete", "author-b", "Author")]
	[InlineData("Update", "admin-1", "Admin")]
	[InlineData("Delete", "admin-1", "Admin")]
	public async Task Handle_UpdateOrDeleteRemovingAFileWithNoUploadRecord_KeepsTheFile(
		string commandName,
		string removerUserId,
		string removerRole)
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		var secondId = await CreateArticleInDatabaseAsync(
			databaseName,
			authorUserId: "author-b",
			slug: "second-article",
			content: "Second ![](/uploads/w.jpg) body");
		var fileStorage = new RecordingFileStorage();
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(
			context,
			CreateSignedInUser(removerUserId, removerRole),
			fileStorage,
			CreateUploadRepository(databaseName));

		// Act
		var result = await RemoveTheArticlesImagesAsync(handler, commandName, secondId);

		// Assert
		result.Success.Should().BeTrue();
		fileStorage.DeletedFileNames.Should().BeEmpty();
	}

	private static CreateArticleCommand CreateCommand(string slug, string authorUserId = "user-1")
	{
		return ArticleTestData.CreateCommand(
			title: "First Article",
			slug: slug,
			author: AuthorTestData.Create(userId: authorUserId),
			category: CategoryDto.Empty);
	}

	private static ClaimsPrincipal CreateAdminUser()
	{
		return CreateSignedInUser("admin-1", "Admin");
	}

	/// <summary>
	///     The Author <c>user-1</c>, whose id is the default Author snapshot of <see cref="ArticleTestData" />.
	/// </summary>
	private static ClaimsPrincipal CreateAuthorUser()
	{
		return CreateSignedInUser("user-1", "Author");
	}

	private static ClaimsPrincipal CreateSignedInUser(string userId, string role)
	{
		Claim[] claims = [new(ClaimTypes.NameIdentifier, userId), new(ClaimTypes.Role, role)];
		return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
	}

	/// <summary>
	///     Builds the handler as the app's DI does, on <paramref name="context" />, with <paramref name="user" /> as
	///     the server's signed-in user, <paramref name="fileStorage" />, when given, as its file storage and
	///     <paramref name="uploadRepository" />, when given, as its record of who uploaded each file.
	/// </summary>
	private static ArticleFeatureHandler CreateHandler(
		ArticlesMongoDbContext context,
		ClaimsPrincipal user,
		IFileStorage? fileStorage = null,
		IUploadRepository? uploadRepository = null)
	{
		var services = new ServiceCollection()
			.AddSingleton<AuthenticationStateProvider>(new FixedAuthenticationStateProvider(user));
		if (fileStorage is not null)
		{
			services.AddSingleton(fileStorage);
		}

		if (uploadRepository is not null)
		{
			services.AddSingleton(uploadRepository);
		}

		return ActivatorUtilities.CreateInstance<ArticleFeatureHandler>(
			services.BuildServiceProvider(),
			new ArticleRepository(context));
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

	private static string CreateDatabaseName()
	{
		return $"{nameof(ArticleFeatureHandlerTests)}-{Guid.NewGuid()}";
	}

	/// <summary>
	///     Builds an <c>UploadRepository</c> on the named database, as the app's DI does: on the context factory.
	/// </summary>
	private UploadRepository CreateUploadRepository(string databaseName)
	{
		return new UploadRepository(_fixture.CreateContextFactory(databaseName));
	}

	/// <summary>
	///     Creates a Draft Article written by <paramref name="authorUserId" /> on its own context of the named
	///     database, as one request of the app would, and returns its id.
	/// </summary>
	private async Task<string> CreateArticleInDatabaseAsync(
		string databaseName,
		string authorUserId,
		string slug,
		string content)
	{
		await using var context = _fixture.CreateContext(databaseName);
		var handler = CreateHandler(context, CreateSignedInUser(authorUserId, "Author"));
		var created = await handler.Handle(
			ArticleTestData.CreateCommand(
				slug: slug,
				content: content,
				author: AuthorTestData.Create(userId: authorUserId),
				category: CategoryDto.Empty),
			TestContext.Current.CancellationToken);

		return created.Value!.Id;
	}

	/// <summary>
	///     Saves the <c>Upload</c> record of <paramref name="fileName" />, uploaded by
	///     <paramref name="uploaderUserId" />, in the named database, as the editor's request would.
	/// </summary>
	private async Task SaveUploadAsync(string databaseName, string fileName, string uploaderUserId)
	{
		await CreateUploadRepository(databaseName).AddAsync(
			new Upload(fileName, uploaderUserId, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)),
			TestContext.Current.CancellationToken);
	}

	/// <summary>
	///     Reads the file names in an Article's stored <c>articleImages</c> straight from MongoDB, as they were saved.
	/// </summary>
	private async Task<List<string>> ReadStoredImageFileNamesAsync(string databaseName, string articleId)
	{
		var articles = new MongoClient(_fixture.ConnectionString)
			.GetDatabase(databaseName)
			.GetCollection<BsonDocument>("articles");
		var document = await articles
			.Find(Builders<BsonDocument>.Filter.Eq("_id", ObjectId.Parse(articleId)))
			.SingleAsync(TestContext.Current.CancellationToken);
		return [.. document["articleImages"].AsBsonArray.Select(image => image["fileName"].AsString)];
	}

	/// <summary>
	///     Stores the first ArticleImage of the Article <paramref name="articleId" /> under
	///     <paramref name="fileName" />, written straight to MongoDB, as an Article saved before file names were
	///     lowercased holds it. It checks that the stored name is then <paramref name="fileName" />, exactly.
	/// </summary>
	private async Task StoreTheFirstImageUnderTheFileNameAsync(string databaseName, string articleId, string fileName)
	{
		var articles = new MongoClient(_fixture.ConnectionString)
			.GetDatabase(databaseName)
			.GetCollection<BsonDocument>("articles");
		var byId = Builders<BsonDocument>.Filter.Eq("_id", ObjectId.Parse(articleId));
		await articles.UpdateOneAsync(
			byId,
			Builders<BsonDocument>.Update.Set("articleImages.0.fileName", fileName),
			cancellationToken: TestContext.Current.CancellationToken);
		var document = await articles.Find(byId).SingleAsync(TestContext.Current.CancellationToken);
		document["articleImages"][0]["fileName"].AsString.Should().Be(fileName);
	}

	/// <summary>
	///     Builds the host with <paramref name="user" /> as the signed-in user, or the Author <c>user-1</c>.
	/// </summary>
	private MediatorTestHost CreateHost(ClaimsPrincipal? user = null)
	{
		return MediatorTestHost.Create(
			_fixture,
			$"{nameof(ArticleFeatureHandlerTests)}-{Guid.NewGuid()}",
			user ?? CreateAuthorUser());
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

	/// <summary>
	///     A file storage that can't delete: it records each file name it's asked to delete, and then fails.
	/// </summary>
	private sealed class FailingFileStorage : IFileStorage
	{
		public List<string> AttemptedFileNames { get; } = [];

		public Task<string> AddFile(FileData fileData) => Task.FromResult(Guid.NewGuid().ToString());

		public Task DeleteFile(string fileName)
		{
			AttemptedFileNames.Add(fileName);
			return Task.FromException(new IOException($"The file {fileName} can't be deleted."));
		}
	}
}

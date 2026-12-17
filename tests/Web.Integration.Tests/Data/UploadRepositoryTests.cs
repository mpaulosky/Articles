// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     UploadRepositoryTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Integration.Tests
// =============================================

using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

using MongoDB.Driver;

using Web.Components.Features.Articles.Entities;
using Web.Components.Features.AuthInfo.Entities;
using Web.Integration.Tests.Fixtures;

namespace Web.Integration.Tests.Data;

/// <summary>
///     Exercises <see cref="UploadRepository" /> against a real MongoDB container. The tests of what an
///     <c>Upload</c> save shares with an Article save register the services as <c>Program.cs</c> does, so the
///     repositories of one scope are the ones a request of the app gets.
/// </summary>
[Collection(MongoTestCollectionDefinition.Name)]
public class UploadRepositoryTests
{
	private static readonly DateTime UploadedAt = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

	private readonly MongoContainerFixture _fixture;

	public UploadRepositoryTests(MongoContainerFixture fixture)
	{
		_fixture = fixture;
	}

	[Fact]
	public async Task AddAsync_InsertFailsForAFileNameAlreadyRecorded_LeavesNothingALaterArticleSaveWrites()
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		await using var provider = CreateServicesAsProgramDoes(databaseName);
		await using (var firstScope = provider.CreateAsyncScope())
		{
			await firstScope.ServiceProvider.GetRequiredService<IUploadRepository>().AddAsync(
				new Upload("dup.jpg", "author-a", UploadedAt),
				TestContext.Current.CancellationToken);
		}

		await using var secondScope = provider.CreateAsyncScope();
		var uploads = secondScope.ServiceProvider.GetRequiredService<IUploadRepository>();
		var articles = secondScope.ServiceProvider.GetRequiredService<ArticleRepository>();
		var article = Article.Create("Title", "Content", new AuthorDto("author-b", "Author", "author@example.com"));

		// Act
		var addTheSameFileName = () => uploads.AddAsync(
			new Upload("dup.jpg", "author-b", new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc)),
			TestContext.Current.CancellationToken);
		await addTheSameFileName.Should().ThrowAsync<MongoBulkWriteException<BsonDocument>>();
		await articles.AddAsync(article, TestContext.Current.CancellationToken);

		// Assert
		await using var readContext = _fixture.CreateContext(databaseName);
		var storedArticle = await readContext.Articles.AsNoTracking()
			.SingleOrDefaultAsync(stored => stored.Id == article.Id, TestContext.Current.CancellationToken);
		storedArticle!.Title.Should().Be("Title");
		var storedUpload = await readContext.Uploads.AsNoTracking()
			.SingleAsync(stored => stored.FileName == "dup.jpg", TestContext.Current.CancellationToken);
		storedUpload.UploaderUserId.Should().Be("author-a");
	}

	[Fact]
	public async Task AddAsync_ScopesContextTracksAnUnsavedArticle_SavesOnlyTheUpload()
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		await using var provider = CreateServicesAsProgramDoes(databaseName);
		await using var scope = provider.CreateAsyncScope();
		var article = Article.Create("Title", "Content", new AuthorDto("author-a", "Author", "author@example.com"));
		scope.ServiceProvider.GetRequiredService<ArticlesMongoDbContext>().Add(article);
		var uploads = scope.ServiceProvider.GetRequiredService<IUploadRepository>();

		// Act
		await uploads.AddAsync(new Upload("only.jpg", "author-a", UploadedAt), TestContext.Current.CancellationToken);

		// Assert
		await using var readContext = _fixture.CreateContext(databaseName);
		var storedUpload = await readContext.Uploads.AsNoTracking()
			.SingleAsync(stored => stored.FileName == "only.jpg", TestContext.Current.CancellationToken);
		storedUpload.UploaderUserId.Should().Be("author-a");
		var storedArticles = await readContext.Articles.AsNoTracking()
			.Where(stored => stored.Id == article.Id)
			.ToListAsync(TestContext.Current.CancellationToken);
		storedArticles.Should().BeEmpty();
	}

	[Fact]
	public async Task DeleteByFileNameAsync_RecordExists_DeletesOnlyThatRecord()
	{
		// Arrange
		var repository = new UploadRepository(_fixture.CreateContextFactory(CreateDatabaseName()));
		// The record to keep is stored first, so a delete that takes the first record it finds takes the wrong one.
		await repository.AddAsync(new Upload("b.jpg", "author-b", UploadedAt), TestContext.Current.CancellationToken);
		await repository.AddAsync(new Upload("a.jpg", "author-a", UploadedAt), TestContext.Current.CancellationToken);

		// Act
		await repository.DeleteByFileNameAsync("a.jpg", TestContext.Current.CancellationToken);

		// Assert
		var deleted = await repository.GetByFileNameAsync("a.jpg", TestContext.Current.CancellationToken);
		deleted.Should().BeNull();
		var kept = await repository.GetByFileNameAsync("b.jpg", TestContext.Current.CancellationToken);
		kept.Should().NotBeNull();
		kept!.UploaderUserId.Should().Be("author-b");
	}

	[Fact]
	public async Task DeleteByFileNameAsync_NoRecordHasTheFileName_CompletesAndKeepsTheOtherRecords()
	{
		// Arrange
		var repository = new UploadRepository(_fixture.CreateContextFactory(CreateDatabaseName()));
		await repository.AddAsync(new Upload("b.jpg", "author-b", UploadedAt), TestContext.Current.CancellationToken);

		// Act
		var act = () => repository.DeleteByFileNameAsync("missing.jpg", TestContext.Current.CancellationToken);

		// Assert
		await act.Should().NotThrowAsync();
		var kept = await repository.GetByFileNameAsync("b.jpg", TestContext.Current.CancellationToken);
		kept.Should().NotBeNull();
		kept!.UploaderUserId.Should().Be("author-b");
	}

	[Fact]
	public async Task DeleteByFileNameAsync_AnotherRequestDeletesTheRecordFirst_CompletesAndKeepsTheOtherRecords()
	{
		// Arrange
		var databaseName = CreateDatabaseName();
		var setUp = new UploadRepository(_fixture.CreateContextFactory(databaseName));
		await setUp.AddAsync(new Upload("b.jpg", "author-b", UploadedAt), TestContext.Current.CancellationToken);
		await setUp.AddAsync(new Upload("a.jpg", "author-a", UploadedAt), TestContext.Current.CancellationToken);
		var otherRequest = new DeletesTheRecordBeforeTheSave(_fixture.ConnectionString, databaseName, "a.jpg");
		var repository = new UploadRepository(new InterceptedContextFactory(
			_fixture.ConnectionString,
			databaseName,
			otherRequest));

		// Act
		var act = () => repository.DeleteByFileNameAsync("a.jpg", TestContext.Current.CancellationToken);

		// Assert
		await act.Should().NotThrowAsync();
		otherRequest.DeletedCount.Should().Be(1);
		var deleted = await setUp.GetByFileNameAsync("a.jpg", TestContext.Current.CancellationToken);
		deleted.Should().BeNull();
		var kept = await setUp.GetByFileNameAsync("b.jpg", TestContext.Current.CancellationToken);
		kept.Should().NotBeNull();
		kept!.UploaderUserId.Should().Be("author-b");
	}

	private static string CreateDatabaseName()
	{
		return $"{nameof(UploadRepositoryTests)}-{Guid.NewGuid()}";
	}

	/// <summary>
	///     Registers the context factory and the two repositories as <c>Program.cs</c> does, on the named database.
	/// </summary>
	private ServiceProvider CreateServicesAsProgramDoes(string databaseName)
	{
		var services = new ServiceCollection();
		services.AddDbContextFactory<ArticlesMongoDbContext>(options => options
			.UseMongoDB(_fixture.ConnectionString, databaseName)
			// Each test's database builds its own internal EF Core service provider, as
			// MongoContainerFixture.CreateContext does: intentional isolation, not a leak.
			.ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning)));
		services.AddScoped<ArticleRepository>();
		services.AddScoped<IUploadRepository, UploadRepository>();
		return services.BuildServiceProvider();
	}

	/// <summary>
	///     Makes contexts on the named database, as <see cref="MongoContainerFixture.CreateContextFactory" /> does,
	///     that also run <paramref name="interceptor" /> on every save.
	/// </summary>
	private sealed class InterceptedContextFactory(
		string connectionString,
		string databaseName,
		IInterceptor interceptor) : IDbContextFactory<ArticlesMongoDbContext>
	{
		private readonly DbContextOptions<ArticlesMongoDbContext> _options =
			new DbContextOptionsBuilder<ArticlesMongoDbContext>()
				.UseMongoDB(connectionString, databaseName)
				.AddInterceptors(interceptor)
				.ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.ManyServiceProvidersCreatedWarning))
				.Options;

		public ArticlesMongoDbContext CreateDbContext()
		{
			return new ArticlesMongoDbContext(_options);
		}
	}

	/// <summary>
	///     Plays the request that wins the race: just before a save, it deletes the record of the file name
	///     straight from MongoDB, so the save that follows removes a record that's no longer stored.
	/// </summary>
	private sealed class DeletesTheRecordBeforeTheSave(
		string connectionString,
		string databaseName,
		string fileName) : SaveChangesInterceptor
	{
		public long DeletedCount { get; private set; }

		public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
			DbContextEventData eventData,
			InterceptionResult<int> result,
			CancellationToken cancellationToken = default)
		{
			var deleted = await new MongoClient(connectionString)
				.GetDatabase(databaseName)
				.GetCollection<BsonDocument>("uploads")
				.DeleteOneAsync(Builders<BsonDocument>.Filter.Eq("_id", fileName), cancellationToken);
			DeletedCount += deleted.DeletedCount;

			return result;
		}
	}
}

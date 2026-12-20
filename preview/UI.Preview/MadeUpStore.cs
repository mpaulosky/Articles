// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     MadeUpStore.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview
// =============================================

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

using Web.Components.Features.Articles.Entities;
using Web.Components.Features.AuthInfo.Entities;
using Web.Components.Features.Categories.Entities;
using Web.Components.Features.Categories.Models;
using Web.Data;

namespace UI.Preview;

/// <summary>
///     Writes fixed, made-up Categories and Articles to the preview host's in-memory store when it starts, before it
///     serves a request, so every screenshot shows the same data.
/// </summary>
internal sealed class MadeUpStore(IDbContextFactory<ArticlesMongoDbContext> contexts) : IHostedService
{
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		ArticlesMongoDbContext context = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
		await using (context.ConfigureAwait(false))
		{
			Category science = Category.Create("Science", "Discoveries, experiments and the people behind them");
			Category history = Category.Create("History", "How things came to be");
			Category archived = Category.Create("Recipes", "An old Category, kept but archived");
			archived.Archive();
			context.Categories.AddRange(science, history, archived);

			Article engine = Article.Create(
				"Notes on the Analytical Engine",
				"The engine weaves algebraic patterns just as the Jacquard loom weaves flowers and leaves.",
				new AuthorDto("auth0|preview-ada", "Ada Lovelace", "ada@preview.invalid"));
			engine.AssignCategory(CategoryDto.FromEntity(science));
			engine.Publish();

			Article compilers = Article.Create(
				"A short history of compilers",
				"From hand-written machine code to languages that write their own tools.",
				Admin());
			compilers.AssignCategory(CategoryDto.FromEntity(history));
			compilers.Publish();

			Article draft = Article.Create(
				"Draft: what the preview host shows",
				"A Draft only its Author and Admins see.",
				Admin());

			context.Articles.AddRange(engine, compilers, draft);
			await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	// Each Article owns its Author, so each gets its own copy.
	private static AuthorDto Admin() => new(MadeUpTenant.AdminId, MadeUpTenant.AdminName, MadeUpTenant.AdminEmail);
}

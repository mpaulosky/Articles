// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     ArticleViewPageTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.UI.Tests
// =============================================

using System.Security.Claims;

using Bunit;

using Domain.Abstractions;

using FluentAssertions;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

using NSubstitute;

using Web.Components.Features.Articles.Models;
using Web.Components.Features.Articles.Pages;
using Web.Components.Features.Articles.Queries;
using Web.Components.Features.AuthInfo.Entities;
using Web.Components.Features.Categories.Models;
using Web.MyMediator;
using Web.UI.Tests.Fakes;

namespace Web.UI.Tests.Features.Articles.Pages;

public class ArticleViewPageTests : BunitContext
{
	private readonly IMediator _mediator;
	private readonly AuthenticationStateProvider _authStateProvider;

	public ArticleViewPageTests()
	{
		_mediator = Substitute.For<IMediator>();
		_authStateProvider = Substitute.For<AuthenticationStateProvider>();

		Services.AddSingleton(_mediator);
		Services.AddSingleton(_authStateProvider);
	}

	[Fact]
	public void RendersArticleDetails_WhenUserCanViewArticle()
	{
		// Arrange
		var article = CreateArticle("Test Article", "author1", isPublished: true);
		SetupAuthState(CreateAdminUser());
		SetupArticle(article);

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Assert
		cut.Markup.Should().Contain("Test Article");
		cut.Markup.Should().Contain("Test content");
		cut.Markup.Should().Contain("Test Author");
		cut.Markup.Should().Contain("Test Category");
		cut.Markup.Should().Contain("Published");
	}

	[Fact]
	public void RendersContent_AsMarkdownHtml()
	{
		// Arrange
		var article = CreateArticle("Test Article", "author1", isPublished: true,
			content: "# Heading\n\nSome **bold** text.");
		SetupAuthState(CreateAdminUser());
		SetupArticle(article);

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Assert
		cut.Markup.Should().Contain("<h1 id=\"heading\">Heading</h1>");
		cut.Markup.Should().Contain("<strong>bold</strong>");
	}

	[Fact]
	public void ShowsDraftStatus_WhenArticleIsNotPublished()
	{
		// Arrange
		var article = CreateArticle("Draft Article", "author1", isPublished: false);
		SetupAuthState(CreateAdminUser());
		SetupArticle(article);

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Assert
		cut.Markup.Should().Contain("Draft Article");
		cut.Markup.Should().Contain("Draft");
	}

	[Fact]
	public void SanitizesContent_StrippingScriptTags()
	{
		// Arrange
		var article = CreateArticle("Test Article", "author1", isPublished: true,
			content: "Some text.\n\n<script>alert('xss')</script>");
		SetupAuthState(CreateAdminUser());
		SetupArticle(article);

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Assert
		cut.Markup.Should().NotContain("<script>");
		cut.Markup.Should().NotContain("alert(");
	}

	[Fact]
	public void RetainsAllowedContent_TextAlignDiv()
	{
		// Arrange
		var article = CreateArticle("Test Article", "author1", isPublished: true,
			content: "<div style='text-align:center'>Centered text</div>");
		SetupAuthState(CreateAdminUser());
		SetupArticle(article);

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Assert
		cut.Markup.Should().Contain("Centered text");
		cut.Markup.Should().Contain("text-align");
	}

	[Fact]
	public void ShowsArchivedIndicator_WhenArticleIsArchived()
	{
		// Arrange
		var article = CreateArticle("Archived Article", "author1", isPublished: true, isArchived: true);
		SetupAuthState(CreateAdminUser());
		SetupArticle(article);

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Assert
		cut.Markup.Should().Contain("Archived");
	}

	[Fact]
	public void DoesNotShowArchivedIndicator_WhenArticleIsNotArchived()
	{
		// Arrange
		var article = CreateArticle("Live Article", "author1", isPublished: true, isArchived: false);
		SetupAuthState(CreateAdminUser());
		SetupArticle(article);

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Assert
		cut.Markup.Should().NotContain(">Archived<");
	}

	[Fact]
	public void DisplaysErrorMessage_WhenArticleDoesNotExist()
	{
		// Arrange
		SetupAuthState(CreateAdminUser());
		_mediator.Send(Arg.Any<GetArticleBySlugQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Fail<ArticleDto>("Article not found.", ResultErrorCode.NotFound));

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, "missing-slug"));

		// Assert
		cut.Markup.Should().Contain("Article not found.");
	}

	[Fact]
	public void DisplaysPermissionMessage_WhenUserCannotViewArticle()
	{
		// Arrange
		var article = CreateArticle("Draft Article", "author1", isPublished: false);
		SetupAuthState(CreateAnonymousUser());
		SetupArticle(article);

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Assert
		cut.Markup.Should().Contain("don't have permission");
		cut.Markup.Should().NotContain("Draft Article");
	}

	[Fact]
	public void DisplaysLoadingMessage_Initially()
	{
		// Arrange
		SetupAuthState(CreateAnonymousUser());
		var tcs = new TaskCompletionSource<Result<ArticleDto>>();
		_mediator.Send(Arg.Any<GetArticleBySlugQuery>(), Arg.Any<CancellationToken>())
			.Returns(tcs.Task);

		// Act
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, "some-slug"));

		// Assert
		cut.Markup.Should().Contain("Loading article...");

		// Complete the async operation
		tcs.SetResult(Result.Fail<ArticleDto>("Article not found.", ResultErrorCode.NotFound));
	}

	[Fact]
	public void AuthenticationStateChanged_UserSignsOut_ShowsPermissionMessage()
	{
		// Arrange
		var article = CreateArticle("Draft Article", "author1", isPublished: false);
		var authStateProvider = new ChangeableAuthenticationStateProvider(CreateAdminUser());
		Services.AddSingleton<AuthenticationStateProvider>(authStateProvider);
		SetupArticle(article);
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Act
		authStateProvider.ChangeUser(CreateAnonymousUser());

		// Assert
		cut.WaitForAssertion(() =>
		{
			cut.FindAll("div.alert-error[role='alert']").Should().ContainSingle()
				.Which.TextContent.Should().Be("You don't have permission to view this article.");
			cut.FindAll("h2.app-h1").Should().BeEmpty();
		});
	}

	[Fact]
	public async Task AuthenticationStateChanged_AfterPageDisposed_DoesNotReloadArticle()
	{
		// Arrange
		var article = CreateArticle("Draft Article", "author1", isPublished: false);
		var authStateProvider = new ChangeableAuthenticationStateProvider(CreateAdminUser());
		Services.AddSingleton<AuthenticationStateProvider>(authStateProvider);
		SetupArticle(article);
		Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));
		await DisposeComponentsAsync();

		// Act
		authStateProvider.ChangeUser(CreateAnonymousUser());

		// Assert
		await _mediator.Received(1).Send(Arg.Any<GetArticleBySlugQuery>(), Arg.Any<CancellationToken>());
	}

	[Fact]
	public void AuthenticationStateChanged_ReloadThrows_ShowsLoadErrorAndNoArticle()
	{
		// Arrange
		var article = CreateArticle("Draft Article", "author1", isPublished: false);
		var authStateProvider = new ChangeableAuthenticationStateProvider(CreateAdminUser());
		Services.AddSingleton<AuthenticationStateProvider>(authStateProvider);
		_mediator.Send(Arg.Any<GetArticleBySlugQuery>(), Arg.Any<CancellationToken>())
			.Returns(
				_ => Task.FromResult(Result.Ok(article)),
				_ => Task.FromException<Result<ArticleDto>>(new InvalidOperationException("The database is down.")));
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Act
		authStateProvider.ChangeUser(CreateAnonymousUser());

		// Assert
		cut.WaitForAssertion(() =>
		{
			cut.FindAll("div.alert-error[role='alert']").Should().ContainSingle()
				.Which.TextContent.Should().Be("Unable to load this article.");
			cut.FindAll("h2.app-h1").Should().BeEmpty();
		});
	}

	[Fact]
	public void AuthenticationStateChanged_NewStateFails_ShowsLoadErrorAndNoArticle()
	{
		// Arrange
		var article = CreateArticle("Draft Article", "author1", isPublished: false);
		var authStateProvider = new ChangeableAuthenticationStateProvider(CreateAdminUser());
		Services.AddSingleton<AuthenticationStateProvider>(authStateProvider);
		SetupArticle(article);
		var cut = Render<ArticleViewPage>(parameters => parameters.Add(p => p.Slug, article.Slug));

		// Act
		authStateProvider.FailNextState(new InvalidOperationException("The sign-in state is unavailable."));

		// Assert
		cut.WaitForAssertion(() =>
		{
			cut.FindAll("div.alert-error[role='alert']").Should().ContainSingle()
				.Which.TextContent.Should().Be("Unable to load this article.");
			cut.FindAll("h2.app-h1").Should().BeEmpty();
		});
	}

	// Helper methods

	private void SetupAuthState(ClaimsPrincipal user)
	{
		var authState = new AuthenticationState(user);
		// An NSubstitute setup must call the method it sets up, so this test double can't subscribe to changes.
#pragma warning disable BL0013
		_authStateProvider.GetAuthenticationStateAsync()
			.Returns(Task.FromResult(authState));
#pragma warning restore BL0013
	}

	private void SetupArticle(ArticleDto article)
	{
		_mediator.Send(Arg.Any<GetArticleBySlugQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Ok(article));
	}

	private static ClaimsPrincipal CreateAnonymousUser()
	{
		return new ClaimsPrincipal(new ClaimsIdentity());
	}

	private static ClaimsPrincipal CreateAdminUser()
	{
		var claims = new[]
		{
			new Claim(ClaimTypes.NameIdentifier, "admin1"), new Claim(ClaimTypes.Name, "Admin User"),
			new Claim(ClaimTypes.Role, "Admin")
		};
		return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
	}

	private static ArticleDto CreateArticle(string title, string authorId, bool isPublished,
		string content = "Test content", bool isArchived = false)
	{
		return new ArticleDto(
			Id: Guid.NewGuid().ToString(),
			Title: title,
			Slug: "test-slug",
			Content: content,
			Author: new AuthorDto(authorId, "Test Author"),
			Category: new CategoryDto
			{
				CategoryName = "Test Category",
				Slug = "test-category",
				Description = "Test description"
			},
			CreatedAt: DateTime.UtcNow,
			UpdatedAt: DateTime.UtcNow,
			IsPublished: isPublished,
			PublishedOn: isPublished ? DateTime.UtcNow : null,
			IsArchived: isArchived
		);
	}
}

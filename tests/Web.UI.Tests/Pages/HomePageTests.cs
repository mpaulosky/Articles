// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     HomePageTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.UI.Tests
// =============================================

using Bunit;

using FluentAssertions;

using Web.Components.Pages;

namespace Web.UI.Tests.Pages;

public class HomePageTests : BunitContext
{
	[Fact]
	public void RendersWelcomeMessage()
	{
		// Arrange & Act
		var cut = Render<Home>();

		// Assert
		cut.Find("h1").TextContent.Should().Contain("Articles");
		cut.Markup.Should().Contain("Build a durable foundation for modern .NET application work");
		cut.Markup.Should().Contain("Release ready");
	}

	[Fact]
	public void DisplaysNavigationLinks()
	{
		// Arrange & Act
		var cut = Render<Home>();

		// Assert
		cut.Find("[data-stat='stack'] .app-stat-value").TextContent.Trim().Should().Be(".NET 11");
		cut.Markup.Should().Contain("Tailwind");
		cut.Markup.Should().Contain("Production ready");
		cut.Markup.Should().Contain("Project overview");
	}
}

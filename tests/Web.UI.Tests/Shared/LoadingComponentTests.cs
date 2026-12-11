// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     LoadingComponentTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.UI.Tests
// =============================================

using Bunit;

using FluentAssertions;

using Web.Components.Shared;

namespace Web.UI.Tests.Shared;

public class LoadingComponentTests : BunitContext
{
	[Fact]
	public void RendersLoadingSpinner()
	{
		// Arrange & Act
		var cut = Render<LoadingComponent>();

		// Assert
		cut.Find("svg").Should().NotBeNull();
		cut.Find("svg").ClassList.Should().Contain("animate-spin");
	}

	[Fact]
	public void DisplaysLoadingMessage()
	{
		// Arrange & Act
		var cut = Render<LoadingComponent>();

		// Assert
		cut.Find("h3").TextContent.Should().Contain("Loading...");
	}
}

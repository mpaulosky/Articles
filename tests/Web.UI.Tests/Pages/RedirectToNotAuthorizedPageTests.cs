// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     RedirectToNotAuthorizedPageTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.UI.Tests
// =============================================

using Bunit;

using FluentAssertions;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using Web.Components.Pages;

namespace Web.UI.Tests.Pages;

public class RedirectToNotAuthorizedPageTests : BunitContext
{
	[Fact]
	public void NavigatesToNotAuthorized_WhenInitialized()
	{
		// Act
		Render<RedirectToNotAuthorizedPage>();

		// Assert
		var nav = Services.GetRequiredService<NavigationManager>();
		nav.Uri.Should().Contain("not-authorized");
	}
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     QuickGridLinks.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.UI.Tests
// =============================================

using AngleSharp.Dom;

using Bunit;
using Bunit.TestDoubles;

using Microsoft.Extensions.DependencyInjection;

namespace Web.UI.Tests.Helpers;

internal static class QuickGridLinks
{
	/// <summary>
	///     Follows a QuickGrid sort-header or paginator link.
	/// </summary>
	/// <remarks>
	///     QuickGrid renders its sort headers and its paginator as links that keep their state in the URL;
	///     bUnit doesn't follow a click on a link, so navigate to its href the way the browser would.
	/// </remarks>
	public static void FollowLink(this BunitContext context, IElement link)
	{
		context.Services.GetRequiredService<BunitNavigationManager>().NavigateTo(link.GetAttribute("href")!);
	}
}

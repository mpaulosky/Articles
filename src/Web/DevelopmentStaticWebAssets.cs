// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     DevelopmentStaticWebAssets.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

namespace Web;

public static class DevelopmentStaticWebAssets
{
	public static void EnableForDevelopment(WebApplicationBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (builder.Environment.IsDevelopment())
		{
			builder.WebHost.UseStaticWebAssets();
		}
	}
}

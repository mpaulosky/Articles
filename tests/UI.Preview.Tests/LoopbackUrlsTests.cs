// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     LoopbackUrlsTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview.Tests
// =============================================

using FluentAssertions;

namespace UI.Preview.Tests;

/// <summary>
///     The preview host signs everyone in as an Admin, so it must start only on loopback. These drive
///     <see cref="PreviewHost.Create" />, the entry the host's own program calls with <c>ASPNETCORE_URLS</c>.
/// </summary>
public sealed class LoopbackUrlsTests
{
	public static TheoryData<string?, bool> AspNetCoreUrls => new()
	{
		{ "http://127.0.0.1:5101", true },
		{ "http://localhost:5101", true },
		{ "http://[::1]:5101", true },
		{ "http://0.0.0.0:5101", false },
		{ "http://*:5101", false },
		{ "http://+:5101", false },
		{ "http://[::]:5101", false },
		{ "http://192.168.1.10:5101", false },
		{ "http://localhost.evil.example:5101", false },
		{ "http://127.0.0.1:5101;http://0.0.0.0:5102", false },
		{ null, false },
		{ "", false },
		{ ";", false },
		{ " ; ", false },
	};

	[Theory]
	[MemberData(nameof(AspNetCoreUrls))]
	public async Task Start_AnAspNetCoreUrlsValue_AcceptsOnlyLoopback(string? aspNetCoreUrls, bool accepted)
	{
		// Arrange
		PreviewHost? host = null;

		// Act
		Action create = () => host = PreviewHost.Create(aspNetCoreUrls);

		// Assert
		if (accepted)
		{
			create.Should().NotThrow();
		}
		else
		{
			create.Should().Throw<ArgumentException>();
		}

		if (host is not null)
		{
			await host.DisposeAsync();
		}
	}
}

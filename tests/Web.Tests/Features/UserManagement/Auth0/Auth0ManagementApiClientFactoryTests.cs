// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Auth0ManagementApiClientFactoryTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using FluentAssertions;

using Microsoft.Extensions.Configuration;

using NSubstitute;

using Web.Components.Features.UserManagement.Auth0;

namespace Web.Tests.Features.UserManagement.Auth0;

public class Auth0ManagementApiClientFactoryTests
{
	[Theory]
	[InlineData(false, true, true, "Auth0:Management:Domain")]
	[InlineData(true, false, true, "Auth0:Management:ClientId")]
	[InlineData(true, true, false, "Auth0:Management:ClientSecret")]
	public async Task CreateAsync_WhenManagementSettingIsMissing_ThrowsNamingThatSetting(
		bool hasDomain, bool hasClientId, bool hasClientSecret, string expectedMissingSetting)
	{
		// Arrange
		var configuration = CreateConfiguration(hasDomain, hasClientId, hasClientSecret);
		var httpClientFactory = CreateHttpClientFactory();
		using var factory = new Auth0ManagementApiClientFactory(configuration, httpClientFactory);

		// Act
		var act = () => factory.CreateAsync(CancellationToken.None);

		// Assert
		var exception = await act.Should().ThrowAsync<InvalidOperationException>();
		exception.Which.Message.Should().Contain($"{expectedMissingSetting} not configured.");
	}

	[Fact]
	public async Task CreateAsync_WhenSettingsArePresent_ReturnsClientWithoutContactingAuth0()
	{
		// Arrange: the access token is now exchanged lazily on the client's first API call, not
		// during CreateAsync, so no HTTP call should happen here at all.
		var configuration = CreateConfiguration();
		var httpClientFactory = CreateHttpClientFactory();
		using var factory = new Auth0ManagementApiClientFactory(configuration, httpClientFactory);

		// Act
		var client = await factory.CreateAsync(CancellationToken.None);

		// Assert
		client.Should().NotBeNull();
	}

	[Fact]
	public async Task CreateAsync_WhenSettingsAreUnderAuth0Management_ReturnsClient()
	{
		// Arrange: CI's TEST_ENV exports Auth0Management__Domain and the like, which bind to Auth0Management:*.
		var configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["Auth0Management:Domain"] = "test.auth0.com",
				["Auth0Management:ClientId"] = "test-client-id",
				["Auth0Management:ClientSecret"] = "test-client-secret",
				["Auth0Management:Audience"] = "https://test.auth0.com/api/v2/"
			})
			.Build();
		var httpClientFactory = CreateHttpClientFactory();
		using var factory = new Auth0ManagementApiClientFactory(configuration, httpClientFactory);

		// Act
		var client = await factory.CreateAsync(CancellationToken.None);

		// Assert
		client.Should().NotBeNull();
	}

	[Fact]
	public async Task CreateAsync_WhenDomainIsMissing_NamesBothSettingNames()
	{
		// Arrange
		var configuration = new ConfigurationBuilder().Build();
		var httpClientFactory = CreateHttpClientFactory();
		using var factory = new Auth0ManagementApiClientFactory(configuration, httpClientFactory);

		// Act
		var act = () => factory.CreateAsync(CancellationToken.None);

		// Assert
		var exception = await act.Should().ThrowAsync<InvalidOperationException>();
		exception.Which.Message.Should()
			.Be("Auth0Management:Domain not configured. Auth0:Management:Domain not configured.");
	}

	[Fact]
	public async Task CreateAsync_WhenOnlyAuth0ManagementDomainIsSet_DoesNotTakeTheOtherNamesCredentials()
	{
		// Arrange: a Domain from one set of names and credentials from the other could send one tenant's secret to
		// another tenant's domain.
		var configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["Auth0Management:Domain"] = "other.auth0.com",
				["Auth0:Management:Domain"] = "test.auth0.com",
				["Auth0:Management:ClientId"] = "test-client-id",
				["Auth0:Management:ClientSecret"] = "test-client-secret"
			})
			.Build();
		var httpClientFactory = CreateHttpClientFactory();
		using var factory = new Auth0ManagementApiClientFactory(configuration, httpClientFactory);

		// Act
		var act = () => factory.CreateAsync(CancellationToken.None);

		// Assert
		var exception = await act.Should().ThrowAsync<InvalidOperationException>();
		exception.Which.Message.Should().Be("Auth0Management:ClientId not configured.");
	}

	[Fact]
	public async Task CreateAsync_WhenCalledMultipleTimes_ReusesTheSameTokenProvider()
	{
		// Arrange: httpClientFactory.CreateClient(name) is called once to back the cached token
		// provider, plus once per CreateAsync call for the returned client's own HttpClient.
		// A fresh token provider per call (defeating the caching fix) would show up as an extra
		// CreateClient(name) call per invocation instead.
		var configuration = CreateConfiguration();
		var httpClientFactory = CreateHttpClientFactory();
		using var factory = new Auth0ManagementApiClientFactory(configuration, httpClientFactory);

		// Act
		await factory.CreateAsync(CancellationToken.None);
		await factory.CreateAsync(CancellationToken.None);

		// Assert
		httpClientFactory.Received(3).CreateClient(Arg.Any<string>());
	}

	private static IConfiguration CreateConfiguration(bool hasDomain = true, bool hasClientId = true,
		bool hasClientSecret = true)
	{
		var configuration = Substitute.For<IConfiguration>();
		if (hasDomain)
		{
			configuration["Auth0:Management:Domain"].Returns("test.auth0.com");
		}

		if (hasClientId)
		{
			configuration["Auth0:Management:ClientId"].Returns("test-client-id");
		}

		if (hasClientSecret)
		{
			configuration["Auth0:Management:ClientSecret"].Returns("test-client-secret");
		}

		return configuration;
	}

	private static IHttpClientFactory CreateHttpClientFactory()
	{
		var httpClientFactory = Substitute.For<IHttpClientFactory>();
		httpClientFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient());
		return httpClientFactory;
	}
}

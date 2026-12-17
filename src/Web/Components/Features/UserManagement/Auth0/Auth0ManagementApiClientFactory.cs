// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Auth0ManagementApiClientFactory.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using Auth0.ManagementApi;

namespace Web.Components.Features.UserManagement.Auth0;

/// <inheritdoc cref="IManagementApiClientFactory" />
internal sealed class Auth0ManagementApiClientFactory(
IConfiguration configuration,
IHttpClientFactory httpClientFactory) : IManagementApiClientFactory, IDisposable
{
	private readonly Lock gate = new();

	/// <summary>
	///     The named HttpClient the Management API calls go through, registered without request logging, since each
	///     request's URL carries a user id.
	/// </summary>
	internal const string HttpClientName = "Auth0Management";

	// Auth0Management:* is what CI's TEST_ENV provides (Auth0Management__Domain and the like); Auth0:Management:*
	// stays for setups that already use it. All the settings come from one of the two, the one whose Domain is set,
	// so a Domain from one and credentials from the other never send one tenant's secret to another tenant.
	private const string PrimarySection = "Auth0Management";

	private const string FallbackSection = "Auth0:Management";

	private ClientCredentialsTokenProvider? tokenProvider;

	private string SettingsSection =>
		string.IsNullOrWhiteSpace(configuration[$"{PrimarySection}:Domain"]) ? FallbackSection : PrimarySection;

	public Task<IManagementApiClient> CreateAsync(CancellationToken cancellationToken)
	{
		var domain = configuration[$"{SettingsSection}:Domain"];
		if (string.IsNullOrWhiteSpace(domain))
		{
			throw new InvalidOperationException(
				$"{PrimarySection}:Domain not configured. {FallbackSection}:Domain not configured.");
		}

		var client = new ManagementClient(new ManagementClientOptions
		{
			Domain = domain,
			TokenProvider = GetOrCreateTokenProvider(domain),
			HttpClient = httpClientFactory.CreateClient(HttpClientName)
		});

		return Task.FromResult<IManagementApiClient>(client);
	}

	public void Dispose() => tokenProvider?.Dispose();

	// Cached and reused across CreateAsync calls: ClientCredentialsTokenProvider holds the
	// exchanged access token (Auth0 tokens are valid 24h) and refreshes it only near expiry,
	// so a fresh instance per call would defeat the whole point of not re-exchanging a token
	// on every Management API request.
	private ClientCredentialsTokenProvider GetOrCreateTokenProvider(string domain)
	{
		if (tokenProvider is not null)
		{
			return tokenProvider;
		}

		lock (gate)
		{
#pragma warning disable CA1508 // False positive: analyzer only reasons about the single-threaded path and
			// doesn't know another thread could have already set tokenProvider between the unlocked check
			// above and taking this lock — the ??= is the double-checked-locking guard, not redundant.
			// CA2000: ownership of the HttpClient transfers into ClientCredentialsTokenProvider, which this
			// class disposes in Dispose() below.
#pragma warning disable CA2000
			tokenProvider ??= new ClientCredentialsTokenProvider(
				domain,
				GetRequiredManagementSetting("ClientId"),
				GetRequiredManagementSetting("ClientSecret"),
				GetOptionalManagementSetting("Audience"),
				httpClientFactory.CreateClient(HttpClientName));
#pragma warning restore CA2000
#pragma warning restore CA1508
		}

		return tokenProvider;
	}

	private string GetRequiredManagementSetting(string name)
	{
		var key = $"{SettingsSection}:{name}";
		return GetOptionalManagementSetting(name) ?? throw new InvalidOperationException($"{key} not configured.");
	}

	private string? GetOptionalManagementSetting(string name)
	{
		var value = configuration[$"{SettingsSection}:{name}"];
		return string.IsNullOrWhiteSpace(value) ? null : value;
	}
}

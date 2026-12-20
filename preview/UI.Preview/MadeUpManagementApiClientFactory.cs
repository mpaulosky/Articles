// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     MadeUpManagementApiClientFactory.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview
// =============================================

using Auth0.ManagementApi;

using Web.Components.Features.UserManagement.Auth0;

namespace UI.Preview;

/// <summary>
///     Builds the app's real <see cref="ManagementClient" /> over an HttpClient that only reaches
///     <see cref="MadeUpTenant" />, with a made-up token, so no request leaves the process, whatever the
///     <c>Auth0Management</c> settings hold.
/// </summary>
internal sealed class MadeUpManagementApiClientFactory : IManagementApiClientFactory, IDisposable
{
	private const string MadeUpDomain = "preview.auth0.invalid";

	private readonly HttpClient _httpClient = new(new MadeUpTenant());

	public Task<IManagementApiClient> CreateAsync(CancellationToken cancellationToken)
	{
		IManagementApiClient client = new ManagementClient(new ManagementClientOptions
		{
			Domain = MadeUpDomain,
			TokenProvider = new DelegateTokenProvider(_ => Task.FromResult("made-up-token")),
			HttpClient = _httpClient,
		});

		return Task.FromResult(client);
	}

	public void Dispose() => _httpClient.Dispose();
}

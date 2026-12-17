// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Auth0ManagementApiClientServiceExtensionsTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using System.Collections.Concurrent;
using System.Net;
using System.Text;

using Auth0.ManagementApi.Users;

using FluentAssertions;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Web.Components.Features.UserManagement.Auth0;

namespace Web.Tests.Features.UserManagement.Auth0;

public class Auth0ManagementApiClientServiceExtensionsTests
{
	[Fact]
	public async Task AddAuth0ManagementApiClient_WhenTheClientListsAUsersRoles_LogsNoUserId()
	{
		// Arrange: the app's own HttpClient setup (AddHttpClient) logs every request's URL, which carries the user id.
		// The control request through the default client proves this test sees those logs.
		var logs = new RecordingLoggerProvider();
		var services = new ServiceCollection();
		services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?>
			{
				["Auth0Management:Domain"] = "tenant.example.com",
				["Auth0Management:ClientId"] = "client-id",
				["Auth0Management:ClientSecret"] = "client-secret"
			})
			.Build());
		services.AddHttpClient();
		services.AddAuth0ManagementApiClient();
		services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => new FakeTenant()));
		await using var provider = services.BuildServiceProvider();
		using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(10));
		var ct = limit.Token;

		using (var control = provider.GetRequiredService<IHttpClientFactory>().CreateClient())
		{
			(await control.GetAsync(new Uri("https://tenant.example.com/api/v2/users/user-bob/roles"), ct)).Dispose();
		}

		var client = await provider.GetRequiredService<IManagementApiClientFactory>().CreateAsync(ct);

		// Act
		var pager = await client.Users.Roles.ListAsync("user-ada", new ListUserRolesRequestParameters(),
			cancellationToken: ct);
		var roles = new List<string?>();
		await foreach (var role in pager.WithCancellation(ct))
		{
			roles.Add(role.Name);
		}

		// Assert
		roles.Should().Equal("Admin");
		logs.Entries.Should().Contain(entry => entry.Contains("user-bob", StringComparison.Ordinal));
		logs.Entries.Should().NotContain(entry => entry.Contains("user-ada", StringComparison.Ordinal));
	}

	/// <summary>
	///     Auth0 at the system's edge: answers the token request, and lists one Role for the user the request names on
	///     its first page and none after it, as the Management API pages by <c>page</c>.
	/// </summary>
	private sealed class FakeTenant : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
			CancellationToken cancellationToken)
		{
			var path = request.RequestUri!.AbsolutePath;
			var firstPage = !request.RequestUri.Query.Contains("page=", StringComparison.Ordinal)
				|| request.RequestUri.Query.Contains("page=0", StringComparison.Ordinal);
			var json = path switch
			{
				"/oauth/token" => """{"access_token":"token","token_type":"Bearer","expires_in":86400}""",
				"/api/v2/users/user-ada/roles" when firstPage =>
					"""{"start":0,"limit":50,"total":1,"roles":[{"id":"rol_admin","name":"Admin"}]}""",
				"/api/v2/users/user-ada/roles" => """{"start":50,"limit":50,"total":1,"roles":[]}""",
				_ => "[]"
			};
			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
			{
				Content = new StringContent(json, Encoding.UTF8, "application/json")
			});
		}
	}

	private sealed class RecordingLoggerProvider : ILoggerProvider
	{
		private readonly ConcurrentQueue<string> entries = new();

		public IEnumerable<string> Entries => entries;

		public ILogger CreateLogger(string categoryName) => new RecordingLogger(entries);

		public void Dispose()
		{
		}

		private sealed class RecordingLogger(ConcurrentQueue<string> entries) : ILogger
		{
			public IDisposable? BeginScope<TState>(TState state)
				where TState : notnull => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
				Func<TState, Exception?, string> formatter)
			{
				var values = state is IEnumerable<KeyValuePair<string, object?>> pairs
					? string.Join(" ", pairs.Select(pair => $"{pair.Key}={pair.Value}"))
					: string.Empty;
				entries.Enqueue($"{formatter(state, exception)} | {exception} | {values}");
			}
		}
	}
}

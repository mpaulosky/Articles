// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     AuthenticationServiceExtensionsTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using System.Net.Http.Json;
using System.Security.Claims;

using FluentAssertions;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Web.Services;

namespace Web.Tests.Services;

public class AuthenticationServiceExtensionsTests
{
	private const string SessionExpiresClaim = "https://articlesite.com/session_expires_utc";

	private const string EarlierHandlerClaim = "https://articlesite.com/tests/earlier_handler";

	private const string EarlierSlidingHandlerKey = "earlier sliding handler";

	public static TheoryData<string, string, string> Configurations => new()
	{
		{ "example.auth0.com", "client-id", "client-secret" },
		{ "example.auth0.com", "YOUR_CLIENT_ID", "YOUR_CLIENT_SECRET" }
	};

	[Theory]
	[MemberData(nameof(Configurations))]
	public async Task AddAuthenticationAndAuthorization_WhenTheCookieIsRead_PutsItsExpiryOnTheUser(
		string domain, string clientId, string clientSecret)
	{
		// Arrange: the principal signed in already carries an expiry claim, as a cookie renewed on an earlier request
		// would, and a ValidatePrincipal handler is on the Cookies options before the app's own is added.
		await using var app = await StartAppAsync(domain, clientId, clientSecret, new FakeClock());
		var client = app.GetTestClient();
		var cookie = await SignInAsync(client, "/sign-in-until-2099");

		// Act
		var (user, _) = await ReadUserAsync(client, cookie);

		// Assert
		user.Expiries.Should().Equal("2099-01-15T00:00:00.0000000+00:00");
		user.EarlierHandlerRuns.Should().Equal("ran");
	}

	[Theory]
	[MemberData(nameof(Configurations))]
	public async Task
		AddAuthenticationAndAuthorization_WhenSlidingExpirationRenewsTheCookie_PutsTheRenewedExpiryOnTheUser(
			string domain, string clientId, string clientSecret)
	{
		// Arrange: signed in on 1 December at noon for the default 14 days, so the cookie expires on 15 December at noon.
		// A CheckSlidingExpiration handler is on the Cookies options before the app's own is added.
		var clock = new FakeClock { Now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) };
		await using var app = await StartAppAsync(domain, clientId, clientSecret, clock);
		var client = app.GetTestClient();
		var cookie = await SignInAsync(client, "/sign-in");

		// Act: 8 days in, past half the lifetime, so this request renews the cookie for 14 days from now.
		clock.Now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
		var (user, renewed) = await ReadUserAsync(client, cookie);

		// Assert
		renewed.Should().BeTrue();
		user.EarlierSlidingHandlerRan.Should().BeTrue();
		user.Expiries.Should().Equal("2026-12-23T12:00:00.0000000+00:00");
	}

	private static async Task<WebApplication> StartAppAsync(
		string domain, string clientId, string clientSecret, FakeClock clock)
	{
		var builder = WebApplication.CreateBuilder();
		builder.WebHost.UseTestServer();
		builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Auth0:Domain"] = domain,
			["Auth0:ClientId"] = clientId,
			["Auth0:ClientSecret"] = clientSecret
		});
		builder.Services.AddSingleton<TimeProvider>(clock);

		// Handlers already on the options when the app adds its own, which must still run.
		builder.Services.Configure<CookieAuthenticationOptions>(
			CookieAuthenticationDefaults.AuthenticationScheme,
			options =>
			{
				options.Events.OnValidatePrincipal = context =>
				{
					((ClaimsIdentity)context.Principal!.Identity!).AddClaim(new Claim(EarlierHandlerClaim, "ran"));
					return Task.CompletedTask;
				};
				options.Events.OnCheckSlidingExpiration = context =>
				{
					context.HttpContext.Items[EarlierSlidingHandlerKey] = true;
					return Task.CompletedTask;
				};
			});
		builder.Services.AddAuthenticationAndAuthorization(builder.Configuration);

		var app = builder.Build();
		app.UseAuthentication();
		app.MapGet("/sign-in", (HttpContext context) => context.SignInAsync(
			CookieAuthenticationDefaults.AuthenticationScheme, NewUser()));
		app.MapGet("/sign-in-until-2099", (HttpContext context) => context.SignInAsync(
			CookieAuthenticationDefaults.AuthenticationScheme,
			NewUser(new Claim(SessionExpiresClaim, "2000-01-01T00:00:00.0000000+00:00")),
			new AuthenticationProperties { ExpiresUtc = new DateTimeOffset(2099, 1, 15, 0, 0, 0, TimeSpan.Zero) }));
		app.MapGet("/user", (HttpContext context) => new UserSeen(
			[.. context.User.FindAll(SessionExpiresClaim).Select(claim => claim.Value)],
			[.. context.User.FindAll(EarlierHandlerClaim).Select(claim => claim.Value)],
			context.Items.ContainsKey(EarlierSlidingHandlerKey)));
		await app.StartAsync(TestContext.Current.CancellationToken);
		return app;
	}

	private static ClaimsPrincipal NewUser(params Claim[] claims) =>
		new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "auth0|ada"), .. claims], "Test"));

	/// <summary>
	///     Signs in through the Cookies scheme and answers the cookie it set, as a Cookie header's value.
	/// </summary>
	private static async Task<string> SignInAsync(HttpClient client, string path)
	{
		using var response = await client.GetAsync(
			new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
		return CookiesSetBy(response);
	}

	/// <summary>
	///     Reads <c>/user</c> with the cookie, and answers what it saw and whether the response renewed the cookie.
	/// </summary>
	private static async Task<(UserSeen User, bool Renewed)> ReadUserAsync(HttpClient client, string cookie)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, "/user");
		request.Headers.Add("Cookie", cookie);
		using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
		response.EnsureSuccessStatusCode();
		var user = await response.Content.ReadFromJsonAsync<UserSeen>(TestContext.Current.CancellationToken);
		return (user!, response.Headers.Contains("Set-Cookie"));
	}

	private static string CookiesSetBy(HttpResponseMessage response) =>
		string.Join("; ", response.Headers.GetValues("Set-Cookie").Select(value => value.Split(';')[0]));

	/// <summary>
	///     What the request after sign-in saw on <c>HttpContext.User</c>, whether the CheckSlidingExpiration handler
	///     that was on the options first ran.
	/// </summary>
	private sealed record UserSeen(string[] Expiries, string[] EarlierHandlerRuns, bool EarlierSlidingHandlerRan);

	/// <summary>
	///     A clock that reads what the test sets.
	/// </summary>
	private sealed class FakeClock : TimeProvider
	{
		public DateTimeOffset Now { get; set; } = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

		public override DateTimeOffset GetUtcNow() => Now;
	}
}

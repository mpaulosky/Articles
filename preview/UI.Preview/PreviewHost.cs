// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     PreviewHost.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview
// =============================================

using System.Net;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

using Web.Components.Features.UserManagement.Auth0;
using Web.Data;

namespace UI.Preview;

/// <summary>
///     The app's own <c>Program</c>, served by Kestrel on loopback, with three fakes swapped in after it has
///     registered its services: the made-up Admin as the user on every request (<see cref="MadeUpAdmin" />), the
///     made-up Auth0 Management API (<see cref="MadeUpTenant" />) and a seeded in-memory store
///     (<see cref="MadeUpStore" />). They replace the app's own whatever its configuration or user-secrets hold, so
///     nothing comes from a real Auth0 Tenant or a real MongoDB.
/// </summary>
internal sealed class PreviewHost : WebApplicationFactory<Program>
{
	private readonly IReadOnlyDictionary<string, string?> _settings;

	private readonly string _storeName = $"preview-{Guid.NewGuid():N}";

	private PreviewHost(IReadOnlyList<Uri> urls, IReadOnlyDictionary<string, string?> settings)
	{
		_settings = settings;
		UseKestrel(options => Listen(options, urls));
	}

	/// <summary>
	///     Checks <paramref name="aspNetCoreUrls" /> (an <c>ASPNETCORE_URLS</c> value) before anything listens, and
	///     returns a host that listens on those URLs once it starts.
	/// </summary>
	/// <param name="aspNetCoreUrls">The URLs, separated by <c>;</c>; each must be loopback, with a port.</param>
	/// <param name="settings">Configuration the app sees on top of its own, such as Auth0 settings.</param>
	/// <exception cref="ArgumentException">Any URL isn't loopback, or there are none.</exception>
	public static PreviewHost Create(string? aspNetCoreUrls, IReadOnlyDictionary<string, string?>? settings = null) =>
		new(LoopbackUrls.Parse(aspNetCoreUrls), settings ?? new Dictionary<string, string?>());

	/// <summary>Starts Kestrel and returns the address it listens on first, the port it chose for port 0.</summary>
	public Uri Start()
	{
		StartServer();
		IServerAddressesFeature addresses = Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()
			?? throw new InvalidOperationException("Kestrel started without listing its addresses.");
		string address = addresses.Addresses.First();
		return new Uri(address.EndsWith('/', StringComparison.Ordinal) ? address : $"{address}/");
	}

	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.UseContentRoot(FindWebContentRoot());
		foreach ((string key, string? value) in _settings)
		{
			builder.UseSetting(key, value);
		}

		builder.ConfigureTestServices(services =>
		{
			// The made-up Admin is the user on every request: it's every default scheme, so nothing ever challenges
			// with the app's cookie or Auth0 schemes.
			services.AddAuthentication(options =>
				{
					options.DefaultScheme = MadeUpAdmin.SchemeName;
					options.DefaultAuthenticateScheme = MadeUpAdmin.SchemeName;
					options.DefaultChallengeScheme = MadeUpAdmin.SchemeName;
					options.DefaultForbidScheme = MadeUpAdmin.SchemeName;
					options.DefaultSignInScheme = MadeUpAdmin.SchemeName;
					options.DefaultSignOutScheme = MadeUpAdmin.SchemeName;
				})
				.AddScheme<AuthenticationSchemeOptions, MadeUpAdmin>(MadeUpAdmin.SchemeName, null);

			// The app's provider checks the session's expiry and Auth0 on every circuit, which a made-up Admin has
			// neither of; the framework's own reads the request's user, the made-up Admin.
			services.RemoveAll<AuthenticationStateProvider>();
			services.AddScoped<AuthenticationStateProvider, ServerAuthenticationStateProvider>();

			services.RemoveAll<IManagementApiClientFactory>();
			services.AddSingleton<IManagementApiClientFactory, MadeUpManagementApiClientFactory>();

			services.RemoveAll<IDbContextFactory<ArticlesMongoDbContext>>();
			services.RemoveAll<DbContextOptions<ArticlesMongoDbContext>>();
			services.RemoveAll<IDbContextOptionsConfiguration<ArticlesMongoDbContext>>();
			services.RemoveAll<ArticlesMongoDbContext>();
			services.AddDbContextFactory<ArticlesMongoDbContext>(options => options.UseInMemoryDatabase(_storeName));

			// First of the hosted services, so the store is seeded before the server answers.
			services.Insert(0, ServiceDescriptor.Singleton<IHostedService, MadeUpStore>());
		});
	}

	private static void Listen(KestrelServerOptions options, IReadOnlyList<Uri> urls)
	{
		foreach (Uri url in urls)
		{
			if (url.HostNameType == UriHostNameType.Dns)
			{
				options.ListenLocalhost(url.Port, listen => UseHttpsFor(url, listen));
			}
			else
			{
				options.Listen(IPAddress.Parse(url.Host.Trim('[', ']')), url.Port, listen => UseHttpsFor(url, listen));
			}
		}
	}

	private static void UseHttpsFor(Uri url, ListenOptions listen)
	{
		if (url.Scheme == Uri.UriSchemeHttps)
		{
			listen.UseHttps();
		}
	}

	/// <summary>
	///     The app's folder, <c>src/Web</c>, found by walking up from this build's output, so the host finds the app's
	///     <c>wwwroot</c> and settings from wherever it's started.
	/// </summary>
	private static string FindWebContentRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			string candidate = Path.Combine(directory.FullName, "src", "Web");
			if (File.Exists(Path.Combine(candidate, "Web.csproj")))
			{
				return candidate;
			}
		}

		throw new InvalidOperationException($"No src/Web/Web.csproj above {AppContext.BaseDirectory}.");
	}
}

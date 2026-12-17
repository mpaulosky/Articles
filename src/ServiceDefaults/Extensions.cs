// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Extensions.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  ServiceDefaults
// =============================================

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Binder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.ServiceDiscovery;

using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

// Adds common Aspire services: service discovery, resilience, health checks, and OpenTelemetry.
// This project should be referenced by each service project in your solution.
// To learn more about using this project, see https://aka.ms/aspire/service-defaults
public static class ServiceDefaultsExtensions
{
	private const string HealthEndpointPath = "/health";
	private const string AlivenessEndpointPath = "/alive";

	// The settings that name the Auth0 tenant's host. Its Management API URLs carry User ids in their paths.
	private static readonly string[] Auth0DomainKeys =
		["Auth0:Domain", "Auth0Management:Domain", "Auth0:Management:Domain"];

	/// <summary>
	/// Configures the default Aspire, resilience, service discovery, and health-check pipeline for a host.
	/// </summary>
	public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
	{
		builder.ConfigureOpenTelemetry();

		builder.AddDefaultHealthChecks();

		builder.Services.AddServiceDiscovery();

		builder.Services.ConfigureHttpClientDefaults(http =>
		{
			// Turn on resilience by default
			http.AddStandardResilienceHandler();

			// Turn on service discovery by default
			http.AddServiceDiscovery();
		});

		// Uncomment the following to restrict the allowed schemes for service discovery.
		// builder.Services.Configure<ServiceDiscoveryOptions>(options =>
		// {
		//     options.AllowedSchemes = ["https"];
		// });

		return builder;
	}

	/// <summary>
	/// Configures OpenTelemetry tracing and metrics to include ASP.NET Core, HTTP client, and runtime instrumentation.
	/// </summary>
	public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder)
		where TBuilder : IHostApplicationBuilder
	{
		builder.Logging.AddOpenTelemetry(logging =>
		{
			logging.IncludeFormattedMessage = true;
			logging.IncludeScopes = true;
		});

		builder.Services.AddOpenTelemetry()
			.WithMetrics(metrics =>
			{
				metrics.AddAspNetCoreInstrumentation()
					.AddHttpClientInstrumentation()
					.AddRuntimeInstrumentation();
			})
			.WithTracing(tracing =>
			{
				tracing.AddSource(builder.Environment.ApplicationName)
					.AddAspNetCoreInstrumentation(tracing =>
						// Exclude health check requests from tracing
						tracing.Filter = context =>
							!context.Request.Path.StartsWithSegments(HealthEndpointPath, StringComparison.Ordinal)
							&& !context.Request.Path.StartsWithSegments(AlivenessEndpointPath, StringComparison.Ordinal)
					)
					// Uncomment the following line to enable gRPC instrumentation (requires the OpenTelemetry.Instrumentation.GrpcNetClient package)
					//.AddGrpcClientInstrumentation()
					.AddHttpClientInstrumentation(http =>
						// Exclude requests to the Auth0 tenant, whose URLs carry User ids, from tracing
						http.FilterHttpRequestMessage = request => !IsAuth0Request(builder.Configuration, request.RequestUri)
					);
			});

		builder.AddOpenTelemetryExporters();

		return builder;
	}

	private static bool IsAuth0Request(IConfiguration configuration, Uri? requestUri)
	{
		if (requestUri is null || !requestUri.IsAbsoluteUri)
		{
			return false;
		}

		var requestHost = requestUri.Host.TrimEnd('.');

		foreach (var key in Auth0DomainKeys)
		{
			var domain = ToBareHost(configuration[key]);

			if (domain.Length > 0 && string.Equals(domain, requestHost, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}

	// Reduces a configured Auth0 domain to its bare host, so "https://tenant.auth0.com/", "tenant.auth0.com/",
	// "tenant.auth0.com:443" and "tenant.auth0.com." all match a request to tenant.auth0.com.
	private static string ToBareHost(string? domain)
	{
		if (string.IsNullOrWhiteSpace(domain))
		{
			return string.Empty;
		}

		var value = domain.Trim();

		// "tenant.auth0.com:443" parses as an absolute URI whose scheme is the domain and whose host is empty.
		if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Host.Length > 0)
		{
			return uri.Host.TrimEnd('.');
		}

		var slash = value.IndexOf('/', StringComparison.Ordinal);

		if (slash >= 0)
		{
			value = value[..slash];
		}

		var colon = value.LastIndexOf(':', StringComparison.Ordinal);

		if (colon >= 0 && value[(colon + 1)..].All(char.IsAsciiDigit))
		{
			value = value[..colon];
		}

		return value.TrimEnd('.');
	}

	private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder)
		where TBuilder : IHostApplicationBuilder
	{
		var otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]
											 ?? builder.Configuration["DOTNET_DASHBOARD_OTLP_ENDPOINT_URL"]
											 ?? builder.Configuration["ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL"];
		var useOtlpExporter = !string.IsNullOrWhiteSpace(otlpEndpoint);

		if (useOtlpExporter)
		{
			builder.Services.AddOpenTelemetry().UseOtlpExporter();
		}

		// Uncomment the following lines to enable the Azure Monitor exporter (requires the Azure.Monitor.OpenTelemetry.AspNetCore package)
		//if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
		//{
		//    builder.Services.AddOpenTelemetry()
		//       .UseAzureMonitor();
		//}

		return builder;
	}

	/// <summary>
	/// Adds the default app health checks used for liveness and readiness signaling.
	/// </summary>
	public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder)
		where TBuilder : IHostApplicationBuilder
	{
		builder.Services.AddHealthChecks()
			// Add a default readiness check (no tags) to ensure app is ready
			.AddCheck("self", () => HealthCheckResult.Healthy())
			// Add a default liveness check (with "live" tag) to ensure app is responsive
			.AddCheck("self-live", () => HealthCheckResult.Healthy(), ["live"]);

		return builder;
	}

	/// <summary>
	/// Maps the default development health endpoints and returns the application for chaining.
	/// </summary>
	public static WebApplication MapDefaultEndpoints(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		// Adding health checks endpoints to applications in non-development environments has security implications.
		// See https://aka.ms/aspire/healthchecks for details before enabling these endpoints in non-development environments.
		var enableHealthEndpoints = app.Configuration["EnableHealthEndpoints"] == "true";

		if (app.Environment.IsDevelopment() || enableHealthEndpoints)
		{
			// All health checks must pass for app to be considered ready to accept traffic after starting
			app.MapHealthChecks(HealthEndpointPath);

			// Only health checks tagged with the "live" tag must pass for app to be considered alive
			app.MapHealthChecks(AlivenessEndpointPath, new HealthCheckOptions { Predicate = r => r.Tags.Contains("live") });
		}

		return app;
	}
}

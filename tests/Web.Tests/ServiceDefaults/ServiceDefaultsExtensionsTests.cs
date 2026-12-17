// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     ServiceDefaultsExtensionsTests.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using FluentAssertions;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using OpenTelemetry;
using OpenTelemetry.Trace;

namespace Web.Tests.ServiceDefaults;

public class ServiceDefaultsExtensionsTests
{
	private const string TestSourceName = "Web.Tests.ServiceDefaults";

	private static readonly ActivitySource TestSource = new(TestSourceName);

	[Theory]
	[InlineData("Auth0:Domain", "articles-test.us.auth0.com", "articles-test.us.auth0.com")]
	[InlineData("Auth0Management:Domain", "articles-mgmt.us.auth0.com", "articles-mgmt.us.auth0.com")]
	[InlineData("Auth0:Management:Domain", "articles-legacy.eu.auth0.com", "articles-legacy.eu.auth0.com")]
	[InlineData("Auth0:Domain", "Articles-Test.US.Auth0.com", "articles-test.us.auth0.com")]
	[InlineData("Auth0:Domain", "articles-test.us.auth0.com/", "articles-test.us.auth0.com")]
	[InlineData("Auth0:Domain", "articles-test.us.auth0.com:443", "articles-test.us.auth0.com")]
	[InlineData("Auth0:Domain", "articles-test.us.auth0.com.", "articles-test.us.auth0.com")]
	public async Task ConfigureOpenTelemetry_RequestToAuth0Host_ExportsNoSpanHoldingTheUserId(
		string key, string configuredDomain, string requestHost)
	{
		// Arrange
		var settings = new Dictionary<string, string?> { [key] = configuredDomain };

		// Act
		var spans = await SendTracedRequestAsync(settings, $"https://{requestHost}/api/v2/users/auth0%7Cada/roles");

		// Assert
		foreach (var span in spans)
		{
			span.DisplayName.Should().NotContain("auth0|ada").And.NotContain("auth0%7Cada");

			foreach (var tag in span.TagObjects)
			{
				var value = Convert.ToString(tag.Value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
				value.Should().NotContain("auth0|ada", "tag {0} must not hold the user id", tag.Key)
					.And.NotContain("auth0%7Cada", "tag {0} must not hold the user id", tag.Key);
			}
		}
	}

	[Fact]
	public async Task ConfigureOpenTelemetry_RequestToOtherHost_ExportsItsFullUrl()
	{
		// Arrange
		var settings = new Dictionary<string, string?> { ["Auth0:Domain"] = "articles-test.us.auth0.com" };

		// Act
		var spans = await SendTracedRequestAsync(settings, "https://api.example.test/api/v2/users/auth0%7Cada/roles");

		// Assert
		spans.Where(span => span.GetTagItem("url.full") as string
				== "https://api.example.test/api/v2/users/auth0%7Cada/roles")
			.Should().ContainSingle();
	}

	// Builds a host with ConfigureOpenTelemetry and a collecting exporter, sends one GET to the URL through a
	// SocketsHttpHandler whose connection is answered by a local TLS listener, and returns the spans exported in
	// the request's trace (a parent span from this test's own source scopes them to this test).
	private static async Task<IReadOnlyList<Activity>> SendTracedRequestAsync(
		Dictionary<string, string?> settings, string url)
	{
		var ct = TestContext.Current.CancellationToken;
		var exporter = new CollectingExporter();

		var builder = Host.CreateApplicationBuilder();
		builder.Configuration.AddInMemoryCollection(settings);
		builder.ConfigureOpenTelemetry();
		builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing
			.AddSource(TestSourceName)
			.AddProcessor(new SimpleActivityExportProcessor(exporter)));

		using var host = builder.Build();
		await host.StartAsync(ct);

		using var server = new LocalTlsServer();
		using var handler = new SocketsHttpHandler
		{
			ConnectCallback = server.ConnectAsync,
			SslOptions = new SslClientAuthenticationOptions
			{
				// Trust only the local listener's own self-signed certificate.
				RemoteCertificateValidationCallback = (_, certificate, _, _) =>
					certificate is not null && server.Trusts(certificate)
			}
		};
		using var client = new HttpClient(handler);

		ActivityTraceId traceId;
		using (var parent = TestSource.StartActivity("test-request"))
		{
			parent.Should().NotBeNull("the tracer provider listens to the test's source");
			traceId = parent!.TraceId;

			using var response = await client.GetAsync(new Uri(url), ct);
			response.StatusCode.Should().Be(HttpStatusCode.OK);
		}

		host.Services.GetRequiredService<TracerProvider>().ForceFlush();
		await host.StopAsync(ct);

		return exporter.Exported
			.Where(span => span.TraceId == traceId && span.Source.Name != TestSourceName)
			.ToList();
	}

	private sealed class CollectingExporter : BaseExporter<Activity>
	{
		private readonly List<Activity> _exported = [];

		public IReadOnlyList<Activity> Exported
		{
			get
			{
				lock (_exported)
				{
					return [.. _exported];
				}
			}
		}

		public override ExportResult Export(in Batch<Activity> batch)
		{
			lock (_exported)
			{
				foreach (var activity in batch)
				{
					_exported.Add(activity);
				}
			}

			return ExportResult.Success;
		}
	}

	// A TLS listener on 127.0.0.1 that answers every request on a connection with an empty 200.
	private sealed class LocalTlsServer : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
		private readonly X509Certificate2 _certificate = CreateCertificate();

		public LocalTlsServer() => _listener.Start();

		public bool Trusts(X509Certificate certificate) =>
			string.Equals(certificate.GetCertHashString(), _certificate.GetCertHashString(), StringComparison.Ordinal);

		public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
		{
			var accept = _listener.AcceptTcpClientAsync(ct).AsTask();
			var client = new TcpClient();
			await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)_listener.LocalEndpoint).Port, ct);
			var serverSide = await accept;
			_ = ServeAsync(serverSide);
			return client.GetStream();
		}

		private async Task ServeAsync(TcpClient connection)
		{
			using (connection)
			await using (var tls = new SslStream(connection.GetStream()))
			{
				try
				{
					await tls.AuthenticateAsServerAsync(_certificate);
					var buffer = new byte[4096];
					var received = new StringBuilder();

					while (true)
					{
						var read = await tls.ReadAsync(buffer);
						if (read == 0)
						{
							return;
						}

						received.Append(Encoding.ASCII.GetString(buffer, 0, read));
						while (received.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
						{
							var text = received.ToString();
							received.Remove(0, text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4);
							await tls.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n"u8.ToArray());
						}
					}
				}
				catch (IOException)
				{
				}
				catch (AuthenticationException)
				{
				}
				catch (ObjectDisposedException)
				{
				}
			}
		}

		private static X509Certificate2 CreateCertificate()
		{
			using var key = RSA.Create(2048);
			var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
			using var certificate = request.CreateSelfSigned(
				DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
			return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null);
		}

		public void Dispose()
		{
			_listener.Stop();
			_listener.Dispose();
			_certificate.Dispose();
		}
	}
}

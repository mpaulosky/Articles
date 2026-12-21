// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     LoopbackUrls.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview
// =============================================

using System.Net;

namespace UI.Preview;

/// <summary>
///     Reads an <c>ASPNETCORE_URLS</c> value and accepts it only when every URL in it listens on loopback: the
///     preview host signs everyone in as an Admin, so it must never be reachable from the network.
/// </summary>
internal static class LoopbackUrls
{
	/// <summary>
	///     Returns each URL of <paramref name="aspNetCoreUrls" />, separated by <c>;</c>, when every one names
	///     <c>localhost</c> or a loopback address and a port.
	/// </summary>
	/// <exception cref="ArgumentException">
	///     The value is unset, empty or names no URL, or any URL in it isn't loopback.
	/// </exception>
	public static IReadOnlyList<Uri> Parse(string? aspNetCoreUrls)
	{
		if (string.IsNullOrWhiteSpace(aspNetCoreUrls))
		{
			throw new ArgumentException(
				"ASPNETCORE_URLS is unset: the preview host listens only on a loopback URL it's given.",
				nameof(aspNetCoreUrls));
		}

		List<Uri> urls = [];
		foreach (string part in aspNetCoreUrls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			// Uri can't read Kestrel's wildcard hosts (* and +), so they fail here, as anything else that isn't a URL does.
			if (!Uri.TryCreate(part, UriKind.Absolute, out Uri? url)
				|| url.Scheme is not ("http" or "https")
				|| url.IsDefaultPort && !part.Contains($":{url.Port}", StringComparison.Ordinal)
				|| !IsLoopbackHost(url))
			{
				throw new ArgumentException(
					$"The preview host listens only on loopback, and {part} isn't a loopback URL with a port.",
					nameof(aspNetCoreUrls));
			}

			urls.Add(url);
		}

		// With no URL at all the host would add no endpoint of its own, and Kestrel would fall back to the urls
		// setting, wherever it points: so a value that names none is refused like an unset one.
		if (urls.Count == 0)
		{
			throw new ArgumentException(
				$"ASPNETCORE_URLS names no URL, {aspNetCoreUrls}: the preview host listens only on a loopback URL it's given.",
				nameof(aspNetCoreUrls));
		}

		return urls;
	}

	private static bool IsLoopbackHost(Uri url) =>
		url.HostNameType == UriHostNameType.Dns
			? string.Equals(url.Host, "localhost", StringComparison.OrdinalIgnoreCase)
			: IPAddress.TryParse(url.Host.Trim('[', ']'), out IPAddress? address) && IPAddress.IsLoopback(address);
}

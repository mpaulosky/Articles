// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     PreviewProgram.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview
// =============================================

using System.Runtime.InteropServices;

namespace UI.Preview;

/// <summary>
///     Starts the preview host on the URLs <c>ASPNETCORE_URLS</c> names and serves until it's stopped. Not named
///     <c>Program</c>, which is the app's own, the one the host runs.
/// </summary>
internal static class PreviewProgram
{
	public static async Task Main()
	{
		// Refuses a URL that isn't loopback before anything listens: the made-up Admin must never be on the network.
		PreviewHost host = PreviewHost.Create(Environment.GetEnvironmentVariable("ASPNETCORE_URLS"));
		await using (host.ConfigureAwait(false))
		{
			Uri address = host.Start();
			Console.WriteLine($"Preview host listening on {address} as the made-up Admin. Ctrl+C stops it.");

			// Ctrl+C, or a SIGTERM from whatever started it, stops the host and disposes it.
			TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
			void Stop(PosixSignalContext context)
			{
				context.Cancel = true;
				stopped.TrySetResult();
			}

			using PosixSignalRegistration interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Stop);
			using PosixSignalRegistration terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
			await stopped.Task.ConfigureAwait(false);
		}
	}
}

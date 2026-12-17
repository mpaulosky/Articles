// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     ChangeableAuthenticationStateProvider.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.UI.Tests
// =============================================

using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;

namespace Web.UI.Tests.Fakes;

/// <summary>
///     An <see cref="AuthenticationStateProvider" /> whose user a test can change, raising
///     <see cref="AuthenticationStateProvider.AuthenticationStateChanged" /> as a sign-in or sign-out does.
/// </summary>
internal sealed class ChangeableAuthenticationStateProvider : AuthenticationStateProvider
{
	private ClaimsPrincipal _user;

	public ChangeableAuthenticationStateProvider(ClaimsPrincipal user)
	{
		_user = user;
	}

	public override Task<AuthenticationState> GetAuthenticationStateAsync()
	{
		return Task.FromResult(new AuthenticationState(_user));
	}

	public void ChangeUser(ClaimsPrincipal user)
	{
		_user = user;
		NotifyAuthenticationStateChanged(Task.FromResult(new AuthenticationState(user)));
	}

	/// <summary>
	///     Raises a sign-in change whose new state can't be read: its task fails with <paramref name="exception" />.
	/// </summary>
	public void FailNextState(Exception exception)
	{
		NotifyAuthenticationStateChanged(Task.FromException<AuthenticationState>(exception));
	}
}

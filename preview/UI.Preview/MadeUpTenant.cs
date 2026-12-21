// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     MadeUpTenant.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview
// =============================================

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UI.Preview;

/// <summary>
///     A made-up Auth0 Tenant behind the Management API's HTTP endpoints, which the app's real
///     <c>ManagementClient</c> calls: its Users and Roles, and the Role changes made since the host started.
///     It never reaches a real Tenant, whatever the configuration says.
/// </summary>
internal sealed class MadeUpTenant : HttpMessageHandler
{
	public const string AdminId = "auth0|preview-admin";

	public const string AdminName = "Preview Admin";

	public const string AdminEmail = "admin@preview.invalid";

	private static readonly MadeUpRole[] Roles =
	[
		new("rol_preview_admin", "Admin", "Manages Roles and Categories"),
		new("rol_preview_author", "Author", "Writes Articles"),
		new("rol_preview_user", "User", "Reads Articles"),
	];

	private static readonly MadeUpUser[] Users =
	[
		new(AdminId, AdminName, AdminEmail),
		new("auth0|preview-ada", "Ada Lovelace", "ada@preview.invalid"),
		new("auth0|preview-grace", "Grace Hopper", "grace@preview.invalid"),
		new("auth0|preview-alan", "Alan Turing", "alan@preview.invalid"),
	];

	private readonly Lock _gate = new();

	private readonly Dictionary<string, HashSet<string>> _rolesByUser = new(StringComparer.Ordinal)
	{
		[AdminId] = ["rol_preview_admin", "rol_preview_author"],
		["auth0|preview-ada"] = ["rol_preview_author"],
		["auth0|preview-grace"] = ["rol_preview_author", "rol_preview_user"],
		["auth0|preview-alan"] = ["rol_preview_user"],
	};

	protected override async Task<HttpResponseMessage> SendAsync(
		HttpRequestMessage request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		string[] path = request.RequestUri!.AbsolutePath.Trim('/').Split('/').Select(Uri.UnescapeDataString).ToArray();
		Dictionary<string, string> query = ReadQuery(request.RequestUri.Query);

		// api/v2/users, api/v2/roles and api/v2/users/{id}/roles. The response goes to the caller, which disposes it.
#pragma warning disable CA2000
		return path switch
		{
			["api", "v2", "users"] when request.Method == HttpMethod.Get =>
				Page("users", Users.Select(ToJson), query),
			["api", "v2", "roles"] when request.Method == HttpMethod.Get =>
				Page("roles", Roles.Select(ToJson), query),
			["api", "v2", "users", var userId, "roles"] when request.Method == HttpMethod.Get =>
				Page("roles", RolesOf(userId).Select(ToJson), query),
			["api", "v2", "users", var userId, "roles"] when request.Method == HttpMethod.Post =>
				await ChangeRolesAsync(userId, request, add: true, cancellationToken).ConfigureAwait(false),
			["api", "v2", "users", var userId, "roles"] when request.Method == HttpMethod.Delete =>
				await ChangeRolesAsync(userId, request, add: false, cancellationToken).ConfigureAwait(false),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		};
#pragma warning restore CA2000
	}

	private static Dictionary<string, string> ReadQuery(string query) =>
		query.TrimStart('?')
			.Split('&', StringSplitOptions.RemoveEmptyEntries)
			.Select(pair => pair.Split('=', 2))
			.ToDictionary(
				pair => Uri.UnescapeDataString(pair[0]),
				pair => pair.Length > 1 ? Uri.UnescapeDataString(pair[1]) : string.Empty,
				StringComparer.Ordinal);

	/// <summary>One page of <paramref name="items" />, by <c>page</c> and <c>per_page</c>, as Auth0 pages them.</summary>
	private static HttpResponseMessage Page(string name, IEnumerable<JsonObject> items, Dictionary<string, string> query)
	{
		JsonObject[] all = [.. items];
		int page = query.TryGetValue("page", out string? pageText) ? int.Parse(pageText, CultureInfo.InvariantCulture) : 0;
		int perPage = query.TryGetValue("per_page", out string? perPageText)
			? int.Parse(perPageText, CultureInfo.InvariantCulture)
			: 50;
		JsonObject[] slice = [.. all.Skip(page * perPage).Take(perPage)];

		JsonObject body = new()
		{
			["start"] = page * perPage,
			["limit"] = perPage,
			["length"] = slice.Length,
			["total"] = all.Length,
			[name] = new JsonArray([.. slice]),
		};

		return Json(HttpStatusCode.OK, body.ToJsonString());
	}

	private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
		new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

	private static JsonObject ToJson(MadeUpUser user) =>
		new() { ["user_id"] = user.Id, ["name"] = user.Name, ["email"] = user.Email, ["email_verified"] = true };

	private static JsonObject ToJson(MadeUpRole role) =>
		new() { ["id"] = role.Id, ["name"] = role.Name, ["description"] = role.Description };

	private MadeUpRole[] RolesOf(string userId)
	{
		lock (_gate)
		{
			return _rolesByUser.TryGetValue(userId, out HashSet<string>? roleIds)
				? [.. Roles.Where(role => roleIds.Contains(role.Id))]
				: [];
		}
	}

	private async Task<HttpResponseMessage> ChangeRolesAsync(
		string userId, HttpRequestMessage request, bool add, CancellationToken cancellationToken)
	{
		if (Users.All(user => user.Id != userId) || request.Content is null)
		{
			return new HttpResponseMessage(HttpStatusCode.NotFound);
		}

		string body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		string[] roleIds = JsonNode.Parse(body)?["roles"]?.AsArray().Select(node => node!.GetValue<string>()).ToArray() ?? [];
		if (roleIds.Length == 0 || roleIds.Any(roleId => Roles.All(role => role.Id != roleId)))
		{
			return Json(HttpStatusCode.BadRequest, JsonSerializer.Serialize(new { message = "Unknown Role" }));
		}

		lock (_gate)
		{
			HashSet<string> held = _rolesByUser.TryGetValue(userId, out HashSet<string>? roles) ? roles : [];
			_rolesByUser[userId] = held;
			foreach (string roleId in roleIds)
			{
				_ = add ? held.Add(roleId) : held.Remove(roleId);
			}
		}

		return new HttpResponseMessage(HttpStatusCode.NoContent);
	}

	private sealed record MadeUpUser(string Id, string Name, string Email);

	private sealed record MadeUpRole(string Id, string Name, string Description);
}

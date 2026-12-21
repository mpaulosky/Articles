// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     HtmlTable.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  UI.Preview.Tests
// =============================================

using System.Net;
using System.Text.RegularExpressions;

namespace UI.Preview.Tests;

/// <summary>
///     Reads a prerendered page's table rows as the text of their cells, tags, Blazor's comment markers and spacing
///     taken out, and its one <c>&lt;title&gt;</c>.
/// </summary>
internal static partial class HtmlTable
{
	/// <summary>Each <c>&lt;tr&gt;</c> with <c>&lt;td&gt;</c> cells, as the cells' text.</summary>
	public static IReadOnlyList<string[]> Rows(string html) =>
	[
		.. RowPattern().Matches(html)
			.Select(row => CellPattern().Matches(row.Groups["cells"].Value).Select(cell => Text(cell.Groups["cell"].Value)).ToArray())
			.Where(cells => cells.Length > 0),
	];

	/// <summary>The text of every <c>&lt;title&gt;</c> on the page.</summary>
	public static IReadOnlyList<string> Titles(string html) =>
		[.. TitlePattern().Matches(html).Select(title => Text(title.Groups["title"].Value))];

	private static string Text(string markup) =>
		SpacePattern().Replace(WebUtility.HtmlDecode(TagPattern().Replace(markup, " ")), " ").Trim();

	[GeneratedRegex("<tr[^>]*>(?<cells>.*?)</tr>", RegexOptions.Singleline)]
	private static partial Regex RowPattern();

	[GeneratedRegex("<td[^>]*>(?<cell>.*?)</td>", RegexOptions.Singleline)]
	private static partial Regex CellPattern();

	[GeneratedRegex("<title[^>]*>(?<title>.*?)</title>", RegexOptions.Singleline)]
	private static partial Regex TitlePattern();

	[GeneratedRegex("<!--.*?-->|<[^>]+>", RegexOptions.Singleline)]
	private static partial Regex TagPattern();

	[GeneratedRegex(@"\s+")]
	private static partial Regex SpacePattern();
}

// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     GateSettings.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Workshop
// =============================================

namespace Workshop.Config;

/// <summary>
///   The Gate's settings a repository may change (factory/ADOPTING.md). A config without <c>gate</c> gets
///   <see cref="Default" />.
/// </summary>
/// <param name="MaxLineWidth">
///   The widest a C# or Razor line a branch adds may be, counting a tab as 2 columns; 0 turns the rule off.
/// </param>
public sealed record GateSettings(int MaxLineWidth = 120)
{
	/// <summary>Lines stop at 120 columns.</summary>
	public static GateSettings Default { get; } = new();
}

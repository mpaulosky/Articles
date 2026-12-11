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
/// <param name="PushWithoutHook">
///   Whether <c>gate.cs --push</c> skips the repository's pre-push hook: for a hook that asks for a review the job's own
///   reviewers and approver stand in for. The Gate has run the Checks by then, and CI runs them again.
/// </param>
public sealed record GateSettings(int MaxLineWidth = 120, bool PushWithoutHook = false)
{
	/// <summary>Lines stop at 120 columns, and a push goes through the hook.</summary>
	public static GateSettings Default { get; } = new();
}

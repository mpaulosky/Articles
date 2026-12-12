// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     GitHubMetadataProviderTestCollectionDefinition.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web.Tests
// =============================================

namespace Web.Tests;

/// <summary>
///     xUnit collection for <see cref="GitHubMetadataProviderTests" />. Those tests change the process-wide
///     <see cref="System.Environment.CurrentDirectory" />, so the collection runs with parallelization disabled and no
///     other test (such as a <c>WebApplicationFactory</c> test that resolves its content root from the current
///     directory) runs while the directory is changed.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GitHubMetadataProviderTestCollectionDefinition
{
	public const string Name = "GitHub metadata provider tests";
}

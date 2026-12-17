// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     IUploadRepository.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using Web.Components.Features.Articles.Entities;

namespace Web.Data;

/// <summary>
///     Stores and finds the <see cref="Upload" /> records that say who uploaded each stored file.
/// </summary>
public interface IUploadRepository
{
	/// <summary>
	///     Saves the record of an uploaded file.
	/// </summary>
	/// <param name="upload">The record to save.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that completes once the record is saved.</returns>
	Task AddAsync(Upload upload, CancellationToken cancellationToken = default);

	/// <summary>
	///     Gets the record of the file stored under <paramref name="fileName" />, matched exactly.
	/// </summary>
	/// <param name="fileName">The stored file name.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>The record if one exists; otherwise, null.</returns>
	Task<Upload?> GetByFileNameAsync(string fileName, CancellationToken cancellationToken = default);

	/// <summary>
	///     Deletes the record of the file stored under <paramref name="fileName" />, matched exactly, as
	///     <see cref="GetByFileNameAsync" /> matches it. A name with no record is not an error: nothing is deleted.
	/// </summary>
	/// <param name="fileName">The stored file name.</param>
	/// <param name="cancellationToken">The cancellation token.</param>
	/// <returns>A task that completes once the file name has no record.</returns>
	Task DeleteByFileNameAsync(string fileName, CancellationToken cancellationToken = default);
}

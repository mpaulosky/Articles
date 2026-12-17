// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     Upload.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

namespace Web.Components.Features.Articles.Entities;

/// <summary>
///     Records who uploaded a stored file through the editor, and when. Only the recorded uploader or an Admin
///     may cause the file to be deleted when it's removed from an Article.
/// </summary>
public sealed class Upload
{
	/// <summary>
	///     Initializes a new instance of the <see cref="Upload" /> class.
	/// </summary>
	/// <param name="fileName">The stored file name, as the file storage returned it.</param>
	/// <param name="uploaderUserId">The id of the user who uploaded the file.</param>
	/// <param name="uploadedAt">When the file was uploaded, in UTC.</param>
	public Upload(string fileName, string uploaderUserId, DateTime uploadedAt)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
		ArgumentException.ThrowIfNullOrWhiteSpace(uploaderUserId);

		FileName = fileName;
		UploaderUserId = uploaderUserId;
		UploadedAt = uploadedAt;
	}

	/// <summary>
	///     Gets the stored file name, which identifies the record.
	/// </summary>
	public string FileName { get; private set; }

	/// <summary>
	///     Gets the id of the user who uploaded the file.
	/// </summary>
	public string UploaderUserId { get; private set; }

	/// <summary>
	///     Gets when the file was uploaded, in UTC.
	/// </summary>
	public DateTime UploadedAt { get; private set; }
}

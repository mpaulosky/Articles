// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     IQuery.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

using System.Diagnostics.CodeAnalysis;

namespace Web.MyMediator;

[SuppressMessage("Design", "CA1040:Avoid empty interfaces",
	Justification = "Marker interface used as a generic constraint by the mediator pipeline; it has no members by design.")]
public interface IQuery<TResponse> : IRequest<TResponse>
{
}

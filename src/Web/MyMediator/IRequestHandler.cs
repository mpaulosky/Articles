// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     IRequestHandler.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

namespace Web.MyMediator;

public interface IRequestHandler<in TRequest, TResponse>
	where TRequest : IRequest<TResponse>
{
	Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
}

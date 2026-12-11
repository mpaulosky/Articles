// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     IPipelineBehavior.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

namespace Web.MyMediator;

public interface IPipelineBehavior<TRequest, TResponse>
	where TRequest : IRequest<TResponse>
{
	Task<TResponse> Handle(
		TRequest request,
		Func<TRequest, CancellationToken, Task<TResponse>> continuation,
		CancellationToken cancellationToken);
}

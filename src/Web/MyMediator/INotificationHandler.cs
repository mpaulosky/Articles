// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     INotificationHandler.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  Web
// =============================================

namespace Web.MyMediator;

public interface INotificationHandler<in TNotification>
	where TNotification : INotification
{
	Task Handle(TNotification notification, CancellationToken cancellationToken);
}

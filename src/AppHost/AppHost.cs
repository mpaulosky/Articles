// =============================================
// Copyright (c) 2026. All rights reserved.
// File Name :     AppHost.cs
// Company :       mpaulosky
// Author :        mpaulosky
// Solution Name : Articles
// Project Name :  AppHost
// =============================================

using AppHost;

using Aspire.Hosting.Dotnet;

var builder = DistributedApplication.CreateBuilder(args);

// Configure resources
var redisCache = builder.AddRedisServices();
var mongoDb = builder.AddMongoDbServices();

// Web project with health check and resource dependencies. The path is relative to this project's folder: keep it in
// step with AppHost.csproj's ProjectReference to Web, which builds Web before the AppHost. A test in AppHost.Tests
// checks that it names src/Web/Web.csproj.
builder.AddDotnetProject("web", "../Web/Web.csproj")
	// Ensure the app binds to HTTPS on port 5137 to match the secure local dev profile.
	// Also, explicitly pass the Mongo connection string and database name: Web reads ConnectionStrings:articlesdb and
	// falls back to MONGODB_CONNECTION_STRING, and reads MONGODB_DATABASE_NAME (Program.cs).
	//.WithEnvironment("ASPNETCORE_URLS", "https://localhost:5137")
	.WithEnvironment("ConnectionStrings__articlesdb", mongoDb)
	.WithEnvironment("ConnectionStrings__Server", mongoDb)
	.WithEnvironment("MONGODB_CONNECTION_STRING", mongoDb)
	.WithEnvironment("MONGODB_DATABASE_NAME", DatabaseName)
	.WithEnvironment("GITHUB_REPOSITORY", "mpaulosky/Articles")
	.WithEnvironment("GITHUB_REPOSITORY_URL", "https://github.com/mpaulosky/Articles.git")
	.WithExternalHttpEndpoints()
	.WithHttpHealthCheck("/health")
	.WithReference(redisCache)
	.WithReference(mongoDb);

builder.Build().Run();

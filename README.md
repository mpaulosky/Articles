# Articles

[![.NET 11](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![MIT License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![xUnit Tests](https://img.shields.io/badge/Tests-xUnit-blueviolet?logo=github)](https://github.com/mpaulosky/Articles/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/mpaulosky/Articles?logo=github&color=blue&label=Release)](https://github.com/mpaulosky/Articles/releases/latest)

[![CI/CD](https://github.com/mpaulosky/Articles/actions/workflows/ci.yml/badge.svg)](https://github.com/mpaulosky/Articles/actions/workflows/ci.yml)

[![Open Issues](https://img.shields.io/github/issues/mpaulosky/Articles?color=0366d6)](https://github.com/mpaulosky/Articles/issues?q=is%3Aopen+is%3Aissue)
[![Closed Issues](https://img.shields.io/github/issues-closed/mpaulosky/Articles?color=6f42c1)](https://github.com/mpaulosky/Articles/issues?q=is%3Aclosed+is%3Aissue)
[![Open PRs](https://img.shields.io/github/issues-pr/mpaulosky/Articles?color=28a745)](https://github.com/mpaulosky/Articles/pulls?q=is%3Aopen+is%3Apr)
[![Closed PRs](https://img.shields.io/github/issues-pr-closed/mpaulosky/Articles?color=6f42c1)](https://github.com/mpaulosky/Articles/pulls?q=is%3Aclosed+is%3Apr)

## Purpose

This repository is designed to create a Web application that allows a user to
 create articles on any topic they wish and manage the publication of said
 articles when they are completed. The articles include a title, an
 introduction, a category, and the content of the full article. It also allows
 adding links, pictures, and other attachments. The author is responsible for managing their own articles.
 They can create, edit, and delete their articles as needed.
 An administrator oversees the platform to ensure content quality and compliance.

## Repository structure

- [src](src): the .NET projects (the Blazor web app and its Aspire host).
- [tests](tests): architecture, unit, component, integration and end-to-end test suites.
- [docs](docs): the development process, decisions, ADRs and release posts.
- [factory](factory): the Workshop, which builds changes from issues, and `checks.sh`, the checks CI runs.
- [.github](.github): CI, CodeQL and release workflows, the pre-push hook and contributor instructions.

## Documentation

- [Contributing guide](docs/CONTRIBUTING.md): setting up, the checks, and how a change reaches `main`.
- [Decisions](docs/decisions.md) and [ADRs](docs/adr): why the code is the way it is.
- [Release posts](docs/blogs/README.md): one post per release.

## Quick start

```bash
git clone https://github.com/mpaulosky/Articles.git
cd Articles
git config core.hooksPath .github/hooks
dotnet build Articles.slnx
dotnet test --solution Articles.slnx
```

## Releases

<!-- RELEASES_START -->

| Version | Date | Title | Blog post |
| ------- | ---- | ----- | --------- |
| [v0.1.196](https://github.com/mpaulosky/Articles/releases/tag/v0.1.196) | 2026-12-17 | docs(context): Record that only the Author or an Admin may delete an Article | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-550-docs-context-record-that-only-the-author-or-an-admin-may-delete-an-article.md) |
| [v0.1.195](https://github.com/mpaulosky/Articles/releases/tag/v0.1.195) | 2026-12-17 | fix(web): Ask Auth0 that the caller is still Admin before a Role change | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-544-fix-web-ask-auth0-that-the-caller-is-still-admin-before-a-role-change.md) |
| [v0.1.194](https://github.com/mpaulosky/Articles/releases/tag/v0.1.194) | 2026-12-17 | fix(web): Delete a removed upload only for its uploader or an Admin | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-546-fix-web-delete-a-removed-upload-only-for-its-uploader-or-an-admin.md) |
| [v0.1.193](https://github.com/mpaulosky/Articles/releases/tag/v0.1.193) | 2026-12-17 | test(web): Guard the change tracker clear in ArticleRepository.UpdateAsync | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-540-test-web-guard-the-change-tracker-clear-in-articlerepository-updateasync.md) |
| [v0.1.192](https://github.com/mpaulosky/Articles/releases/tag/v0.1.192) | 2026-12-17 | chore(workshop): Reapply the Workshop v0.3.1 | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-541-chore-workshop-reapply-the-workshop-v0-3-1.md) |
| [v0.1.191](https://github.com/mpaulosky/Articles/releases/tag/v0.1.191) | 2026-12-17 | chore(workshop): Send Auth0 sign-in Roles caching to a person | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-536-chore-workshop-send-auth0-sign-in-roles-caching-to-a-person.md) |
| [v0.1.190](https://github.com/mpaulosky/Articles/releases/tag/v0.1.190) | 2026-12-17 | docs(adr): Record that each stored ArticleImage keeps its ArticleId | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-535-docs-adr-record-that-each-stored-articleimage-keeps-its-articleid.md) |
| [v0.1.189](https://github.com/mpaulosky/Articles/releases/tag/v0.1.189) | 2026-12-17 | fix(web): Compare uploaded file names one way, ignoring case | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-531-fix-web-compare-uploaded-file-names-one-way-ignoring-case.md) |
| [v0.1.188](https://github.com/mpaulosky/Articles/releases/tag/v0.1.188) | 2026-12-17 | fix(service-defaults): Keep Auth0 user ids out of HttpClient traces | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-529-fix-service-defaults-keep-auth0-user-ids-out-of-httpclient-traces.md) |
| [v0.1.187](https://github.com/mpaulosky/Articles/releases/tag/v0.1.187) | 2026-12-17 | fix(web): Check the Admin Role on the server before changing a user's Roles | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-526-fix-web-check-the-admin-role-on-the-server-before-changing-a-user-s-roles.md) |

<!-- RELEASES_END -->

[All releases →](https://github.com/mpaulosky/Articles/releases)

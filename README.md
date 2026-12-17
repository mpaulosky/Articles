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
| [v0.1.204](https://github.com/mpaulosky/Articles/releases/tag/v0.1.204) | 2026-12-17 | docs(workshop): Fix the board's port and note the sandbox in CLAUDE.md | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-572-docs-workshop-fix-the-board-s-port-and-note-the-sandbox-in-claude-md.md) |
| [v0.1.203](https://github.com/mpaulosky/Articles/releases/tag/v0.1.203) | 2026-12-17 | feat(web): Sign the circuit out at the third no-free-slot revalidation in a row | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-568-feat-web-sign-the-circuit-out-at-the-third-no-free-slot-revalidation-in-a-row.md) |
| [v0.1.202](https://github.com/mpaulosky/Articles/releases/tag/v0.1.202) | 2026-12-17 | chore(web): Keep the circuit when a revalidation gets no lookup slot | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-559-chore-web-keep-the-circuit-when-a-revalidation-gets-no-lookup-slot.md) |
| [v0.1.201](https://github.com/mpaulosky/Articles/releases/tag/v0.1.201) | 2026-12-17 | test(web): Pin the Auth0 user read's fields and take Renewed out of UserSeen | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-562-test-web-pin-the-auth0-user-read-s-fields-and-take-renewed-out-of-userseen.md) |
| [v0.1.200](https://github.com/mpaulosky/Articles/releases/tag/v0.1.200) | 2026-12-17 | fix(web): Ask Auth0 that the caller is still Admin before the Role read queries | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-558-fix-web-ask-auth0-that-the-caller-is-still-admin-before-the-role-read-queries.md) |
| [v0.1.199](https://github.com/mpaulosky/Articles/releases/tag/v0.1.199) | 2026-12-17 | chore(workshop): Reapply the Workshop v0.3.3 | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-561-chore-workshop-reapply-the-workshop-v0-3-3.md) |
| [v0.1.198](https://github.com/mpaulosky/Articles/releases/tag/v0.1.198) | 2026-12-17 | fix(web): Delete an Upload record with its file and save it on its own context | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-552-fix-web-delete-an-upload-record-with-its-file-and-save-it-on-its-own-context.md) |
| [v0.1.197](https://github.com/mpaulosky/Articles/releases/tag/v0.1.197) | 2026-12-17 | fix(web): Sign out blocked users and expired sessions | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-553-fix-web-sign-out-blocked-users-and-expired-sessions.md) |
| [v0.1.196](https://github.com/mpaulosky/Articles/releases/tag/v0.1.196) | 2026-12-17 | docs(context): Record that only the Author or an Admin may delete an Article | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-550-docs-context-record-that-only-the-author-or-an-admin-may-delete-an-article.md) |
| [v0.1.195](https://github.com/mpaulosky/Articles/releases/tag/v0.1.195) | 2026-12-17 | fix(web): Ask Auth0 that the caller is still Admin before a Role change | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-544-fix-web-ask-auth0-that-the-caller-is-still-admin-before-a-role-change.md) |

<!-- RELEASES_END -->

[All releases →](https://github.com/mpaulosky/Articles/releases)

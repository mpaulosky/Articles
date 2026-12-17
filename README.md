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
| [v0.1.186](https://github.com/mpaulosky/Articles/releases/tag/v0.1.186) | 2026-12-17 | fix(web): Share and limit Auth0 role lookups across circuits | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-522-fix-web-share-and-limit-auth0-role-lookups-across-circuits.md) |
| [v0.1.185](https://github.com/mpaulosky/Articles/releases/tag/v0.1.185) | 2026-12-17 | fix(web): Clear the change tracker after each Article save | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-521-fix-web-clear-the-change-tracker-after-each-article-save.md) |
| [v0.1.184](https://github.com/mpaulosky/Articles/releases/tag/v0.1.184) | 2026-12-17 | chore(workshop): Run up to three jobs at once | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-517-chore-workshop-run-up-to-three-jobs-at-once.md) |
| [v0.1.183](https://github.com/mpaulosky/Articles/releases/tag/v0.1.183) | 2026-12-17 | fix(web): Revalidate the signed-in user and stop logging claim values | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-498-fix-web-revalidate-the-signed-in-user-and-stop-logging-claim-values.md) |
| [v0.1.182](https://github.com/mpaulosky/Articles/releases/tag/v0.1.182) | 2026-12-17 | fix(web): Keep an uploaded image another Article still references | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-511-fix-web-keep-an-uploaded-image-another-article-still-references.md) |
| [v0.1.181](https://github.com/mpaulosky/Articles/releases/tag/v0.1.181) | 2026-12-17 | chore(tests): Turn BL0013 back on in the UI tests and share FollowLink | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-506-chore-tests-turn-bl0013-back-on-in-the-ui-tests-and-share-followlink.md) |
| [v0.1.180](https://github.com/mpaulosky/Articles/releases/tag/v0.1.180) | 2026-12-17 | fix(web): Check the user's rights on the server for Update, Delete and Create | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-500-fix-web-check-the-user-s-rights-on-the-server-for-update-delete-and-create.md) |
| [v0.1.179](https://github.com/mpaulosky/Articles/releases/tag/v0.1.179) | 2026-12-17 | build: Target .NET 11 and its 11.x packages | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-17-pr-499-build-target-net-11-and-its-11-x-packages.md) |
| [v0.1.178](https://github.com/mpaulosky/Articles/releases/tag/v0.1.178) | 2026-12-16 | fix(web): Check the user's rights on the server for Archive, Unarchive, Publish and Unpublish | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-16-pr-494-fix-web-check-the-user-s-rights-on-the-server-for-archive-unarchive-publish-and-unpublish.md) |
| [v0.1.177](https://github.com/mpaulosky/Articles/releases/tag/v0.1.177) | 2026-12-16 | fix(web): Fix the .NET 11 analyzer errors and re-apply rights on sign-in changes | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-16-pr-491-fix-web-fix-the-net-11-analyzer-errors-and-re-apply-rights-on-sign-in-changes.md) |

<!-- RELEASES_END -->

[All releases →](https://github.com/mpaulosky/Articles/releases)

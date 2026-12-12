# Articles

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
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
| [v0.1.152](https://github.com/mpaulosky/Articles/releases/tag/v0.1.152) | 2026-12-12 | chore(workshop): Reapply the Workshop at v0.2.16 | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-12-pr-412-chore-workshop-reapply-the-workshop-at-v0-2-16.md) |
| [v0.1.151](https://github.com/mpaulosky/Articles/releases/tag/v0.1.151) | 2026-12-12 | fix(hooks): Refuse a push when the checks change the repository | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-12-pr-410-fix-hooks-refuse-a-push-when-the-checks-change-the-repository.md) |
| [v0.1.150](https://github.com/mpaulosky/Articles/releases/tag/v0.1.150) | 2026-12-12 | test(web): Run GitHubMetadataProviderTests in a non-parallel collection | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-12-pr-409-test-web-run-githubmetadataprovidertests-in-a-non-parallel-collection.md) |
| [v0.1.149](https://github.com/mpaulosky/Articles/releases/tag/v0.1.149) | 2026-12-12 | chore(workshop): Apply the Workshop from mpaulosky/workshop v0.2.0 | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-12-pr-407-chore-workshop-apply-the-workshop-from-mpaulosky-workshop-v0-2-0.md) |
| [v0.1.148](https://github.com/mpaulosky/Articles/releases/tag/v0.1.148) | 2026-12-12 | chore(workshop): Take the same engine bytes as upstream | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-12-pr-405-chore-workshop-take-the-same-engine-bytes-as-upstream.md) |
| [v0.1.147](https://github.com/mpaulosky/Articles/releases/tag/v0.1.147) | 2026-12-12 | chore(workshop): Port upstream's read-only spec-writer, per-repository dashboard and CodeQL | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-12-pr-403-chore-workshop-port-upstream-s-read-only-spec-writer-per-repository-dashboard-and-codeql.md) |
| [v0.1.146](https://github.com/mpaulosky/Articles/releases/tag/v0.1.146) | 2026-12-12 | feat(workshop): Adopt the Workshop and Auth0-Management's process | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-11-pr-397-feat-workshop-adopt-the-workshop-and-auth0-management-s-process.md) |
| [v0.1.145](https://github.com/mpaulosky/Articles/releases/tag/v0.1.145) | 2026-12-11 | fix(deps): Lift the two transitive packages NuGet's audit now fails | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-11-pr-392-fix-deps-lift-the-two-transitive-packages-nuget-s-audit-now-fails.md) |
| [v0.1.144](https://github.com/mpaulosky/Articles/releases/tag/v0.1.144) | 2026-11-29 | build(deps): Upgrade Aspire to 17.0.0 | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-11-29-pr-384-build-deps-upgrade-aspire-to-17-0-0.md) |
| [v0.1.143](https://github.com/mpaulosky/Articles/releases/tag/v0.1.143) | 2026-11-18 | chore(sandcastle): Rename the sandbox gate to sandbox-gate.sh | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-11-18-pr-376-chore-sandcastle-rename-the-sandbox-gate-to-sandbox-gate-sh.md) |

<!-- RELEASES_END -->

[All releases →](https://github.com/mpaulosky/Articles/releases)

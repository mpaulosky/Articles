# Articles

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![MIT License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![xUnit Tests](https://img.shields.io/badge/Tests-xUnit-blueviolet?logo=github)](https://github.com/mpaulosky/Articles/actions/workflows/ci.yml)
[![Latest Release](https://img.shields.io/github/v/release/mpaulosky/Articles?logo=github&color=blue&label=Release)](https://github.com/mpaulosky/Articles/releases/latest)

[![CI/CD](https://github.com/mpaulosky/Articles/actions/workflows/ci.yml/badge.svg)](https://github.com/mpaulosky/Articles/actions/workflows/ci.yml)
[![CodeCov Coverage](https://codecov.io/gh/mpaulosky/Articles/branch/main/graph/badge.svg)](https://codecov.io/gh/mpaulosky/Articles)
[![Coverage Gate](https://img.shields.io/badge/Coverage%20Gate-≥80%25-brightgreen?logo=codecov)](https://github.com/mpaulosky/Articles/actions/workflows/ci.yml)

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
- [.github](.github): CI, release and lint workflows, git hooks and contributor instructions.

## Documentation

- [Development process](docs/PROCESS.md): hooks, branches, worktrees, commits, pull requests and releases.
- [Contributing guide](docs/CONTRIBUTING.md): setting up and validating a change.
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
| [v0.1.145](https://github.com/mpaulosky/Articles/releases/tag/v0.1.145) | 2026-12-11 | fix(deps): Lift the two transitive packages NuGet's audit now fails | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-11-pr-392-fix-deps-lift-the-two-transitive-packages-nuget-s-audit-now-fails.md) |
| [v0.1.144](https://github.com/mpaulosky/Articles/releases/tag/v0.1.144) | 2026-11-29 | build(deps): Upgrade Aspire to 17.0.0 | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-11-29-pr-384-build-deps-upgrade-aspire-to-17-0-0.md) |
| [v0.1.143](https://github.com/mpaulosky/Articles/releases/tag/v0.1.143) | 2026-11-18 | chore(sandcastle): Rename the sandbox gate to sandbox-gate.sh | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-11-18-pr-376-chore-sandcastle-rename-the-sandbox-gate-to-sandbox-gate-sh.md) |
| [v0.1.142](https://github.com/mpaulosky/Articles/releases/tag/v0.1.142) | 2026-11-01 | chore(web): Replace SVG favicon with PNG | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-11-01-pr-370-chore-web-replace-svg-favicon-with-png.md) |
| [v0.1.141](https://github.com/mpaulosky/Articles/releases/tag/v0.1.141) | 2026-10-26 | chore: Re-apply the repo-ci-baseline Template | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-10-26-pr-365-chore-re-apply-the-repo-ci-baseline-template.md) |
| [v0.1.140](https://github.com/mpaulosky/Articles/releases/tag/v0.1.140) | 2026-10-26 | chore: Re-apply the repo-ci-baseline Template | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-10-26-pr-363-chore-re-apply-the-repo-ci-baseline-template.md) |
| [v0.1.139](https://github.com/mpaulosky/Articles/releases/tag/v0.1.139) | 2026-10-26 | chore: Re-apply the repo-ci-baseline Template | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-10-26-pr-362-chore-re-apply-the-repo-ci-baseline-template.md) |
| [v0.1.138](https://github.com/mpaulosky/Articles/releases/tag/v0.1.138) | 2026-10-26 | chore(sandcastle): Add the names the local review and the Owned modules read | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-10-26-pr-360-chore-sandcastle-add-the-names-the-local-review-and-the-owned-modules-read.md) |
| [v0.1.137](https://github.com/mpaulosky/Articles/releases/tag/v0.1.137) | 2026-10-25 | chore(sandcastle): Migrate to the Baseline Template's full pipeline | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-10-25-pr-358-chore-sandcastle-migrate-to-the-baseline-template-s-full-pipeline.md) |
| [v0.1.136](https://github.com/mpaulosky/Articles/releases/tag/v0.1.136) | 2026-10-20 | chore: Re-apply the repo-ci-baseline Template | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-10-20-pr-351-chore-re-apply-the-repo-ci-baseline-template.md) |

<!-- RELEASES_END -->

[All releases →](https://github.com/mpaulosky/Articles/releases)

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
| [v0.1.218](https://github.com/mpaulosky/Articles/releases/tag/v0.1.218) | 2026-12-21 | fix(preview): Narrow the WebSocket exception to the Blazor handshake | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-21-pr-616-fix-preview-narrow-the-websocket-exception-to-the-blazor-handshake.md) |
| [v0.1.217](https://github.com/mpaulosky/Articles/releases/tag/v0.1.217) | 2026-12-21 | fix(preview): Match the Origin exactly in the preview host's made-up Admin | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-21-pr-613-fix-preview-match-the-origin-exactly-in-the-preview-host-s-made-up-admin.md) |
| [v0.1.216](https://github.com/mpaulosky/Articles/releases/tag/v0.1.216) | 2026-12-21 | fix(preview): Refuse requests with no Sec-Fetch-Site in the preview host's made-up Admin | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-21-pr-610-fix-preview-refuse-requests-with-no-sec-fetch-site-in-the-preview-host-s-made-up-admin.md) |
| [v0.1.215](https://github.com/mpaulosky/Articles/releases/tag/v0.1.215) | 2026-12-21 | fix(preview): Refuse a loopback Origin on another port in the preview host's made-up Admin | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-21-pr-606-fix-preview-refuse-a-loopback-origin-on-another-port-in-the-preview-host-s-made-up-admin.md) |
| [v0.1.214](https://github.com/mpaulosky/Articles/releases/tag/v0.1.214) | 2026-12-21 | chore(workshop): Reapply the Workshop v0.3.13 | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-21-pr-605-chore-workshop-reapply-the-workshop-v0-3-13.md) |
| [v0.1.213](https://github.com/mpaulosky/Articles/releases/tag/v0.1.213) | 2026-12-21 | fix(preview): Refuse cross-site requests in the preview host's made-up Admin | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-21-pr-600-fix-preview-refuse-cross-site-requests-in-the-preview-host-s-made-up-admin.md) |
| [v0.1.212](https://github.com/mpaulosky/Articles/releases/tag/v0.1.212) | 2026-12-21 | feat(workshop): Add a preview host so ui jobs get screenshots and a UX review | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-21-pr-596-feat-workshop-add-a-preview-host-so-ui-jobs-get-screenshots-and-a-ux-review.md) |
| [v0.1.211](https://github.com/mpaulosky/Articles/releases/tag/v0.1.211) | 2026-12-20 | docs(agents): Map the triage roles onto the Workshop's labels | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-20-pr-594-docs-agents-map-the-triage-roles-onto-the-workshop-s-labels.md) |
| [v0.1.210](https://github.com/mpaulosky/Articles/releases/tag/v0.1.210) | 2026-12-20 | chore(workshop): Work up to four jobs at once | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-20-pr-593-chore-workshop-work-up-to-four-jobs-at-once.md) |
| [v0.1.209](https://github.com/mpaulosky/Articles/releases/tag/v0.1.209) | 2026-12-20 | refactor(web): Read Footer's copyright year from the injected TimeProvider | [Post](https://github.com/mpaulosky/Articles/blob/main/docs/blogs/2026-12-20-pr-590-refactor-web-read-footer-s-copyright-year-from-the-injected-timeprovider.md) |

<!-- RELEASES_END -->

[All releases →](https://github.com/mpaulosky/Articles/releases)

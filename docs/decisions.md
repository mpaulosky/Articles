# Decisions

Lasting decisions about Articles that don't warrant a full ADR. Architectural decisions with real trade-offs are in
[`adr/`](adr/).

## Tailwind shared component styles

Component CSS shared across pages lives in `src/Web/wwwroot/app.tailwind.css`, as reusable Tailwind component classes
(headings such as `h1` to `h3`, and common layout patterns), rather than repeated utility lists in each page.

## Auth0 Management API configuration is separate from login

Server-side user and role management uses the Auth0 Management API through its own configuration namespace
(`Auth0Management:*`, or all of `Auth0:Management:*` when `Auth0Management:Domain` is unset, read by
`Auth0ManagementApiClientFactory`) and service layer. It authenticates with the client-credentials flow (machine to
machine), so it is independent of the user-login settings (`Auth0:Domain`, `Auth0:ClientId`, `Auth0:ClientSecret`).

## Squad removed (2026-10)

The repo no longer uses the squad-team framework. Its `.squad/` state, coordinator agent, `squad-*` workflows, skill
catalogs, MCP server and `squad*` labels were removed, and the repo moved to the shared CI, release and git-hook
Baseline. Branches followed its standard (`feature/`, `fix/`, `hotfix/`, `chore/`); `squad/` and `sprint/` are retired. The squad decision log's release and blog rules are replaced
by the Baseline's release pipeline, and its session logs and agent history were dropped rather than migrated.

## Auth0-Management's process replaces the Baseline (2026-12)

The Baseline's 14 workflows, three git hooks, `scripts/gate.sh`, `/pre-push-review` and Sandcastle are replaced by
Auth0-Management's process (#395): one CI **Checks** job and one pre-push hook, both running `factory/checks.sh`, its
release and blog-post workflows, and its `.editorconfig`. CodeQL and Dependabot stay. Branches are
`feature/{issue}-{slug}` or `fix/{issue}-{slug}`, and the Workshop (`factory/`, #390) builds issues labelled `workshop`.
`docs/CONTRIBUTING.md` describes the process.

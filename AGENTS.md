# Agent instructions

## Process

Branches, commits, pull requests and the checks follow [`docs/CONTRIBUTING.md`](docs/CONTRIBUTING.md): branches are
`feature/{issue}-{slug}` or `fix/{issue}-{slug}`, and `factory/checks.sh` must pass before a push.

## Agent skills

### Issue tracker

Issues live in this repo's GitHub Issues (`mpaulosky/Articles`), managed via the `gh` CLI. See `docs/agents/issue-tracker.md`.

### Triage labels

Triage with `/triage`, the Workshop's skill. The canonical roles map onto the Workshop's labels: `ready-for-agent` is
`workshop` and `ready-for-human` is `manual-run`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context layout: `CONTEXT.md` + `docs/adr/` at the repo root. See `docs/agents/domain.md`.

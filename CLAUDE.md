# CLAUDE.md

@AGENTS.md
@CONTEXT.md

The coding and testing rules are in `.github/instructions/`. Read the ones whose `applyTo` matches the files you touch.

## The Workshop

`factory/` holds the Workshop, the software factory that turns an issue labelled `workshop` into a merged pull request.
It came from mpaulosky/Auth0-Management; `factory/ADOPTING.md` says what was changed for this repository, and
`factory/CLAUDE.md` describes each script.

```bash
/workshop run                                           # in Claude Code: work the queue, up to two jobs at once
/workshop retro [since <issue or date>]                 # in Claude Code: count how the jobs went, suggest changes
/triage <issue>                                         # in Claude Code: propose splits, labels and blockers
factory/checks.sh [--merge]                             # what gate.cs runs; --merge adds AppHost and E2E tests
dotnet run factory/bin/job.cs -- list                   # the Workshop's jobs
dotnet run factory/bin/gate.cs -- --baseline            # on a clean main: record its test count for later gates
dotnet run factory/bin/dashboard.cs -- --serve --open  # the board of jobs on http://127.0.0.1:5090/
```

- Start `/workshop run` with `GATE_SKIP_REVIEW=1` in the environment. `gate.cs` pushes through the pre-push hook, whose
  `scripts/gate.sh` would otherwise ask for a `/pre-push-review` record; the Workshop's own reviewers review each job.
- A person changes the protected paths (`protectedPaths` in `factory/config.json`) by hand: file that work as its own
  issue labelled `manual-run`, without `workshop`.
- Never label an issue both `workshop` and `Sandcastle` (or `Sandcastle:local`): each would build it.
- Docker must be running: `Web.Integration.Tests` start MongoDB in a container.

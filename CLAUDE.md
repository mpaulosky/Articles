# CLAUDE.md

@AGENTS.md
@CONTEXT.md

The coding and testing rules are in `.github/instructions/`. Read the ones whose `applyTo` matches the files you touch.

## The Workshop

`factory/` holds the Workshop, the software factory that turns an issue labelled `workshop` into a merged pull request.
It came from mpaulosky/Auth0-Management; `factory/ADOPTING.md` says what was changed for this repository, and
`factory/CLAUDE.md` describes each script. It builds on its own `factory/Directory.*.props`, on `net11.0` (the SDK in
`global.json`), apart from the app's .NET 10 projects.

Its words, used in the agents, scripts and job files:

- **Job**: the Workshop's work on one issue, from Intake until it's Merged or Rejected; an issue gets one Job, ever.
- **Kind**: what a Job sets out to do, which decides what it may change: feature, change, fix, refactor or test-fix.
- **Risk** (low, medium, high) and **Surface** (`security`; `ui` is off here): what intake judges, and what decides the
  reviewers.
- **Pipeline** and **Stage**: Intake, Spec, Build, Gate, Review, Approve and Merged, or waiting in NeedsInfo or
  Escalated (on a person), or ended in Rejected.
- **Round**: one attempt by the builder; a Job gets three before a failure escalates it.
- **Checks**: `factory/checks.sh`. **Gate**: the Checks plus the Workshop's own rules for a Job (protected paths,
  test-first, coverage, test count and its Kind). **Merge Gate**: the Gate with `--merge`, run just before merging.

```bash
/workshop run                                           # in Claude Code: work the queue, up to two jobs at once
/workshop retro [since <issue or date>]                 # in Claude Code: count how the jobs went, suggest changes
/triage <issue>                                         # in Claude Code: propose splits, labels and blockers
factory/checks.sh [--merge]                             # what gate.cs runs; --merge adds AppHost and E2E tests
dotnet run factory/bin/job.cs -- list                   # the Workshop's jobs
dotnet run factory/bin/gate.cs -- --baseline            # on a clean main: record its test count for later gates
dotnet run factory/bin/dashboard.cs -- --serve --open  # the board of jobs on http://127.0.0.1:5090/
```

- The pre-push hook (`.github/hooks/pre-push`, on once per clone with `git config core.hooksPath .github/hooks`) runs
  `factory/checks.sh`, as CI's one **Checks** job does. `gate.cs` pushes a job's branch through it too.
- A person changes the protected paths (`protectedPaths` in `factory/config.json`) by hand: file that work as its own
  issue labelled `manual-run`, without `workshop`.
- `job.cs next` skips a queued issue still labelled `needs-triage` (`labels.exclusive` in `factory/config.json`).
- Docker must be running: `Web.Integration.Tests` start MongoDB in a container.

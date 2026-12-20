# CLAUDE.md

@AGENTS.md
@CONTEXT.md

The coding and testing rules are in `.github/instructions/`. Read the ones whose `applyTo` matches the files you touch.

## The Workshop

`factory/` holds the Workshop, the software factory that turns an issue labelled `workshop` into a merged pull request.
It's applied from `mpaulosky/workshop` (`factory/workshop.json` names the version), and `factory/CLAUDE.md` describes
each script. Change its engine, agents, skills and `checks.sh` there and run its `reapply.sh` here, never by hand here:
the next apply overwrites them. This repository's own parts are `factory/config.json`, `factory/triage.md`,
`factory/review.md` (what the agents check in this app), `.claude/rules/testing.md` and
`factory/tests/Workshop.Tests.Repository/Config/`. It builds on its own `factory/Directory.*.props`, on `net11.0` (the
SDK in `global.json`), apart from the app's .NET 11 projects.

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
/workshop run                                           # in Claude Code: work the queue, up to four jobs at once
/workshop retro [since <issue or date>]                 # in Claude Code: count how the jobs went, suggest changes
/triage <issue>                                         # in Claude Code: propose splits, labels and blockers
factory/checks.sh [--merge]                             # what gate.cs runs; --merge adds AppHost and E2E tests
dotnet run factory/bin/job.cs -- list                   # the Workshop's jobs
dotnet run factory/bin/gate.cs -- --baseline            # on a clean main: record its test count for later gates
dotnet run factory/bin/dashboard.cs -- --serve --open  # the board of jobs (port: dashboard.port in factory/config.json)
```

- The pre-push hook (`.github/hooks/pre-push`, on once per clone with `git config core.hooksPath .github/hooks`) runs
  `factory/checks.sh`, as CI's one **Checks** job does. `gate.cs` pushes a job's branch through it too.
- An issue that changes protected paths (`protectedPaths` in `factory/config.json`) names each one as an exact file,
  marked as protected, and is labelled `workshop` like any other when its author has write access. The builder changes
  them, and the Gate holds the push until a person gives a go-ahead. `manual-run`, without `workshop` and worked with
  `/workshop manual <n>`, is for a change a person wants to write by hand; no path requires it.
- `job.cs next` skips a queued issue still labelled `needs-triage` (`labels.exclusive` in `factory/config.json`).
- Docker must be running: `Web.Integration.Tests` start MongoDB in a container.

### Claude Code's command sandbox

These fail inside Claude Code's command sandbox, so run them outside it:

- A script in `factory/bin`, such as `dotnet run factory/bin/job.cs`: its build can't read `.gitmodules`, an unreadable
  placeholder the sandbox puts at the repository's root (`Access to the path '.../.gitmodules' is denied`).
- A restore of the solution, which `factory/checks.sh` and `gate.cs` run, or `dotnet restore` by hand: it hangs with no
  output.
- A build of `src/Web/Web.csproj`: its `pnpm install` can't write the pnpm store
  (`ERR_PNPM_STORE_DIR_OPEN_OPERATION_LOCK`, a read-only file system).

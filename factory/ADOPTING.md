# Adopting the Workshop in another repository

The Workshop was built for the Auth0 Management App, so it isn't a drop-in. Its pipeline, scripts and most agents carry
over unchanged; about a fifth of it assumes this app and has to be rewritten for the new one. This guide says which is
which, and works through a first port to [`mpaulosky/Articles`](https://github.com/mpaulosky/Articles) as the example.

It fits best in a .NET repository with source in `src/`, tests in `tests/` on Microsoft.Testing.Platform, and the
CI Baseline (`repo-ci-baseline`). Other repositories can use it too, at the cost of more of the changes in step 3.

Each repository gets its own copy, and copies drift apart. When you improve the Workshop in one, port the change to the
others by hand.

## 1. What you need

- Claude Code, the .NET SDK the target's `global.json` names (the scripts are C# file-based apps, whatever the target's
  language), `git`, and `gh` signed in with write access to the target.
- Admin access to the target on GitHub, for labels and branch protection.

## 2. Copy the files

From this repository's root, into a clean branch of the target (`feature/<issue>-adopt-workshop`):

| Copy | What it is |
| --- | --- |
| `factory/bin/`, `factory/src/`, `factory/tests/Workshop.Tests.Unit/` | The engine: the scripts, the `Workshop` library and its tests, the same bytes in every repository |
| `factory/tests/Workshop.Tests.Repository/` | Only as a starting point: tests of this repository's own config, agents, skills and hooks, which the target rewrites for its own |
| `factory/config.json`, `factory/triage.md`, `factory/CLAUDE.md`, `factory/ADOPTING.md` | Settings, triage rules, notes |
| `factory/checks.sh` | Only as a starting point: step 3 rewrites it |
| `.claude/agents/workshop-*.md` | The eight agents |
| `.claude/skills/workshop/`, `.claude/skills/triage/` | `/workshop` and `/triage` |
| `.github/hooks/pre-push` | Only if the target has no hook of its own |

Don't copy `factory/jobs/` (every job's state, ignored by git) or `factory/TestResults/`. Add both to the target's
`.gitignore`, with `.worktrees/`.

The Workshop's projects build under the target's root `Directory.Build.props`, `Directory.Packages.props` and
`.editorconfig`. Build them once before anything else:

```bash
dotnet test --project factory/tests/Workshop.Tests.Unit/Workshop.Tests.Unit.csproj
dotnet test --project factory/tests/Workshop.Tests.Repository/Workshop.Tests.Repository.csproj
```

Fix what that turns up in the target, not in the Workshop's code:

- **Package versions.** With Central Package Management, add `FluentAssertions`,
  `Microsoft.Testing.Extensions.CodeCoverage`, `NSubstitute`, `xunit.v3.mtp-v2` and `Microsoft.Playwright` (for
  `shoot.cs`) to `Directory.Packages.props`.
- **File headers.** The engine's files carry one header in every repository, with `Solution Name : Workshop`. If the
  target's `.editorconfig` sets a `file_header_template`, copy this repository's three `factory/**` sections into it as
  they are, so the files stay the same bytes.
- **The solution.** Add the three projects under a `/factory/` folder, so the IDE and `dotnet build` see them.
- **The repository's tests.** `Workshop.Tests.Repository` checks this repository's files: its human paths, its agents'
  wording, its line rule. Change or delete each test that doesn't hold for the target, and add the target's own. Never
  change `Workshop.Tests.Unit` to make it pass: a failure there is a difference that belongs in config.

The engine's unit tests never call git, GitHub or the target's code, so they pass before anything else is set up.

## 3. Change what assumes this app

| Part | What it assumes | What to do |
| --- | --- | --- |
| `factory/checks.sh` | This solution, pnpm, Aspire, Docker E2E tests, and its two slow test projects | Rewrite it. See the contract below. |
| `factory/config.json` `gate` | Code in `src/`, tests in `tests/`, lines of 120 columns | Set `codeFolders`, `testFolders` (each ending in `/`) and `maxLineWidth` when the target differs; leave `gate` out otherwise. |
| `factory/config.json` `labels.exclusive` | None | List labels that keep an issue out of the queue even with `workshop` on it, such as another tool's. |
| `factory/config.json` `protectedPaths` | This repository's build and CI files | List the target's: `factory/**`, `.claude/**`, `.github/**`, `global.json`, `**/.editorconfig`, `**/Directory.*.props`, `**/package.json` and anything else only a person changes. A leading `**/` matches the root's file too. |
| `factory/config.json` `humanPaths` | This app's sign-in and Admin code | List the target's security-critical files. Start small: every match escalates its job. |
| `factory/config.json` `browser.palettes` | This app's Palettes | At least one name: the target's Palettes, or a single one if it has none. |
| `factory/config.json` `browser.preview` | A preview host at `preview/UI.Preview`, pages under `src/UI/`, feature slices under `src/UI/Components/Features/`, alerts on `/admin/users` | Set the target's `project`, `pagesFolder`, `featuresFolder` and `alertRoutes`, or leave `preview` out: `shoot.cs` then prints `NONE`, and `/workshop` skips the UX reviewer. |
| `factory/config.json` `dashboard.port` | 5090 | A port no other repository's board uses, so both boards can run at once. |
| `workshop-reviewer-security.md` | Auth0, the Admin policy, the Management API token | Rewrite its checklist for the target's sign-in, authorization and secrets. |
| `workshop-reviewer-ui.md`, `workshop-reviewer-ux.md` | Theme, Palette, the Users and Roles pages | Rewrite them for the target's UI, or turn them off (below). |
| `.claude/skills/workshop/SKILL.md` step 7.4.4 | The CI Baseline's Release workflow, which opens a release blog pull request after each merge | Keep it with the CI Baseline; otherwise delete the wait. |

### What `checks.sh` must do

The Gate runs the **main checkout's** `factory/checks.sh`, never the job's, so a job can't weaken its own checks. It
reads four things from it:

1. `factory/checks.sh --in <dir>` checks the tree at `<dir>`; `--merge` adds the slow tier. Exit non-zero on any
   failure.
2. Its output holds each test project's `total: <n>` line, as Microsoft.Testing.Platform prints it. The Gate adds
   them up and fails a job that runs fewer tests than `main` did.
3. It writes the merged line coverage to `<dir>/TestResults/coverage/Cobertura.xml` (ReportGenerator's `Cobertura`
   report type). The Gate fails a changed file in `gate.codeFolders` under 80% and a run that writes no report. These
   two `TestResults/` paths are fixed: they're `checks.sh`'s contract with the Gate, not settings.
4. Optionally, `<dir>/TestResults/summary.md`, which the Gate copies to `gate.md`. `summary.cs` writes one from
   `steps.tsv` and the `.trx` reports; Auth0-Management's `checks.sh` calls it from its `EXIT` trap. Articles' doesn't
   yet, so its jobs get no `gate.md`.

A target with a gate script of its own can keep it: make `checks.sh` set up `--in` and coverage, then call it.

### Turning the browser reviews off

Without a preview host (the app with made-up users and data, signing in whoever asks, on loopback only), `shoot.cs` and
the UX reviewer have nothing to run. Until the target has one, leave `browser.preview` out and keep them out of the
pipeline:

- In `workshop-intake.md`, say the target has no `ui` Surface, so intake never flags it. `route.cs` then never names the
  UI or UX reviewer, and the code reviewer still reads every change to a page.
- Leave `routing.ui` and `routing.ux` in `factory/config.json`: `WorkshopConfig` requires them.

## 4. Set up GitHub

1. **Labels**, which `job.cs` adds and removes:

   ```bash
   for label in workshop workshop:in-progress workshop:needs-info workshop:needs-human manual-run; do
     gh label create "$label" --force
   done
   ```

   Their names are `labels` in `factory/config.json`; change both together.
2. **Branch protection on `main`**: pull requests only, with CI's checks required. `job.cs merge` merges only once every
   check on the pull request's head has passed, but without protection nothing stops a person's push.
3. **Squash merging** allowed, since `job.cs merge` squash-merges.
4. **The pre-push hook**: `git config core.hooksPath .github/hooks`. `gate.cs` pushes through it, so the hook must
   pass a branch the Gate has just passed: have it run `checks.sh`, as Auth0-Management's and Articles' do.

### The Gate's settings

`gate` in `factory/config.json` is optional; without it the Gate holds added C# and Razor lines to 120 columns.

- `maxLineWidth`: the widest an added `.cs` or `.razor` line may be, a tab counting as 2. `0` turns the rule off, for a
  repository that states no limit.

`labels.exclusive` lists labels that keep a queued issue from starting, such as another agent's queue or a triage label.

## 5. Check the port

1. `factory/checks.sh` and `factory/checks.sh --merge` pass on `main`.
2. `dotnet run factory/bin/gate.cs -- --baseline` on a clean `main` records a test count above zero. Zero means the
   `total:` lines are missing from `checks.sh`'s output.
3. `dotnet run factory/bin/job.cs -- list` and `job.cs -- queue` run without a refusal.
4. Merge the port by hand, as a person's change: every file in it is protected.
5. File a small, low-risk issue (a test-fix or a refactor), run `/triage <issue>` to label it, then `/workshop run`.
   Watch it all the way to Merged before queueing anything larger, then run `/workshop retro` after a few jobs.

## The Articles port

What Articles has in place of each part, as found on 2026-12-11:

| Part | Articles | What the port needs |
| --- | --- | --- |
| Layout | `src/`, `tests/`, Microsoft.Testing.Platform, .NET 11 SDK | Nothing: the Gate's folders and test count fit. |
| Process and CI | The CI Baseline Template's: 14 workflows, three hooks, `scripts/gate.sh` and a `/pre-push-review` record per push, plus Sandcastle | Replaced with Auth0-Management's (#395): one `ci.yml` **Checks** job and one pre-push hook, both running `factory/checks.sh`; its `release.yml` and C# release scripts; its `.editorconfig`, which fails the build on a missing file header or a block-scoped namespace, with a header section per project (the Workshop's included, so `factory/` has no `.editorconfig` of its own); CodeQL kept. |
| Checks | (as above) | `factory/checks.sh` from Auth0-Management's, with Articles' solution and slow tier (`AppHost.Tests`, `Web.E2E.Tests`). Docker runs in the fast tier too, for `Web.Integration.Tests`' MongoDB, `--merge` installs Playwright's Chromium, and restore isn't locked, since Articles has no lock files. The Workshop's projects are in `Articles.slnx`. |
| Labels | Its own triage labels (`needs-triage`, `ready-for-agent`, ...), none of the Workshop's | Create the five in step 4. |
| Branch protection | A ruleset on `main`: pull requests only, up to date, the required checks green, squash only | Nothing more. |
| Line length | No stated limit; 71 `src/` lines are over 120 columns | `gate.maxLineWidth: 0`. |
| Releases | Auth0-Management's Release workflow, whose blog pull request merges itself | Nothing more: step 7.4.4 waits for it as upstream does. |
| Security | Auth0 sign-in, an Admin who may Archive any Article, Authors who manage their own | The security reviewer's checklist is about Authors and Admins, and `humanPaths` holds the sign-in code, `Program.cs`, `ArticleAuthorizationService` and `CONTEXT.md`. |
| UI | Blazor pages in `src/Web/Components/`, no preview host | Turn the browser reviews off (step 3). |
| Glossary and rules | `CONTEXT.md` and `AGENTS.md`; coding rules under `.github/instructions/` | The agents read `CLAUDE.md`, `CONTEXT.md` and `.claude/rules/`. Add a `CLAUDE.md` that points at `AGENTS.md` and the instructions. |

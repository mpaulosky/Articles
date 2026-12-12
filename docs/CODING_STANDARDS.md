# Coding standards

The rules for code in this repository, for people. Most live in `.github/instructions/`, each applying to the files
its `applyTo` matches; the test rules live in `.claude/rules/`, which Claude Code loads when it works on files its
`paths` match. The Workshop's builder and code reviewer work to both. `.editorconfig` wins on formatting and naming,
and `factory/checks.sh` enforces what a tool can.

| Rules | Covers |
| --- | --- |
| [`.github/instructions/dotnet-project.instructions.md`](../.github/instructions/dotnet-project.instructions.md) | C#, project layout, and testing conventions |
| [`.github/instructions/blazor.instructions.md`](../.github/instructions/blazor.instructions.md) | Razor components and their styles |
| [`.github/instructions/mongo-dba.instructions.md`](../.github/instructions/mongo-dba.instructions.md) | MongoDB data and queries |
| [`.github/instructions/markdown.instructions.md`](../.github/instructions/markdown.instructions.md) | Markdown |
| [`.github/instructions/blog.instructions.md`](../.github/instructions/blog.instructions.md) | Blog posts in `docs/blogs/` |
| [`.github/instructions/git-commit-instructions.md`](../.github/instructions/git-commit-instructions.md) | Commit messages |
| [`.claude/rules/testing.md`](../.claude/rules/testing.md) | Test projects, names, and what a test proves |

## Where a rule goes

- A tool can check it: an analyzer, `.editorconfig` or a step in `factory/checks.sh`, not a rules file.
- It needs judgement: the rules file whose `paths` cover the files it's about, with a short example of good and bad.
- It's about this app's domain (what's out of scope, who may do what): `factory/review.md` for the agents, and
  `CLAUDE.md` for everyone.

# What the Workshop's agents check in this repository

The Workshop's agents are the same in every repository it serves. This file holds what's specific to this one: the
agents read it, and it's this repository's to edit. Keep each section to what an agent can act on, and leave a section
empty rather than guess.

## Out of scope

- An Article is never deleted: it's Archived, which is reversible (`CONTEXT.md`, "Archived").
- Changes to the release workflow's generated tables in `README.md` and `docs/index.html`, which are never hand-written.

## Security

- Every page and endpoint that changes data requires a signed-in user with `[Authorize]`. Anything only an Admin may do
  (managing Roles and Categories, Archiving or Unarchiving an Article) requires `[Authorize(Roles = "Admin")]` or the
  same check on the server. Assigning or removing a Role (`Features/UserManagement/ManageRoles`) is the Admin's alone,
  and its handler checks that again, not only the page. An Author changes only their own Articles: the handler checks
  the Author, not the page. `<AuthorizeView>` alone, or a hidden button, isn't a boundary.
- The cookie scheme is the default for every request: a change to `DefaultScheme`, a fallback or default policy, or an
  `[AllowAnonymous]` on a page that shows or changes data is a `critical` finding unless the spec asked for it.
- Auth0 access and refresh tokens, Management API tokens and the MongoDB connection string never reach the browser, the
  logs, exception messages or `localStorage`. No credential or Auth0 setting is committed.
- Queries filter on the server, so a Draft or Archived Article reaches only those allowed to see it. MongoDB filters are
  built from typed values, never from strings a user typed.
- Article content rendered as HTML is sanitized, and an uploaded image's type and size are checked. Redirects after
  sign-in or sign-out go only to local URLs.
- Failures come back as a `Result` with a stable code.
- Escalate any change to sign-in, the Admin Role's checks, or Auth0 token handling.

## Browser

`preview/UI.Preview` is the preview host (`browser.preview` in `factory/config.json`): the app's own `Program` with a
made-up Admin, "Preview Admin", who is the user on every request, with no sign-in step; made-up Users and Roles from a
made-up Auth0 Management API; and fixed, seeded Articles and Categories in an in-memory store. Nothing it shows comes
from a real Auth0 Tenant or MongoDB, whatever the configuration or user-secrets hold. It starts only on a loopback
`ASPNETCORE_URLS` and refuses any other. `shoot.cs` runs it for the UI reviewer's screenshots and `/workshop` for the
UX reviewer. Intake still doesn't flag the `ui` Surface; a change to a `uiPaths` file adds both reviewers.

The made-up Admin and every fake live only under `preview/`. A sign-in path added to `src/Web` for them, or a reference
from the app or the AppHost to the preview host, is a `critical` finding.

## Styling

`.github/instructions/blazor.instructions.md`.

## Words

Article, Published, Draft, Archived, ArticleImage and Release, from `CONTEXT.md`. Say Archive, never delete or remove,
for an Article.

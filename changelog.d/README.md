# Changelog fragments

Every pull request adds its [CHANGELOG.md](../CHANGELOG.md) lines here, as a file of their own, instead of editing
`CHANGELOG.md`. Pull requests running side by side then never conflict over the changelog.

- **One file per pull request,** named `<slug>.<section>.md`: a short lowercase slug (`a-z`, `0-9`, `-`) and the
  section the lines go under. A pull request with lines for two sections adds two files with the same slug.
- **Sections:** `added`, `changed`, `deprecated`, `removed`, `fixed`, `security`, and `repository` for changes that
  touch only tests, CI, samples or the dev host (it goes under `### Repository`, at the end).
- **The file holds the lines exactly as they'll appear in `CHANGELOG.md`:** list items starting `-   `, written for
  someone using the package. No headings; the file name picks the section.

```markdown
<!-- changelog.d/session-errors.fixed.md -->
-   **No more session errors in Interactive Server.** Sessions don't touch `HttpContext` now.
```

CI runs `dotnet run eng/changelog.cs -- check` on every pull request. It fails unless the branch adds at least one
valid fragment, and fails if the branch edits `CHANGELOG.md` directly. Branches starting `release/` may edit it.

A release branch runs `dotnet run eng/changelog.cs -- assemble`, which adds every fragment under its heading in
`## [Unreleased]`, in file name order, and deletes the fragments.

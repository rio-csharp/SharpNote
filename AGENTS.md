Don't write comments unless they're genuinely necessary.
Format C# code with CSharpier (`.csharpierrc.json`, `printWidth: 140`); keep parameter lists on one line unless they exceed that width.
`appsettings.json` is a template: it must list every configuration key, with environment-specific values left empty so startup validation rejects an unconfigured environment.
If the requirement is ambiguous, or more than one reasonable approach exists, ask me before proceeding rather than picking one on my own.
Keep commits small and atomic: one logical change per commit, with the build and tests passing on every commit. Use Conventional Commits (`feat:`, `fix:`, `refactor:`, `chore:`, `docs:`).
Never commit or push unless I explicitly ask.
Never push directly to `main`; code must first be deployed successfully on `develop` (test environment) and then merged into `main` via a pull request.
Before staging C# changes, run `dotnet format style server/SharpNote.slnx --diagnostics IDE0005 --severity hidden` to remove unused `using` directives and `csharpier format server`.
Frontend API DTOs must be generated via `pnpm api:types` into `clients/web/src/core/api/` and imported from `@core/api`; never hand-write API request/response interfaces. Regenerate them whenever Host controllers or API contracts change.
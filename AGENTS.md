Don't write comments unless they're genuinely necessary.
Prefer keeping a method's parameter list on one line; wrap it only when the line would otherwise be too long.
`appsettings.json` is a template: it must list every configuration key, with environment-specific values left empty so startup validation rejects an unconfigured environment.
If the requirement is ambiguous, or more than one reasonable approach exists, ask me before proceeding rather than picking one on my own.
Keep commits small and atomic: one logical change per commit, with the build and tests passing on every commit. Use Conventional Commits (`feat:`, `fix:`, `refactor:`, `chore:`, `docs:`).
Never commit or push unless I explicitly ask.
Before staging C# changes, run `dotnet format style server/SharpNote.slnx --diagnostics IDE0005 --severity hidden` to remove unused `using` directives.
# SharpNote web client

React 19 + Vite SPA for SharpNote. Talks to `server/src/SharpNote.Host` over `/api`.

## Running

The backend runs on `http://localhost:5080`, the port `server/src/SharpNote.Host/Properties/launchSettings.json`
declares for `dotnet run`; `vite.config.ts` and `openapi-ts.config.cjs` both point there.

The published build in `output/` is a different case: nothing in it sets a URL, so Kestrel falls back
to its framework default of `http://localhost:5000`. To work against the published build without
editing the committed config, give it the same port it is documented under:
`dotnet output/SharpNote.Host.dll --urls http://localhost:5080`.

Without a backend on 5080 the app still loads, but every request fails with "Cannot reach the server".

```bash
pnpm install
pnpm start      # http://localhost:4200
```

From the repository root, start the local PostgreSQL container, set the backend connection string,
and apply the migrations before starting the backend. For example, in PowerShell with `dotnet-ef` installed:

```powershell
docker compose up -d --wait
$env:ConnectionStrings__SharpNote = 'Host=127.0.0.1;Port=5432;Database=sharpnote;Username=sharpnote;Password=sharpnote_dev_password'
dotnet ef database update --project server/src/SharpNote.Infrastructure --startup-project server/src/SharpNote.Host -- --environment Development
```

The connection string above is for the local Compose database only. For other PostgreSQL deployments,
use the environment's connection string and ensure `pg_trgm` is available and either already installed
in the target database or installable by the migration role. These migrations do not import SQL Server data.
The backend does not apply migrations at startup. Apply them before routing traffic to the backend:
`/health/ready` returns `503` if the database is unreachable, migration history cannot be read, or
migrations are pending. If the application uses a separate database role, grant it read access to
`__EFMigrationsHistory`.
`/health/live` does not check the database.

Before running the backend, configure `Jwt__SigningKey` and `AccessCodeEncryption__Key` as well.
`Auth:RegistrationEnabled` is `false` in the backend `appsettings.json`, so the register page gets
`403 registration_disabled` until you enable it for a local run.

## Production asset cache

Vite embeds two lists in `dist/sw.js`: all files under `/assets/`, and the entry JS with its static
imports and CSS. The worker caches missing entry files before replacing the offline shell. Online
navigation uses the network without overwriting that fallback. Lazy chunks such as the editor and AI
Markdown are cached on demand and may be unavailable offline until first use.

On activation, the worker keeps cached files from the current and previous asset lists. The first
upgrade from an unversioned cache preserves existing files for one release.

## Checks

`pnpm run ci` runs lint, build (`tsc -b --noEmit && vite build`) and tests (`vitest run`) in that order;
all three must pass before a commit.

## Layout

`src/core/` holds what every page needs — the session, the HTTP client, TanStack Query setup,
translations, the theme — and `src/features/` holds one folder per page. The direction only goes
one way, and `eslint.config.js` enforces it: a feature may import core, core may never import a
feature, and features may not import each other. Shared code is promoted to `core/` rather than
reached across.

All three stores persist under `sharpnote.*` keys in `localStorage`: `sharpnote.session` (refresh
token only; access tokens stay in memory), `sharpnote.theme`, and `sharpnote.locale`.

## Constraints the code cannot show you

- **No external assets.** Nothing in `index.html` points at a CDN — no webfont, stylesheet, script or
  Google-hosted icon font. Fonts come from the system stack; anything else ships from `public/` and has
  to be freely licensed. `index.html` loads `/theme-init.js` synchronously before React boots so the
  initial theme applies without a flash and remains compatible with a strict `Content-Security-Policy`.
- **Tailwind is the whole styling layer.** There is no component library: the tokens and the shared
  `.btn` / `.text-input` classes live in `src/tailwind.css`, and pages compose utilities. `src/styles.css`
  loads after it and holds only document-level rules (the page background, the aurora wash, modal
  overscroll containment, reduced motion) — it is unlayered, so anything added there beats a Tailwind
  utility at equal specificity.
- **Colours come from tokens, not literals.** Every surface, ink and brand colour is a
  `light-dark()` pair in `src/tailwind.css`; the theme switch only flips `color-scheme` on `<html>`, so a
  hard-coded colour would ignore the theme. Surfaces are deliberately translucent so the page wash
  reads through them.

## Generated API types

```bash
pnpm api:types   # the backend must be running in Development
```

Reads `http://localhost:5080/openapi/v1.json` (the document is only served in Development) and writes
`src/core/api/`. That folder is generated: never edit it, and re-run the command whenever backend DTOs
change — nothing checks it for you. Lint ignores it, and every import goes through the `@core/api`
barrel so the generated file names never leak into the rest of the app.

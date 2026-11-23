# SharpNote web client

Angular 22 SPA for SharpNote. Talks to `server/src/SharpNote.Host` over `/api`.

## Running

The backend runs on `http://localhost:5080`, the port `server/src/SharpNote.Host/Properties/launchSettings.json`
declares for `dotnet run`; `proxy.conf.json` and `openapi-ts.config.cjs` both point there.

The published build in `output/` is a different case: nothing in it sets a URL, so Kestrel falls back
to its framework default of `http://localhost:5000`. To work against the published build without
editing the committed config, give it the same port it is documented under:
`dotnet output/SharpNote.Host.dll --urls http://localhost:5080`.

Without a backend on 5080 the app still loads, but every request fails with "Cannot reach the server".

```bash
npm install
npm start      # http://localhost:4200
```

- The backend needs the `MSSQLSERVER` Windows service; while it is stopped, database-backed requests
  answer `500`.
- `Auth:RegistrationEnabled` is `false` in the backend `appsettings.json`, so the register page gets
  `403 registration_disabled` until you enable it for a local run.

## Checks

`npm run ci` runs lint, build and tests in that order; all three must pass before a commit. Template
expressions are type-checked by the build only, so green lint is not enough on its own.

## Layout

`src/app/core/` holds what every page needs — the session, the HTTP interceptor, translations, the
theme — and `src/app/features/` holds one folder per page. The direction only goes one way, and
`eslint.config.js` enforces it: a feature may import core, core may never import a feature, and
features may not import each other. Shared code is promoted to `core/` rather than reached across.

All three stores persist under `sharpnote.*` keys in `localStorage`: `sharpnote.session` (tokens, plus
a revision that orders writes between tabs), `sharpnote.theme`, and `sharpnote.locale`.

## Constraints the code cannot show you

- **No external assets.** Nothing in `index.html` points at a CDN — no webfont, stylesheet, script or
  Google-hosted icon font. Fonts come from the system stack; anything else ships from `public/` and has
  to be freely licensed.
- **Tailwind is the whole styling layer.** There is no component library: the tokens and the shared
  `.btn` / `.text-input` classes live in `tailwind.css`, and pages compose utilities. `styles.scss`
  loads after it and holds only document-level rules (the page background, the aurora wash, reduced
  motion) — it is unlayered, so anything added there beats a Tailwind utility at equal specificity.
- **Colours come from tokens, not literals.** Every surface, ink and brand colour is a
  `light-dark()` pair in `tailwind.css`; the theme switch only flips `color-scheme` on `<html>`, so a
  hard-coded colour would ignore the theme. Surfaces are deliberately translucent so the page wash
  reads through them.
- **`best-practices.md` is upstream text**, copied verbatim from
  <https://angular.dev/assets/context/best-practices.md>. Re-fetch it after a major upgrade instead of
  editing it.
- **Upgrades**: `ng update @angular/core @angular/cli`, and never skip a major version.

## Generated API types

```bash
npm run api:types   # the backend must be running in Development
```

Reads `http://localhost:5080/openapi/v1.json` (the document is only served in Development) and writes
`src/app/core/api/`. That folder is generated:
never edit it, and re-run the command whenever backend DTOs change — nothing checks it for you. Lint
ignores it, and every import goes through the `@core/api` barrel so the generated file names never
leak into the rest of the app.

`types.gen.ts` matches the backend as of this last regeneration, including the `ProblemDetails.code`
and `.traceId` extensions documented by `Host/Hosting/OpenApiExtensions.cs`. The matching local
intersection in `core/http/api-problem.ts` predates that regeneration and is now redundant.

## Not doing yet

An Nx workspace (`apps/` + `libs/`) buys nothing with one app and one developer; the path aliases in
`tsconfig.json` and the import rules in `eslint.config.js` keep the tree movable until then. Revisit
when a second entry point, a second developer, ~10 features, or a component shared by three of them
appears.

`src/index.html` sets the theme before Angular boots. A future `Content-Security-Policy` has to allow
that inline script (hash or nonce), otherwise the page paints light and then flips.

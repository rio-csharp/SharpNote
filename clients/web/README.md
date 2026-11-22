# SharpNote web client

Angular 22 SPA for SharpNote. Talks to `server/src/SharpNote.Host` over `/api`.

## Running

The backend must be reachable on `http://localhost:5080` (see `server/src/SharpNote.Host/Properties/launchSettings.json`).
`ng serve` proxies `/api` there through `proxy.conf.json`, so the browser only ever talks to one origin.

```bash
npm install
npm start          # http://localhost:4200
```

## The application code is three files

```
src/main.ts        bootstrapApplication(App) — turns the component into a running app
src/app/app.ts     the root component: one signal, one template, one method
src/app/app.spec.ts one test, run by Vitest
```

Everything else in the repo is configuration:

```
angular.json                    build/serve/test targets
tsconfig.json                   TypeScript settings
eslint.config.js                lint rules (these enforce the conventions below)
src/tailwind.css                @import 'tailwindcss'
src/styles.scss                 Angular Material theme
proxy.conf.json                 /api -> localhost:5080
openapi-ts.config.cjs           API type generation
best-practices.md               Angular's own guide for AI assistants, copied verbatim
```

## Checks

```bash
npm run lint       # ESLint: TypeScript + inline templates + template a11y
npm run build      # production build, templates are type-checked
npm test           # Vitest, single run
npm run ci         # all three, in that order
```

Every one of these must pass before a commit.

## Adding things back

The skeleton is deliberately empty. When the first real feature needs them, add in this order:

- **Providers** (HTTP, router, interceptors): create `src/app/app.config.ts` exporting
  `export const appConfig: ApplicationConfig = { providers: [...] }` and pass it as the second
  argument to `bootstrapApplication`.
- **Routing**: `provideRouter(routes)` plus a `<router-outlet />` in the root template.
- **Feature folders**: one folder per feature under `src/app/features/`, each with its own routes.
  Keep `core/` for things shared across features (token storage, HTTP interceptors).

## Generated API types

```bash
npm run api:types  # requires the backend to be running in Development
```

Reads `http://localhost:5080/openapi/v1.json` and writes `src/app/core/api/`.
That folder is generated output: never edit it by hand, never write DTOs manually elsewhere.

## Toolchain notes

- **No external assets.** The audience is in mainland China, so `googleapis.com`, `gstatic.com` and
  other foreign CDNs are not reachable. `index.html` must not reference an external font, stylesheet or
  script. Fonts come from the system font stack in `src/styles.scss`; if a webfont is ever genuinely
  required, self-host it (add the `@fontsource/*` package, or commit the `.woff2` files to `public/`).
  Only freely licensed fonts may be bundled — Roboto (Apache 2.0), Noto (OFL). System fonts such as
  Microsoft YaHei and PingFang SC may be *referenced* by name but never redistributed as font files.
  The same applies to icons: do not load the Material Symbols font from Google — ship an SVG icon set
  in `public/` and register it with `MatIconRegistry`, or vendor the font locally.
- **Zoneless** change detection is the framework default since v21; there is no `zone.js` in this project.
  State must be a signal for a template to update.
- **Tailwind CSS 4** is loaded from `src/tailwind.css` before `src/styles.scss`. Material's unlayered CSS
  wins over Tailwind's layered utilities, so utilities cannot silently override Material components.
- **`best-practices.md`** is copied verbatim from <https://angular.dev/assets/context/best-practices.md>.
  Re-fetch it after an Angular major upgrade rather than editing it:

  ```bash
  curl -sS https://angular.dev/assets/context/best-practices.md -o best-practices.md
  ```

- Major upgrades: `ng update @angular/core @angular/cli`. Never skip more than one major version.

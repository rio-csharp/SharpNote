import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

export default defineConfig({
  plugins: [
    react(),
    tailwindcss(),
    {
      name: 'sharpnote-service-worker',
      apply: 'build',
      enforce: 'post',
      generateBundle(_, bundle) {
        const assets = Object.keys(bundle)
          .filter((name) => name.startsWith('assets/'))
          .sort()
          .map((name) => '/' + name);
        const entryAssets = new Set<string>();
        function visit(name: string) {
          const chunk = bundle[name];
          if (chunk?.type !== 'chunk' || entryAssets.has('/' + name)) return;
          entryAssets.add('/' + name);
          for (const css of chunk.viteMetadata?.importedCss ?? []) entryAssets.add('/' + css);
          for (const dependency of chunk.imports) visit(dependency);
        }
        for (const output of Object.values(bundle)) {
          if (output.type === 'chunk' && output.isEntry) visit(output.fileName);
        }

        const worker = readFileSync(new URL('./sw.js', import.meta.url), 'utf8');
        this.emitFile({
          type: 'asset',
          fileName: 'sw.js',
          source: [
            `const BUILD_ASSETS = ${JSON.stringify(assets)};`,
            `const ENTRY_ASSETS = ${JSON.stringify([...entryAssets].sort())};`,
            worker,
          ].join('\n'),
        });
      },
    },
  ],
  resolve: {
    alias: {
      '@core': fileURLToPath(new URL('./src/core', import.meta.url)),
      '@features': fileURLToPath(new URL('./src/features', import.meta.url)),
    },
  },
  build: {
    rollupOptions: {
      output: {
        manualChunks(id) {
          const normalized = id.replace(/\\/g, '/');
          if (!normalized.includes('/node_modules/')) {
            return undefined;
          }
          if (
            normalized.includes('/node_modules/react/') ||
            normalized.includes('/node_modules/react-dom/') ||
            normalized.includes('/node_modules/scheduler/') ||
            normalized.includes('/node_modules/react-router/') ||
            normalized.includes('/node_modules/@tanstack/') ||
            normalized.includes('/node_modules/zustand/')
          ) {
            return 'vendor-react';
          }
          return undefined;
        },
      },
    },
  },
  server: {
    port: 4200,
    proxy: {
      '/api': {
        target: 'http://localhost:5080',
        secure: false,
        changeOrigin: false,
      },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test-setup.ts'],
    globals: true,
    css: false,
  },
});

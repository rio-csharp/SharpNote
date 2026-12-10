import { dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import js from '@eslint/js';
import { defineConfig } from 'eslint/config';
import reactHooks from 'eslint-plugin-react-hooks';
import reactRefresh from 'eslint-plugin-react-refresh';
import globals from 'globals';
import tseslint from 'typescript-eslint';

const rootDir = dirname(fileURLToPath(import.meta.url));

export default defineConfig([
  {
    // Generated from the backend OpenAPI document; never linted or edited by hand.
    ignores: ['dist/**', 'src/core/api/**'],
  },
  {
    files: ['**/*.{ts,tsx}'],
    extends: [
      js.configs.recommended,
      tseslint.configs.recommendedTypeChecked,
      tseslint.configs.stylisticTypeChecked,
      reactHooks.configs.flat.recommended,
      reactRefresh.configs.vite,
    ],
    languageOptions: {
      globals: {
        ...globals.browser,
      },
      parserOptions: {
        projectService: true,
        tsconfigRootDir: rootDir,
      },
    },
    rules: {
      '@typescript-eslint/no-explicit-any': 'error',
      '@typescript-eslint/consistent-type-imports': 'error',
      '@typescript-eslint/no-unused-vars': ['error', { argsIgnorePattern: '^_' }],
      // Generated code is one public entry: "@core/api", never "@core/api/types.gen".
      'no-restricted-imports': [
        'error',
        {
          patterns: [
            {
              group: ['@core/api/**', '@core/api/*'],
              message: 'Import from "@core/api"; the generated folder is a single public entry.',
            },
          ],
        },
      ],
    },
  },
  {
    // Dependency direction, enforced instead of merely documented: a feature may import core,
    // but never another feature, and core may never import a feature.
    files: ['src/features/**/*.{ts,tsx}'],
    rules: {
      'no-restricted-imports': [
        'error',
        {
          patterns: [
            {
              group: ['@core/api/**', '@core/api/*'],
              message: 'Import from "@core/api"; the generated folder is a single public entry.',
            },
            {
              group: ['@features/**', '@features/*', '../../**'],
              message:
                'A feature may only import from core, the framework, or its own folder. Promote shared code to core/ instead.',
            },
          ],
        },
      ],
    },
  },
  {
    files: ['src/core/**/*.{ts,tsx}'],
    rules: {
      'no-restricted-imports': [
        'error',
        {
          patterns: [
            {
              group: ['@core/api/**', '@core/api/*'],
              message: 'Import from "@core/api"; the generated folder is a single public entry.',
            },
            {
              group: ['@features/**', '@features/*', '**/features/**'],
              message:
                'core must not depend on a feature: invert the dependency, or move the code into core/.',
            },
          ],
        },
      ],
    },
  },
  {
    // API DTOs must come from "@core/api" (generated via `npm run api:types`).
    files: ['src/core/**/*-api.ts'],
    rules: {
      'no-restricted-syntax': [
        'error',
        {
          selector:
            'TSInterfaceDeclaration[id.name=/(Request|Response|Summary|Detail|Node|Status|Issued|Invitation|Share|Result|Page|List)$/]',
          message:
            'Do not hand-write API DTO interfaces. Run `npm run api:types` and import or narrow the generated type from "@core/api".',
        },
      ],
    },
  },
  {
    files: ['**/*.spec.{ts,tsx}', 'src/test-setup.ts'],
    rules: {
      'react-refresh/only-export-components': 'off',
    },
  },
]);

// @ts-check
const eslint = require('@eslint/js');
const { defineConfig } = require('eslint/config');
const tseslint = require('typescript-eslint');
const angular = require('angular-eslint');

module.exports = defineConfig([
  {
    // Generated from the backend OpenAPI document; never linted or edited by hand.
    ignores: ['src/app/core/api/**'],
  },
  {
    files: ['**/*.ts'],
    extends: [
      eslint.configs.recommended,
      tseslint.configs.recommendedTypeChecked,
      tseslint.configs.stylisticTypeChecked,
      angular.configs.tsRecommended,
    ],
    processor: angular.processInlineTemplates,
    languageOptions: {
      parserOptions: {
        projectService: true,
        tsconfigRootDir: __dirname,
      },
    },
    rules: {
      '@typescript-eslint/no-explicit-any': 'error',
      '@typescript-eslint/consistent-type-imports': 'error',
      '@typescript-eslint/no-unused-vars': ['error', { argsIgnorePattern: '^_' }],
      '@angular-eslint/directive-selector': [
        'error',
        { type: 'attribute', prefix: 'app', style: 'camelCase' },
      ],
      '@angular-eslint/component-selector': [
        'error',
        { type: 'element', prefix: 'app', style: 'kebab-case' },
      ],
      '@angular-eslint/prefer-standalone': 'error',
      '@angular-eslint/prefer-signals': 'error',
      '@angular-eslint/prefer-inject': 'error',
      '@angular-eslint/prefer-host-metadata-property': 'error',
      '@angular-eslint/inject-at-top': 'error',
      '@angular-eslint/use-lifecycle-interface': 'error',
      '@angular-eslint/no-input-prefix': 'error',
      '@angular-eslint/no-output-native': 'error',
      '@angular-eslint/no-empty-lifecycle-method': 'error',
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
    files: ['src/app/features/**/*.ts'],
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
    files: ['src/app/core/**/*.ts'],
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
    files: ['**/*.html'],
    extends: [angular.configs.templateRecommended, angular.configs.templateAccessibility],
    rules: {
      '@angular-eslint/template/prefer-control-flow': 'error',
      '@angular-eslint/template/no-any': 'error',
    },
  },
]);

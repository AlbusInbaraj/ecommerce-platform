// @ts-check
const eslint = require('@eslint/js');
const { defineConfig } = require('eslint/config');
const tseslint = require('typescript-eslint');
const angular = require('angular-eslint');

// Dependency rules from docs/FRONTEND_ARCHITECTURE.md §4.
const noHttpOutsideApi = {
  name: '@angular/common/http',
  importNames: ['HttpClient', 'httpResource'],
  message: 'Only src/app/core/api may perform HTTP calls. Use an API service from core/api.',
};

module.exports = defineConfig([
  {
    files: ['**/*.ts'],
    extends: [
      eslint.configs.recommended,
      tseslint.configs.recommended,
      tseslint.configs.stylistic,
      angular.configs.tsRecommended,
    ],
    processor: angular.processInlineTemplates,
    rules: {
      '@angular-eslint/directive-selector': ['error', { type: 'attribute', prefix: 'app', style: 'camelCase' }],
      '@angular-eslint/component-selector': ['error', { type: 'element', prefix: 'app', style: 'kebab-case' }],
      '@angular-eslint/prefer-on-push-component-change-detection': 'error',
      'no-restricted-imports': ['error', { paths: [noHttpOutsideApi] }],
    },
  },
  {
    // core/api is the HTTP boundary.
    files: ['src/app/core/api/**/*.ts', '**/*.spec.ts'],
    rules: { 'no-restricted-imports': 'off' },
  },
  {
    files: ['src/app/features/storefront/**/*.ts'],
    rules: {
      'no-restricted-imports': ['error', { paths: [noHttpOutsideApi], patterns: [{ group: ['**/features/admin/**', '**/admin/**'], message: 'Storefront must not import from the admin area.' }] }],
    },
  },
  {
    files: ['src/app/features/admin/**/*.ts'],
    rules: {
      'no-restricted-imports': ['error', { paths: [noHttpOutsideApi], patterns: [{ group: ['**/features/storefront/**', '**/storefront/**'], message: 'Admin must not import from the storefront area.' }] }],
    },
  },
  {
    files: ['src/app/shared/**/*.ts'],
    rules: {
      'no-restricted-imports': ['error', { paths: [noHttpOutsideApi], patterns: [{ group: ['**/core/**', '**/features/**'], message: 'shared/ is presentational: it must not depend on core/ or features/.' }] }],
    },
  },
  {
    files: ['**/*.html'],
    extends: [angular.configs.templateRecommended, angular.configs.templateAccessibility],
    rules: {},
  },
]);

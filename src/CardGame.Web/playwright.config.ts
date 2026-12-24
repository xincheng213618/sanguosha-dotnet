import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: './tests',
  testMatch: '**/*.spec.ts',
  workers: 1,
  timeout: 45000,
  outputDir: '../../.artifacts/benchmarks/card-web-playwright',
  use: {
    baseURL: process.env.CARD_WEB_URL || 'http://127.0.0.1:5088',
    viewport: { width: 1440, height: 900 },
    launchOptions: { args: process.platform === 'win32' ? ['--use-angle=d3d11'] : [] },
    screenshot: 'only-on-failure',
  },
})

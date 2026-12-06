/*
 * Configuración de Playwright (T285, principio V). Las pruebas de extremo a extremo corren contra el stack levantado con Aspire
 * (API, Worker y la SPA de Vite) en la dirección de la institución de MPV_E2E_URL_BASE, por ejemplo
 * http://losandes.mpv.localhost:5173. No levanta servidores: si el stack no está arriba, la prueba falla al abrir la página.
 * Las cuentas van solo en variables de entorno (ver e2e/apoyo.ts); sin ellas las pruebas se omiten con el motivo.
 */
import { defineConfig, devices } from '@playwright/test'

export default defineConfig({
  testDir: './e2e',
  // Los expedientes se crean en la misma institución y el personal comparte bandejas: una prueba a la vez.
  fullyParallel: false,
  workers: 1,
  forbidOnly: process.env['CI'] !== undefined,
  retries: 0,
  timeout: 120_000,
  reporter: [['list']],
  use: {
    baseURL: process.env['MPV_E2E_URL_BASE'] ?? 'http://localhost:5173',
    locale: 'es-PE',
    timezoneId: 'America/Lima',
    trace: 'retain-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
})

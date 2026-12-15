/*
 * Configuración de Playwright (T285, principio V). Las pruebas de extremo a extremo corren contra el stack levantado con Aspire
 * (API, Worker y la SPA de Vite) en la dirección de la institución de MPV_E2E_URL_BASE, por ejemplo
 * http://losandes.mpv.localhost:5173. No levanta servidores: si el stack no está arriba, la prueba falla al abrir la página.
 * Las cuentas van solo en variables de entorno (ver e2e/apoyo.ts); sin ellas las pruebas se omiten con el motivo.
 *
 * T300 (FR-331): las variables pueden venir de `web/.env.e2e`, un archivo que git ignora; si no existe, se usan las del entorno. Nunca
 * se imprime su contenido. El informe JSON completo queda en `test-results/` (también ignorado, porque el registro de un fallo puede
 * citar lo que la prueba escribió); la evidencia versionada sale de `npm run e2e:criterio`, que solo conserva identificadores y estados.
 */
import { fileURLToPath } from 'node:url'
import { defineConfig, devices } from '@playwright/test'

try {
  // No pisa una variable que ya esté definida en el entorno.
  process.loadEnvFile(fileURLToPath(new URL('./.env.e2e', import.meta.url)))
} catch (error) {
  if ((error as NodeJS.ErrnoException).code !== 'ENOENT') {
    throw error
  }
}

export default defineConfig({
  testDir: './e2e',
  // Los expedientes se crean en la misma institución y el personal comparte bandejas: una prueba a la vez.
  fullyParallel: false,
  workers: 1,
  forbidOnly: process.env['CI'] !== undefined,
  retries: 0,
  timeout: 120_000,
  reporter: [['list'], ['json', { outputFile: 'test-results/resultados.json' }]],
  use: {
    baseURL: process.env['MPV_E2E_URL_BASE'] ?? 'http://localhost:5173',
    locale: 'es-PE',
    timezoneId: 'America/Lima',
    trace: 'retain-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
})

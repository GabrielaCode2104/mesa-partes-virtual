import { fileURLToPath, URL } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// Dirección de la API que inyecta Aspire al recurso `web` (WithReference(api)).
// Fuera de Aspire se usa la dirección local por defecto.
const direccionDeLaApi = process.env['services__api__http__0'] ?? 'http://localhost:57138'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    // Aspire asigna el puerto con la variable PORT.
    port: Number(process.env['PORT'] ?? 5173),
    strictPort: true,
    // El frontend llama a /api en su mismo origen; en desarrollo Vite lo reenvía a la API.
    proxy: {
      '/api': { target: direccionDeLaApi, changeOrigin: false },
    },
  },
  test: {
    environment: 'jsdom',
    globals: false,
    setupFiles: ['src/pruebas/configuracion.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
  },
})

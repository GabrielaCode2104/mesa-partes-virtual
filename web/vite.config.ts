import { fileURLToPath, URL } from 'node:url'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// Dirección del Worker de desarrollo (T144) que inyecta Aspire al recurso `web` (WithReference(worker)). La SPA llama a la
// API solo a través del Worker, que agrega X-Forwarded-Host y el secreto de origen como en producción.
// Fuera de Aspire se usa la dirección local por defecto del Worker (wrangler.dev.toml).
const direccionDelWorker = process.env['services__worker__http__0'] ?? 'http://127.0.0.1:8787'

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
    // El frontend llama a /api en su mismo origen; en desarrollo Vite lo reenvía al Worker, que lo lleva a la API. Sin
    // `changeOrigin` el anfitrión (por ejemplo losandes.mpv.localhost:5173) llega intacto al Worker.
    proxy: {
      '/api': { target: direccionDelWorker, changeOrigin: false },
    },
  },
  test: {
    environment: 'jsdom',
    globals: false,
    setupFiles: ['src/pruebas/configuracion.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
  },
})

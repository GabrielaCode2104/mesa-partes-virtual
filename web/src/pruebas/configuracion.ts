// Configuración común de las pruebas de componentes (T071): matchers de jest-dom y limpieza del DOM entre pruebas
// (con `globals: false`, Testing Library no registra su limpieza automática).
import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach } from 'vitest'

afterEach(() => {
  cleanup()
})

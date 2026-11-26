/*
 * Diseños de las áreas (T070, RNF-14): celular para el administrado (390 px de ancho en los prototipos) y escritorio para
 * el personal y la plataforma (1280 px). La navegación inferior solo incluye lo que existe en el módulo 1: la pestaña
 * «Trámites» pertenece a un módulo posterior y no se muestra.
 */
import { Outlet } from 'react-router'
import { EncabezadoInstitucional, NavegacionInferior, type ElementoDeNavegacion } from '../componentes'
import { useInstitucion } from '../areas/comun/ContextoDeInstitucion'
import { InstitucionNoDisponible } from '../areas/comun/error/InstitucionNoDisponible'
import { RUTAS } from './areas'

const NAVEGACION_DEL_ADMINISTRADO: readonly ElementoDeNavegacion[] = [
  { etiqueta: 'Casilla', ruta: RUTAS.administrado.casilla },
  { etiqueta: 'Mi cuenta', ruta: RUTAS.administrado.cuenta },
]

/** Raíz de las rutas de una institución: espera su identidad y muestra el error si el subdominio no sirve (FR-005). */
export function RaizDeInstitucion() {
  const institucion = useInstitucion()

  if (institucion.estado === 'cargando') {
    return <p role="status" className="p-4 text-tinta-sepia">Cargando…</p>
  }
  if (institucion.estado === 'error') {
    return <InstitucionNoDisponible error={institucion.error} alReintentar={institucion.reintentar} />
  }
  return <Outlet />
}

/** Diseño de celular del administrado: encabezado institucional, contenido y navegación inferior. */
export function DisenoDeCelular() {
  const institucion = useInstitucion()

  // Adaptable (RNF-14): en el celular ocupa todo el ancho; en una pantalla ancha es una columna centrada de ancho máximo
  // sobre papel viejo, como las variantes de laptop de los prototipos (pantallas 30 y 31).
  return (
    <div className="min-h-dvh bg-papel-viejo">
      <div className="mx-auto flex min-h-dvh w-full max-w-lg flex-col bg-pergamino md:border-x md:border-filete">
        {institucion.estado === 'lista' ? (
          <EncabezadoInstitucional
            nombre={institucion.institucion.nombre}
            logotipoUrl={institucion.institucion.logotipoUrl}
          />
        ) : null}
        <main className="flex-1 p-4 md:p-8">
          <Outlet />
        </main>
        <NavegacionInferior elementos={NAVEGACION_DEL_ADMINISTRADO} />
      </div>
    </div>
  )
}

/** Diseño de escritorio del personal de la institución. */
export function DisenoDeEscritorioDeInstitucion() {
  const institucion = useInstitucion()

  return (
    <div className="flex min-h-dvh flex-col bg-pergamino">
      {institucion.estado === 'lista' ? (
        <EncabezadoInstitucional
          nombre={institucion.institucion.nombre}
          logotipoUrl={institucion.institucion.logotipoUrl}
        />
      ) : null}
      <main className="mx-auto w-full max-w-6xl flex-1 p-6">
        <Outlet />
      </main>
    </div>
  )
}

/** Diseño de escritorio de la plataforma (superadministradores); no carga ninguna institución. */
export function DisenoDeEscritorioDePlataforma() {
  return (
    <div className="flex min-h-dvh flex-col bg-pergamino">
      <header className="border-b-4 border-lacre bg-pergamino px-4 py-3">
        <p className="font-titulo text-lg font-bold text-tinta-sepia">Mesa de Partes Virtual · Plataforma</p>
      </header>
      <main className="mx-auto w-full max-w-6xl flex-1 p-6">
        <Outlet />
      </main>
    </div>
  )
}

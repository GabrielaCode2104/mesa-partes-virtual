/*
 * Diseños de las áreas (T070, RNF-14): celular para el administrado (390 px de ancho en los prototipos) y escritorio para
 * el personal y la plataforma (1280 px). La navegación inferior solo incluye lo que existe en el módulo 1: la pestaña
 * «Trámites» pertenece a un módulo posterior y no se muestra.
 */
import { Outlet } from 'react-router'
import { EncabezadoInstitucional, NavegacionInferior, type ElementoDeNavegacion } from '../componentes'
import { useInstitucion } from '../areas/comun/ContextoDeInstitucion'
import { BotonDeCerrarSesion } from '../areas/comun/acceso/BotonDeCerrarSesion'
import { InstitucionNoDisponible } from '../areas/comun/error/InstitucionNoDisponible'
import { enlaceDisponible, RUTAS } from './areas'

/**
 * Pestañas del administrado (la de «Trámites» es de un módulo posterior). La navegación inferior se muestra solo cuando existen
 * todas: una navegación con una sola pestaña no sirve y llevaría a pantallas que todavía no están (T070, T098).
 */
const NAVEGACION_DEL_ADMINISTRADO: readonly ElementoDeNavegacion[] = [
  { etiqueta: 'Casilla', ruta: RUTAS.administrado.casilla },
  { etiqueta: 'Mi cuenta', ruta: RUTAS.administrado.cuenta },
]
const HAY_NAVEGACION = NAVEGACION_DEL_ADMINISTRADO.every((elemento) => enlaceDisponible(elemento.ruta))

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

/**
 * Columna adaptable del administrado (RNF-14): en el celular ocupa todo el ancho; en una pantalla ancha es una columna
 * centrada de ancho máximo sobre papel viejo, como las variantes de laptop de los prototipos (pantallas 30 y 31).
 */
function ColumnaDelAdministrado({ conSesion }: { conSesion: boolean }) {
  const institucion = useInstitucion()

  return (
    <div className="min-h-dvh bg-papel-viejo">
      <div className="mx-auto flex min-h-dvh w-full max-w-lg flex-col bg-pergamino md:border-x md:border-filete">
        {institucion.estado === 'lista' ? (
          <EncabezadoInstitucional
            nombre={institucion.institucion.nombre}
            logotipoUrl={institucion.institucion.logotipoUrl}
            {...(conSesion ? { acciones: <BotonDeCerrarSesion compacto /> } : {})}
          />
        ) : null}
        <main className="flex-1 p-4 md:p-8">
          <Outlet />
        </main>
        {conSesion && HAY_NAVEGACION ? <NavegacionInferior elementos={NAVEGACION_DEL_ADMINISTRADO} /> : null}
      </div>
    </div>
  )
}

/** Diseño del administrado con sesión (casilla y cuenta): encabezado institucional, contenido y navegación inferior. */
export function DisenoDeCelular() {
  return <ColumnaDelAdministrado conSesion />
}

/**
 * Diseño de las pantallas de acceso (portada, inicio de sesión, segundo factor e invitación): sin navegación inferior,
 * porque la persona todavía no tiene sesión, como en los prototipos 5, 6 y 9.
 */
export function DisenoDeAcceso() {
  return <ColumnaDelAdministrado conSesion={false} />
}

/** Diseño de escritorio del personal de la institución (con sesión): su encabezado lleva «Cerrar sesión» (T146, FR-018, pantallas 7 y 23 a 29). */
export function DisenoDeEscritorioDeInstitucion() {
  const institucion = useInstitucion()

  return (
    <div className="flex min-h-dvh flex-col bg-pergamino">
      {institucion.estado === 'lista' ? (
        <EncabezadoInstitucional
          nombre={institucion.institucion.nombre}
          logotipoUrl={institucion.institucion.logotipoUrl}
          acciones={<BotonDeCerrarSesion compacto />}
        />
      ) : null}
      <main className="mx-auto w-full max-w-7xl flex-1 p-6">
        <Outlet />
      </main>
    </div>
  )
}

/**
 * Diseño de escritorio de la plataforma (superadministradores); no carga ninguna institución. El encabezado muestra la
 * dirección de la plataforma y, con sesión (`conSesion`), el botón «Cerrar sesión» (T146, FR-018); las pantallas de acceso
 * (ingresar, segundo factor e invitación) no lo ofrecen porque todavía no hay sesión.
 */
export function DisenoDeEscritorioDePlataforma({ conSesion = false }: { conSesion?: boolean }) {
  return (
    <div className="flex min-h-dvh flex-col bg-pergamino">
      <header className="flex flex-wrap items-center gap-x-4 gap-y-2 border-b-4 border-lacre bg-pergamino px-4 py-3">
        <p className="min-w-56 flex-1 font-titulo text-lg font-bold text-tinta-sepia">Mesa de Partes Virtual · Plataforma</p>
        <p className="text-sm text-tinta-suave">{window.location.hostname}</p>
        {conSesion ? <BotonDeCerrarSesion /> : null}
      </header>
      <main className="mx-auto w-full max-w-6xl flex-1 p-6">
        <Outlet />
      </main>
    </div>
  )
}

/*
 * Diseños de las áreas (T070, RNF-14): celular para el administrado (390 px de ancho en los prototipos) y escritorio para
 * el personal y la plataforma (1280 px). La navegación inferior del administrado tiene Casilla, Trámites y Mi cuenta (T365).
 */
import type { ReactNode } from 'react'
import { Link, Outlet, useLocation } from 'react-router'
import type { clienteDeApi } from '../api/cliente'
import { EncabezadoInstitucional, EnlaceDeRegreso, NavegacionInferior, type ElementoDeNavegacion } from '../componentes'
import { useEsEscritorio } from '../componentes/useEsEscritorio'
import { useInstitucion } from '../areas/comun/ContextoDeInstitucion'
import { BotonDeCerrarSesion } from '../areas/comun/acceso/BotonDeCerrarSesion'
import { InstitucionNoDisponible } from '../areas/comun/error/InstitucionNoDisponible'
import { DisenoDeAdministracion } from '../areas/institucion/DisenoDeAdministracion'
import { ErrorDeCarga, SinSesion } from '../areas/institucion/comunes'
import { useCuentaDelPersonal } from '../areas/institucion/GuardiaDelPanel'
import { DisenoDelPersonal } from '../areas/personal/DisenoDelPersonal'
import { enlaceDisponible, RUTAS } from './areas'

/**
 * Pestañas del administrado: Casilla, Trámites y Mi cuenta (T365, FR-279). Trámites queda marcada también dentro de un trámite
 * (detalle y presentación). La navegación inferior se muestra solo cuando existen todas las pantallas (T070, T098) y la cuenta
 * tiene una casilla activa (T176).
 */
const NAVEGACION_DEL_ADMINISTRADO: readonly ElementoDeNavegacion[] = [
  { etiqueta: 'Casilla', ruta: RUTAS.administrado.casilla },
  { etiqueta: 'Trámites', ruta: RUTAS.administrado.tramites, incluyeSubrutas: true },
  { etiqueta: 'Mi cuenta', ruta: RUTAS.administrado.cuenta },
]
const HAY_NAVEGACION = NAVEGACION_DEL_ADMINISTRADO.every((elemento) => enlaceDisponible(elemento.ruta))

interface PropiedadesConCliente {
  cliente?: typeof clienteDeApi
}

/**
 * Navegación del administrado: solo si su cuenta tiene una casilla activa (T176). En el celular es la barra inferior y en el
 * escritorio (T382, RNF-30) la misma navegación va en el encabezado.
 */
function NavegacionConCasilla({ cliente, enEncabezado = false }: PropiedadesConCliente & { enEncabezado?: boolean }) {
  const cuenta = useCuentaDelPersonal(cliente)
  return HAY_NAVEGACION && cuenta.data?.tieneCasilla === true ? (
    <NavegacionInferior elementos={NAVEGACION_DEL_ADMINISTRADO} enEncabezado={enEncabezado} />
  ) : null
}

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
function ColumnaDelAdministrado({
  conSesion,
  conNavegacion = conSesion,
  cliente,
}: { conSesion: boolean; conNavegacion?: boolean } & PropiedadesConCliente) {
  const institucion = useInstitucion()
  const esEscritorio = useEsEscritorio()
  const propiedadesDelCliente = cliente === undefined ? {} : { cliente }

  // RNF-30: desde 1024 px el encabezado ocupa todo el ancho y lleva la navegación (no hay barra inferior), y el contenido va
  // centrado dentro de un ancho máximo de 72 rem (max-w-6xl).
  return (
    <div className="min-h-dvh bg-papel-viejo lg:bg-fondo-escritorio">
      <div className="mx-auto flex min-h-dvh w-full max-w-lg flex-col bg-pergamino md:border-x md:border-filete lg:max-w-none lg:border-x-0 lg:bg-transparent">
        {institucion.estado === 'lista' ? (
          <EncabezadoInstitucional
            nombre={institucion.institucion.nombre}
            logotipoUrl={institucion.institucion.logotipoUrl}
            {...(conSesion ? { acciones: <BotonDeCerrarSesion compacto /> } : {})}
            {...(esEscritorio && conNavegacion ? { navegacion: <NavegacionConCasilla enEncabezado {...propiedadesDelCliente} /> } : {})}
          />
        ) : null}
        <main className="flex-1 p-4 md:p-8 lg:mx-auto lg:w-full lg:max-w-6xl">
          <Outlet />
        </main>
        {conNavegacion && !esEscritorio ? <NavegacionConCasilla {...propiedadesDelCliente} /> : null}
      </div>
    </div>
  )
}

/** Diseño del administrado con sesión (casilla y cuenta): encabezado institucional, contenido y navegación inferior. */
export function DisenoDeCelular({ cliente }: PropiedadesConCliente) {
  return <ColumnaDelAdministrado conSesion {...(cliente === undefined ? {} : { cliente })} />
}

/**
 * Diseño de las pantallas de acceso (portada, inicio de sesión, segundo factor e invitación): sin navegación inferior,
 * porque la persona todavía no tiene sesión, como en los prototipos 5, 6 y 9.
 */
export function DisenoDeAcceso() {
  return <ColumnaDelAdministrado conSesion={false} />
}

/**
 * Diseño del catálogo público (pantallas 37 y 38, T365): sin sesión es como el de acceso. Si quien lo abre tiene sesión con
 * casilla, lleva la navegación inferior con «Trámites» marcada, así puede volver a su casilla.
 */
export function DisenoDelCatalogo({ cliente }: PropiedadesConCliente) {
  return <ColumnaDelAdministrado conSesion={false} conNavegacion {...(cliente === undefined ? {} : { cliente })} />
}

/** Diseño de escritorio del personal de la institución (con sesión): su encabezado lleva «Cerrar sesión» (T146, FR-018, pantallas 7 y 23 a 29). */
export function DisenoDeEscritorioDeInstitucion({ children }: { children?: ReactNode }) {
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
      <main className="mx-auto w-full max-w-7xl flex-1 p-6">{children ?? <Outlet />}</main>
    </div>
  )
}

/**
 * Diseño de Mi cuenta según el rol de la sesión (T176, escenario 20; pantallas 7, 11, 21 y 35): la cuenta se ve con el mismo
 * diseño que el inicio de la persona y sin cambiar de formato de golpe. Mientras se conoce el rol solo se muestra «Cargando…»,
 * sin dibujar ningún diseño que después haya que cambiar.
 *  - administrador de la institución: panel de escritorio con «Mi cuenta» marcada en el menú lateral;
 *  - mesa de partes, responsable de área y director: escritorio con el menú del personal y «Mi cuenta» marcada (T291);
 *  - administrado: columna de celular con sus pestañas.
 */
export function DisenoDeMiCuenta({ cliente }: PropiedadesConCliente) {
  const cuenta = useCuentaDelPersonal(cliente)

  if (cuenta.isError) {
    return (
      <>
        <SinSesion error={cuenta.error} />
        <ErrorDeCarga error={cuenta.error} alReintentar={() => void cuenta.refetch()} />
      </>
    )
  }
  if (cuenta.isPending) {
    return (
      <p role="status" aria-busy="true" className="p-4 text-tinta-sepia">
        Cargando…
      </p>
    )
  }

  const roles = cuenta.data.roles
  if (roles.includes('administrador_institucion')) {
    return (
      <DisenoDeEscritorioDeInstitucion>
        <DisenoDeAdministracion />
      </DisenoDeEscritorioDeInstitucion>
    )
  }
  if (roles.some((rol) => ['mesa_partes', 'responsable_area', 'director'].includes(rol))) {
    return (
      <DisenoDeEscritorioDeInstitucion>
        <DisenoDelPersonal />
      </DisenoDeEscritorioDeInstitucion>
    )
  }
  return <DisenoDeCelular {...(cliente === undefined ? {} : { cliente })} />
}

/**
 * Diseño de escritorio de la plataforma (superadministradores); no carga ninguna institución. El encabezado muestra la
 * dirección de la plataforma y, con sesión (`conSesion`), el botón «Cerrar sesión» (T146, FR-018); las pantallas de acceso
 * (ingresar, segundo factor e invitación) no lo ofrecen porque todavía no hay sesión.
 */
export function DisenoDeEscritorioDePlataforma({ conSesion = false }: { conSesion?: boolean }) {
  const { pathname } = useLocation()
  const titulo = 'Mesa de Partes Virtual · Plataforma'
  return (
    <div className="flex min-h-dvh flex-col bg-pergamino">
      <header className="flex flex-wrap items-center gap-x-4 gap-y-2 border-b-4 border-lacre bg-pergamino px-4 py-3">
        {/* T521 (FR-335): con sesión, el título lleva al panel. */}
        <p className="min-w-56 flex-1 font-titulo text-lg font-bold text-tinta-sepia">
          {conSesion ? (
            <Link to={RUTAS.plataforma.inicio} className="no-underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia">
              {titulo}
            </Link>
          ) : (
            titulo
          )}
        </p>
        <p className="text-sm text-tinta-suave">{window.location.hostname}</p>
        {conSesion ? (
          <Link
            to={RUTAS.plataforma.cuenta}
            className="inline-flex min-h-11 items-center text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
          >
            Mi cuenta
          </Link>
        ) : null}
        {conSesion ? <BotonDeCerrarSesion /> : null}
      </header>
      <main className="mx-auto w-full max-w-6xl flex-1 p-6">
        {conSesion && pathname !== RUTAS.plataforma.inicio ? <EnlaceDeRegreso a={RUTAS.plataforma.inicio}>Volver al panel</EnlaceDeRegreso> : null}
        <Outlet />
      </main>
    </div>
  )
}

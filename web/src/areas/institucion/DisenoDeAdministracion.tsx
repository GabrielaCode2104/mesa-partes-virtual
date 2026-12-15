/*
 * Diseño del panel de administración de la institución (T126; pantallas 7 y 23 a 29). Navegación lateral de secciones junto al
 * contenido; en un celular (390 px) la navegación pasa arriba y el contenido ocupa todo el ancho (RNF-14). El encabezado con el
 * nombre de la institución y «Cerrar sesión» lo pone `DisenoDeEscritorioDeInstitucion`, que contiene este diseño (RNF-17).
 */
import { Link, Outlet, useLocation } from 'react-router'
import { cn, EnlaceDeRegreso } from '../../componentes'
import { RUTAS } from '../../rutas/areas'

export interface SeccionDeAdministracion {
  etiqueta: string
  ruta: string
  /** Rutas que cuelgan de la sección y la mantienen marcada (por ejemplo, invitar personal cuelga de Personal). */
  incluye?: readonly string[]
  /** Prefijo de rutas con identificador (por ejemplo, editar un trámite cuelga de Trámites). */
  prefijo?: string
}

export const SECCIONES_DE_ADMINISTRACION: readonly SeccionDeAdministracion[] = [
  { etiqueta: 'Personal', ruta: RUTAS.institucion.inicio, incluye: [RUTAS.institucion.invitarPersonal, RUTAS.institucion.administrados] },
  { etiqueta: 'Áreas', ruta: RUTAS.institucion.areas },
  { etiqueta: 'Horario de atención', ruta: RUTAS.institucion.horario },
  { etiqueta: 'Días inhábiles', ruta: RUTAS.institucion.diasInhabiles },
  // T233: el rótulo (TUPA o Tarifario) lo muestra el título de la pantalla; el menú usa el nombre común.
  { etiqueta: 'Trámites', ruta: RUTAS.institucion.tramites, prefijo: `${RUTAS.institucion.tramites}/` },
  // T274: pantalla 51, credenciales de Mercado Pago.
  { etiqueta: 'Pagos en línea', ruta: RUTAS.institucion.pagos },
  { etiqueta: 'Auditoría', ruta: RUTAS.institucion.auditoria },
  // T176: el administrador también llega a su cuenta desde el panel (pantallas 7 y 11, versión 30).
  { etiqueta: 'Mi cuenta', ruta: RUTAS.administrado.cuenta },
]

export function DisenoDeAdministracion() {
  const { pathname } = useLocation()

  return (
    <div className="flex flex-wrap gap-x-7 gap-y-4">
      <nav aria-label="Secciones de administración" className="flex flex-[1_1_12rem] flex-row flex-wrap gap-1 md:flex-col md:flex-nowrap">
        {SECCIONES_DE_ADMINISTRACION.map((seccion) => {
          const actual =
            pathname === seccion.ruta ||
            (seccion.incluye?.includes(pathname) ?? false) ||
            (seccion.prefijo !== undefined && pathname.startsWith(seccion.prefijo))
          return (
            <Link
              key={seccion.ruta}
              to={seccion.ruta}
              aria-current={actual ? 'page' : undefined}
              className={cn(
                'min-h-11 rounded-control px-3 py-2.5 text-base text-tinta-sepia no-underline hover:bg-papel-viejo',
                'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia',
                actual && 'bg-papel-viejo font-semibold',
              )}
            >
              {seccion.etiqueta}
            </Link>
          )
        })}
      </nav>
      <div className="min-w-0 flex-[999_1_34rem]">
        {/* T521 (FR-335): toda pantalla secundaria tiene salida al panel, que abre en Personal. */}
        {pathname === RUTAS.institucion.inicio ? null : <EnlaceDeRegreso a={RUTAS.institucion.inicio}>Volver al panel</EnlaceDeRegreso>}
        <Outlet />
      </div>
    </div>
  )
}

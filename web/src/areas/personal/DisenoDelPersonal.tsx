/*
 * Diseño del área del personal de gestión (T291; pantallas 52 a 57). Menú de secciones junto al contenido, con Bandeja y Mi cuenta;
 * en un celular el menú pasa arriba (RNF-14). El encabezado con el nombre de la institución y «Cerrar sesión» lo pone
 * `DisenoDeEscritorioDeInstitucion`, que contiene este diseño.
 */
import { Link, Outlet, useLocation } from 'react-router'
import { cn, EnlaceDeRegreso } from '../../componentes'
import { RUTAS } from '../../rutas/areas'

interface SeccionDelPersonal {
  etiqueta: string
  ruta: string
  /** Prefijo de rutas con identificador que mantienen marcada la sección (los expedientes cuelgan de la bandeja). */
  prefijo?: string
}

const SECCIONES_DEL_PERSONAL: readonly SeccionDelPersonal[] = [
  { etiqueta: 'Bandeja', ruta: RUTAS.institucion.bandeja, prefijo: `${RUTAS.institucion.expedientes}/` },
  { etiqueta: 'Mi cuenta', ruta: RUTAS.administrado.cuenta },
]

export function DisenoDelPersonal() {
  const { pathname } = useLocation()

  return (
    <div className="flex flex-wrap gap-x-7 gap-y-4">
      <nav aria-label="Secciones del personal" className="flex flex-[1_1_12rem] flex-row flex-wrap gap-1 md:flex-col md:flex-nowrap">
        {SECCIONES_DEL_PERSONAL.map((seccion) => {
          const actual = pathname === seccion.ruta || (seccion.prefijo !== undefined && pathname.startsWith(seccion.prefijo))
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
        {/* T521 (FR-335): toda pantalla secundaria tiene salida a la bandeja. */}
        {pathname === RUTAS.institucion.bandeja ? null : <EnlaceDeRegreso a={RUTAS.institucion.bandeja}>Volver a la bandeja</EnlaceDeRegreso>}
        <Outlet />
      </div>
    </div>
  )
}

/*
 * Piezas comunes de las pantallas del panel de administración (T126): redirección sin sesión, error de carga con «Reintentar»,
 * etiquetas en español de los roles, los estados y las acciones de auditoría, y el sello de estado en texto (nunca solo color).
 */
import { useId, type ComponentProps } from 'react'
import { Navigate } from 'react-router'
import { ErrorDeApi, mensajeParaCodigo } from '../../api/errores'
import type { components } from '../../api/esquema'
import { Aviso, Boton, cn } from '../../componentes'
import { RUTAS } from '../../rutas/areas'

type Rol = components['schemas']['Rol']

export const ROLES: Readonly<Record<Rol, string>> = {
  administrado: 'Administrado',
  mesa_partes: 'Mesa de partes',
  responsable_area: 'Responsable de área',
  director: 'Director',
  administrador_institucion: 'Administrador de la institución',
  superadministrador: 'Superadministrador',
}

/** Acciones de auditoría que el panel conoce, con su texto en español (las demás se muestran con su código). */
export const ACCIONES_DE_AUDITORIA: readonly { codigo: string; etiqueta: string }[] = [
  { codigo: 'sesion.iniciada', etiqueta: 'Inicio de sesión' },
  { codigo: 'sesion.fallida', etiqueta: 'Inicio de sesión fallido' },
  { codigo: 'sesion.cerrada', etiqueta: 'Cierre de sesión' },
  { codigo: 'personal.alta', etiqueta: 'Alta de personal' },
  { codigo: 'personal.modificado', etiqueta: 'Modificación de personal' },
  { codigo: 'personal.baja', etiqueta: 'Baja de personal' },
  { codigo: 'personal.invitacion_activada', etiqueta: 'Activación de invitación' },
  { codigo: 'personal.invitacion_rechazada', etiqueta: 'Rechazo de invitación' },
  { codigo: 'segundo_factor.activado', etiqueta: 'Activación del segundo factor' },
  { codigo: 'segundo_factor.desactivado', etiqueta: 'Desactivación del segundo factor' },
  { codigo: 'segundo_factor.restablecido_por_administrador', etiqueta: 'Restablecimiento del segundo factor' },
  { codigo: 'administrado.busqueda_para_restablecimiento', etiqueta: 'Búsqueda de un administrado por DNI' },
  { codigo: 'area.creada', etiqueta: 'Creación de área' },
  { codigo: 'area.editada', etiqueta: 'Edición de área' },
  { codigo: 'area.desactivada', etiqueta: 'Desactivación de área' },
  { codigo: 'horario.actualizado', etiqueta: 'Cambio del horario de atención' },
  { codigo: 'dia_inhabil.creado', etiqueta: 'Registro de día inhábil' },
  { codigo: 'dia_inhabil.editado', etiqueta: 'Edición de día inhábil' },
  { codigo: 'dia_inhabil.eliminado', etiqueta: 'Eliminación de día inhábil' },
]

/** Redirige a iniciar sesión si la API informa que no hay sesión. */
export function SinSesion({ error }: { error: unknown }) {
  return error instanceof ErrorDeApi && error.codigo === 'no_autenticado' ? <Navigate to={RUTAS.administrado.ingresar} replace /> : null
}

/** Error de carga con lo que ocurrió y cómo seguir (RNF-16). */
export function ErrorDeCarga({ error, alReintentar }: { error: unknown; alReintentar: () => void }) {
  return (
    <Aviso tono="error">
      <p>{error instanceof ErrorDeApi ? error.message : mensajeParaCodigo(undefined)}</p>
      <Boton variante="secundario" className="mt-3" onClick={alReintentar}>
        Reintentar
      </Boton>
    </Aviso>
  )
}

/** Mensaje de un error de la API, o el genérico si no lo es. */
export function mensajeDe(error: unknown): string {
  return error instanceof ErrorDeApi ? error.message : mensajeParaCodigo(undefined)
}

/** Título de pantalla con su descripción breve. */
export function CabeceraDeSeccion({ titulo, descripcion }: { titulo: string; descripcion: string }) {
  return (
    <div>
      <h1 className="font-titulo text-2xl leading-snug">{titulo}</h1>
      <p className="mt-1.5 max-w-prose text-base text-tinta-suave">{descripcion}</p>
    </div>
  )
}

/** Casilla de confirmación explícita de las acciones sensibles. */
export function CasillaDeConfirmacion({
  marcada,
  alCambiar,
  children,
}: {
  marcada: boolean
  alCambiar: (valor: boolean) => void
  children: string
}) {
  return (
    <label className="flex items-start gap-3 text-base leading-relaxed">
      <input
        type="checkbox"
        checked={marcada}
        onChange={(evento) => alCambiar(evento.target.checked)}
        className="mt-0.5 size-6 shrink-0 accent-lacre focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
      />
      <span>{children}</span>
    </label>
  )
}

/** Lista desplegable con su etiqueta asociada (RNF-14), con el mismo aspecto que los campos de texto. */
export function CampoDeSeleccion({ etiqueta, className, children, ...resto }: { etiqueta: string } & Omit<ComponentProps<'select'>, 'id'>) {
  const id = useId()
  return (
    <div className="flex flex-col gap-1.5">
      <label htmlFor={id} className="font-texto text-base font-semibold text-tinta-sepia">
        {etiqueta}
      </label>
      <select
        {...resto}
        id={id}
        className={cn(
          'min-h-11 rounded-control border-2 border-borde-campo bg-papel-claro px-3 py-2 font-texto text-campo text-tinta-sepia',
          'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia',
          className,
        )}
      >
        {children}
      </select>
    </div>
  )
}

/** Clases de una tabla del panel: se desplaza dentro de su caja en un celular. */
export const CAJA_DE_TABLA = 'overflow-x-auto rounded-tarjeta border border-filete bg-papel-claro'
export const CELDA_DE_ENCABEZADO = 'border-b border-dorado px-3 py-2.5 text-left text-xs font-semibold tracking-[0.1em] text-tinta-tenue'
export const CELDA = 'border-b border-filete px-3 py-3 align-top text-base'

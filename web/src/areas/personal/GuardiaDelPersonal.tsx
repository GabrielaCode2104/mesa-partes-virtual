/*
 * Guardia del área del personal (T291). La API ya niega con 403 la bandeja y los expedientes a quien no es de mesa de partes,
 * responsable de área o director; esta guardia hace que la interfaz tampoco los ofrezca. El administrador de la institución vuelve
 * a su panel, el administrado a su casilla y sin sesión se lleva a iniciar sesión.
 */
import { Navigate, Outlet } from 'react-router'
import type { clienteDeApi } from '../../api/cliente'
import { RUTAS } from '../../rutas/areas'
import { ErrorDeCarga, SinSesion } from '../institucion/comunes'
import { useCuentaDelPersonal } from '../institucion/GuardiaDelPanel'

/** Roles que atienden expedientes: son los únicos con bandeja. */
export const ROLES_DE_GESTION = ['mesa_partes', 'responsable_area', 'director'] as const

export interface PropiedadesDeLaGuardiaDelPersonal {
  cliente?: typeof clienteDeApi
}

export function GuardiaDelPersonal({ cliente }: PropiedadesDeLaGuardiaDelPersonal) {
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
      <p role="status" aria-busy="true" className="py-6 text-base">
        Cargando…
      </p>
    )
  }

  const roles = cuenta.data.roles
  if (roles.some((rol) => (ROLES_DE_GESTION as readonly string[]).includes(rol))) {
    return <Outlet />
  }
  return <Navigate to={roles.includes('administrador_institucion') ? RUTAS.institucion.inicio : RUTAS.administrado.casilla} replace />
}

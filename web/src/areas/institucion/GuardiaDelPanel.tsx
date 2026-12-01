/*
 * Guardia del panel de administración (T169, escenarios 6 y 16). La API ya niega con 403 las rutas del administrador a quien no lo
 * es; esta guardia hace que la interfaz tampoco las ofrezca: solo el administrador de la institución ve las secciones del panel y
 * el resto del personal vuelve a su pantalla de bienvenida. Sin sesión lleva a iniciar sesión.
 */
import { useQuery } from '@tanstack/react-query'
import { Navigate, Outlet } from 'react-router'
import { clienteDeApi, resolver } from '../../api/cliente'
import { RUTAS } from '../../rutas/areas'
import { ErrorDeCarga, SinSesion } from './comunes'

/** La cuenta de la sesión (la misma consulta que Mi cuenta): nombre, rol y área de la persona. */
export function useCuentaDelPersonal(cliente: typeof clienteDeApi = clienteDeApi) {
  return useQuery({ queryKey: ['cuenta', 'actual'], queryFn: () => resolver(cliente.GET('/cuenta')) })
}

export interface PropiedadesDeLaGuardia {
  cliente?: typeof clienteDeApi
}

export function GuardiaDelPanel({ cliente }: PropiedadesDeLaGuardia) {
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
  return cuenta.data.roles.includes('administrador_institucion') ? <Outlet /> : <Navigate to={RUTAS.institucion.bienvenida} replace />
}

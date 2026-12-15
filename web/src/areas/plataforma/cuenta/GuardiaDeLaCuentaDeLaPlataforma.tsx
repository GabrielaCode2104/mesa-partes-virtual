/*
 * Guardia de «Mi cuenta» del superadministrador (T512, FR-324). La API ya entrega la cuenta propia a quien tiene sesión; esta
 * guardia hace que la interfaz de la plataforma solo muestre la pantalla a quien es superadministrador: cualquier otra cuenta o
 * la falta de sesión llevan a ingresar. Un administrado o una persona del personal no la ve.
 */
import { useQuery } from '@tanstack/react-query'
import { Navigate, Outlet } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { CODIGO_TIEMPO_AGOTADO, ErrorDeApi } from '../../../api/errores'
import { Aviso, Boton } from '../../../componentes'
import { RUTAS } from '../../../rutas/areas'

export interface PropiedadesDeLaGuardiaDeLaPlataforma {
  cliente?: typeof clienteDeApi
}

export function GuardiaDeLaCuentaDeLaPlataforma({ cliente = clienteDeApi }: PropiedadesDeLaGuardiaDeLaPlataforma) {
  const cuenta = useQuery({ queryKey: ['cuenta', 'actual'], queryFn: () => resolver(cliente.GET('/cuenta')) })

  if (cuenta.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-6 text-base">
        Cargando su cuenta…
      </p>
    )
  }
  if (cuenta.isError) {
    // Sin sesión (o con la sesión vencida) se vuelve a ingresar; otro fallo se explica y se puede reintentar.
    const sinSesion = 'codigo' in cuenta.error && cuenta.error.codigo === 'no_autenticado'
    return sinSesion ? (
      <Navigate to={RUTAS.administrado.ingresar} replace />
    ) : (
      <Aviso tono="error">
        {/* T522 (FR-336): si se agotó el tiempo máximo de carga, el mensaje lo dice con claridad. */}
        <p>
          {cuenta.error instanceof ErrorDeApi && cuenta.error.codigo === CODIGO_TIEMPO_AGOTADO
            ? `No pudimos cargar su cuenta. ${cuenta.error.message}`
            : 'No pudimos cargar su cuenta. Inténtelo de nuevo.'}
        </p>
        <Boton variante="secundario" className="mt-2" onClick={() => void cuenta.refetch()}>
          Reintentar
        </Boton>
      </Aviso>
    )
  }
  return cuenta.data.roles.includes('superadministrador') ? <Outlet /> : <Navigate to={RUTAS.administrado.ingresar} replace />
}

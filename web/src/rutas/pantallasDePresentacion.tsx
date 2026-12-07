/*
 * Envoltorios para el router de la presentación y de los expedientes del administrado (T255, T256): cada uno lee su identificador
 * de la ruta; sin él vuelve al catálogo o a la casilla.
 */
import { Navigate, useParams, useSearchParams } from 'react-router'
import type { crearClienteDeApi } from '../api/cliente'
import { PantallaDeConstancia } from '../areas/administrado/expedientes/PantallaDeConstancia'
import { PantallaDeNotificacionRecibida } from '../areas/administrado/expedientes/PantallaDeNotificacionRecibida'
import { PantallaDeSeguimiento } from '../areas/administrado/expedientes/PantallaDeSeguimiento'
import { PantallaDeSubsanar } from '../areas/administrado/expedientes/PantallaDeSubsanar'
import { PantallaDePago } from '../areas/administrado/pago/PantallaDePago'
import { PantallaDeRetornoDelPago } from '../areas/administrado/pago/PantallaDeRetornoDelPago'
import { PantallaDeAdjuntar } from '../areas/administrado/presentacion/PantallaDeAdjuntar'
import { PantallaDeDeclarar } from '../areas/administrado/presentacion/PantallaDeDeclarar'
import { PantallaParaQuien } from '../areas/administrado/presentacion/PantallaParaQuien'
import { RUTAS } from './areas'

interface Propiedades {
  cliente?: ReturnType<typeof crearClienteDeApi>
}

function conCliente(cliente: Propiedades['cliente']) {
  return cliente === undefined ? {} : { cliente }
}

export function ParaQuienDeLaRuta({ cliente }: Propiedades) {
  const { tramiteId } = useParams()
  return tramiteId === undefined ? <Navigate to={RUTAS.administrado.tramites} replace /> : <PantallaParaQuien {...conCliente(cliente)} tramiteId={tramiteId} />
}

export function AdjuntarDeLaRuta({ cliente }: Propiedades) {
  const { borradorId } = useParams()
  return borradorId === undefined ? <Navigate to={RUTAS.administrado.tramites} replace /> : <PantallaDeAdjuntar {...conCliente(cliente)} borradorId={borradorId} />
}

export function DeclararDeLaRuta({ cliente }: Propiedades) {
  const { borradorId } = useParams()
  return borradorId === undefined ? <Navigate to={RUTAS.administrado.tramites} replace /> : <PantallaDeDeclarar {...conCliente(cliente)} borradorId={borradorId} />
}

export function SeguimientoDeLaRuta({ cliente }: Propiedades) {
  const { expedienteId } = useParams()
  return expedienteId === undefined ? (
    <Navigate to={RUTAS.administrado.casilla} replace />
  ) : (
    <PantallaDeSeguimiento {...conCliente(cliente)} expedienteId={expedienteId} />
  )
}

/** Pantalla 46 (T293): subsanar la observación del expediente. */
export function SubsanarDeLaRuta({ cliente }: Propiedades) {
  const { expedienteId } = useParams()
  return expedienteId === undefined ? (
    <Navigate to={RUTAS.administrado.casilla} replace />
  ) : (
    <PantallaDeSubsanar {...conCliente(cliente)} expedienteId={expedienteId} />
  )
}

/** Pantallas 41 y 42 (T274, T368): el monto lo lee la pantalla del expediente, no del estado de la navegación. */
export function PagoDeLaRuta({ cliente }: Propiedades) {
  const { expedienteId } = useParams()
  return expedienteId === undefined ? (
    <Navigate to={RUTAS.administrado.casilla} replace />
  ) : (
    <PantallaDePago {...conCliente(cliente)} expedienteId={expedienteId} />
  )
}

/** Pantallas 42 y 43 (T274): retorno de Mercado Pago; de la dirección solo se toma el expediente. */
export function RetornoDelPagoDeLaRuta({ cliente }: Propiedades) {
  const [parametros] = useSearchParams()
  const expedienteId = parametros.get('expediente')
  return expedienteId === null || expedienteId === '' ? (
    <Navigate to={RUTAS.administrado.casilla} replace />
  ) : (
    <PantallaDeRetornoDelPago {...conCliente(cliente)} expedienteId={expedienteId} />
  )
}

/** La respuesta notificada en la casilla (pantalla 47, T447). */
export function NotificacionRecibidaDeLaRuta({ cliente }: Propiedades) {
  const { notificacionId } = useParams()
  return notificacionId === undefined ? (
    <Navigate to={RUTAS.administrado.casilla} replace />
  ) : (
    <PantallaDeNotificacionRecibida {...conCliente(cliente)} notificacionId={notificacionId} />
  )
}

export function ConstanciaDeLaRuta({ cliente }: Propiedades) {
  const { constanciaId } = useParams()
  return constanciaId === undefined ? (
    <Navigate to={RUTAS.administrado.casilla} replace />
  ) : (
    <PantallaDeConstancia {...conCliente(cliente)} constanciaId={constanciaId} />
  )
}

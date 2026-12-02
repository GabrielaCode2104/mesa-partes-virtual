/*
 * Envoltorios para el router de la presentación y de los expedientes del administrado (T255, T256): cada uno lee su identificador
 * de la ruta; sin él vuelve al catálogo o a la casilla.
 */
import { Navigate, useParams } from 'react-router'
import type { crearClienteDeApi } from '../api/cliente'
import { PantallaDeConstancia } from '../areas/administrado/expedientes/PantallaDeConstancia'
import { PantallaDeSeguimiento } from '../areas/administrado/expedientes/PantallaDeSeguimiento'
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

export function ConstanciaDeLaRuta({ cliente }: Propiedades) {
  const { constanciaId } = useParams()
  return constanciaId === undefined ? (
    <Navigate to={RUTAS.administrado.casilla} replace />
  ) : (
    <PantallaDeConstancia {...conCliente(cliente)} constanciaId={constanciaId} />
  )
}

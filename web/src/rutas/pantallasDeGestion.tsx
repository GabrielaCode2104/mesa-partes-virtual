/*
 * Envoltorios para el router de los expedientes del personal (T292, pantallas 55 a 57, y T305, pantalla 58): cada uno lee el identificador del
 * expediente de la ruta; sin él vuelve a la bandeja.
 */
import { Navigate, useParams } from 'react-router'
import type { crearClienteDeApi } from '../api/cliente'
import { PantallaDeExpedienteDeGestion } from '../areas/personal/expediente/PantallaDeExpedienteDeGestion'
import { PantallaDeObservar } from '../areas/personal/expediente/PantallaDeObservar'
import { PantallaDeResolver } from '../areas/personal/expediente/PantallaDeResolver'
import { PantallaDeVerificarYDerivar } from '../areas/personal/expediente/PantallaDeVerificarYDerivar'
import { RUTAS } from './areas'

interface Propiedades {
  cliente?: ReturnType<typeof crearClienteDeApi>
}

function conCliente(cliente: Propiedades['cliente']) {
  return cliente === undefined ? {} : { cliente }
}

export function ExpedienteDeGestionDeLaRuta({ cliente }: Propiedades) {
  const { expedienteId } = useParams()
  return expedienteId === undefined ? (
    <Navigate to={RUTAS.institucion.bandeja} replace />
  ) : (
    <PantallaDeExpedienteDeGestion {...conCliente(cliente)} expedienteId={expedienteId} />
  )
}

export function VerificarYDerivarDeLaRuta({ cliente }: Propiedades) {
  const { expedienteId } = useParams()
  return expedienteId === undefined ? (
    <Navigate to={RUTAS.institucion.bandeja} replace />
  ) : (
    <PantallaDeVerificarYDerivar {...conCliente(cliente)} expedienteId={expedienteId} />
  )
}

export function ResolverDeLaRuta({ cliente }: Propiedades) {
  const { expedienteId } = useParams()
  return expedienteId === undefined ? (
    <Navigate to={RUTAS.institucion.bandeja} replace />
  ) : (
    <PantallaDeResolver {...conCliente(cliente)} expedienteId={expedienteId} />
  )
}

export function ObservarDeLaRuta({ cliente }: Propiedades) {
  const { expedienteId } = useParams()
  return expedienteId === undefined ? (
    <Navigate to={RUTAS.institucion.bandeja} replace />
  ) : (
    <PantallaDeObservar {...conCliente(cliente)} expedienteId={expedienteId} />
  )
}

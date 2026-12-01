/*
 * Envoltorios de las pantallas de trámites para el router (T232, T233): cada uno lee el rótulo de la institución, y los de detalle
 * y edición leen el identificador del trámite de la ruta.
 */
import { Navigate, useParams } from 'react-router'
import type { crearClienteDeApi } from '../api/cliente'
import { PantallaDeCatalogo } from '../areas/administrado/tramites/PantallaDeCatalogo'
import { PantallaDeDetalleDeTramite } from '../areas/administrado/tramites/PantallaDeDetalleDeTramite'
import { useRotuloDelCatalogo } from '../areas/comun/rotulo'
import { PantallaDeFormularioDeTramite } from '../areas/institucion/tupa/PantallaDeFormularioDeTramite'
import { PantallaDeTramites } from '../areas/institucion/tupa/PantallaDeTramites'
import { RUTAS } from './areas'

interface Propiedades {
  cliente?: ReturnType<typeof crearClienteDeApi>
}

export function CatalogoDeLaInstitucion({ cliente }: Propiedades) {
  return <PantallaDeCatalogo {...(cliente === undefined ? {} : { cliente })} rotulo={useRotuloDelCatalogo()} />
}

export function DetalleDelTramiteDeLaRuta({ cliente }: Propiedades) {
  const { tramiteId } = useParams()
  const rotulo = useRotuloDelCatalogo()
  return tramiteId === undefined ? (
    <Navigate to={RUTAS.administrado.tramites} replace />
  ) : (
    <PantallaDeDetalleDeTramite {...(cliente === undefined ? {} : { cliente })} tramiteId={tramiteId} rotulo={rotulo} />
  )
}

export function TramitesDeLaAdministracion({ cliente }: Propiedades) {
  return <PantallaDeTramites {...(cliente === undefined ? {} : { cliente })} rotulo={useRotuloDelCatalogo()} />
}

/** Formulario de un trámite: con `:tramiteId` en la ruta se edita; sin él (ruta «nuevo») se crea. */
export function FormularioDeTramiteDeLaRuta({ cliente }: Propiedades) {
  const { tramiteId } = useParams()
  const rotulo = useRotuloDelCatalogo()
  return (
    <PantallaDeFormularioDeTramite
      key={tramiteId ?? 'nuevo'}
      {...(cliente === undefined ? {} : { cliente })}
      rotulo={rotulo}
      {...(tramiteId === undefined ? {} : { tramiteId })}
    />
  )
}

/*
 * Pantalla 49: lista de trámites de la administración (T233, FR-201, FR-205, FR-206, FR-260). Muestra todos los trámites con su
 * estado en texto, permite activarlos y desactivarlos y cargar el TUPA de ejemplo. Sin horario de atención no se puede activar
 * ningún trámite, porque los plazos se cuentan con ese horario.
 */
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import {
  CLAVE_DE_LOS_TRAMITES_DE_ADMINISTRACION,
  CLAVE_DE_LOS_TRAMITES_PUBLICOS,
  CLAVE_DEL_HORARIO,
  useHorarioDeLaInstitucion,
  useTramitesAdmin,
  type TramiteAdmin,
} from '../../../api/tramites'
import { Aviso, Boton, EstadoVacio, Sello } from '../../../componentes'
import { RUTAS, rutaDeEdicionDelTramite } from '../../../rutas/areas'
import { formatearCosto, formatearPlazo } from '../../administrado/tramites/formatos'
import type { RotuloDelCatalogo } from '../../comun/rotulo'
import { CAJA_DE_TABLA, CabeceraDeSeccion, CELDA, CELDA_DE_ENCABEZADO, ErrorDeCarga, mensajeDe, SinSesion } from '../comunes'

const ACCION_DE_LA_FILA =
  'inline-flex min-h-11 items-center px-1.5 py-2 text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia disabled:cursor-not-allowed disabled:opacity-60'

export interface PropiedadesDeTramites {
  cliente?: typeof clienteDeApi
  rotulo: RotuloDelCatalogo
}

/**
 * Estado con que el formulario vuelve a esta lista al crear o editar un trámite (regla única al guardar, RNF-27 b, enmiendas 6 y
 * 7): el nombre del trámite guardado, si se creó o se actualizó, y los números de los requisitos que mencionan el DNI. Viaja en el
 * estado de la navegación y se limpia al mostrarse.
 */
export interface EstadoDeLaListaDeTramites {
  tramiteGuardado: string
  accion: 'creado' | 'actualizado'
  requisitosQueMencionanElDni: number[]
}

/** Advertencia, sin bloquear, de un requisito que menciona el DNI (FR-271); la muestra la lista al volver de crear o editar. */
export function advertenciaDeDni(numeroDeRequisito: number | string): string {
  return `El requisito ${numeroDeRequisito} menciona el DNI. Según el Decreto Legislativo 1246 no se debe exigir copia del DNI. El trámite se guardó igual, pero revise si de verdad la necesita.`
}

function leerEstado(estado: unknown): EstadoDeLaListaDeTramites | null {
  const posible = estado as Partial<EstadoDeLaListaDeTramites> | null
  return typeof posible?.tramiteGuardado === 'string' && posible.tramiteGuardado !== ''
    ? {
        tramiteGuardado: posible.tramiteGuardado,
        accion: posible.accion === 'actualizado' ? 'actualizado' : 'creado',
        requisitosQueMencionanElDni: posible.requisitosQueMencionanElDni ?? [],
      }
    : null
}

/** Texto del aviso que sigue a cargar la semilla: cuántos trámites y si hubo que crear el horario. */
function resumenDeLaSemilla(creados: number, horarioCreado: boolean): string {
  if (creados === 0 && !horarioCreado) {
    return 'Los trámites de ejemplo ya estaban cargados. No se creó ninguno nuevo.'
  }
  const tramites = creados === 1 ? 'Se creó 1 trámite de ejemplo' : `Se crearon ${creados} trámites de ejemplo`
  return horarioCreado ? `${tramites} y un horario de demostración.` : `${tramites}.`
}

export function PantallaDeTramites({ cliente = clienteDeApi, rotulo }: PropiedadesDeTramites) {
  const consultas = useQueryClient()
  const ubicacion = useLocation()
  const navegar = useNavigate()
  const [guardado] = useState(() => leerEstado(ubicacion.state))
  const [aviso, setAviso] = useState<string | null>(guardado === null ? null : `Trámite «${guardado.tramiteGuardado}» ${guardado.accion}.`)
  const [advertencias, setAdvertencias] = useState<number[]>(guardado?.requisitosQueMencionanElDni ?? [])
  // El aviso del guardado viaja en el estado de la navegación; se limpia del historial para que no reaparezca al recargar.
  useEffect(() => {
    if (leerEstado(ubicacion.state) !== null) {
      void navegar(ubicacion.pathname, { replace: true, state: null })
    }
  }, [navegar, ubicacion.pathname, ubicacion.state])
  const lista = useTramitesAdmin(cliente)
  function limpiarAvisos() {
    setAviso(null)
    setAdvertencias([])
  }
  const horario = useHorarioDeLaInstitucion(cliente)
  const sinHorario = horario.isSuccess && horario.data.tramos.length === 0

  async function actualizar() {
    await consultas.invalidateQueries({ queryKey: CLAVE_DE_LOS_TRAMITES_DE_ADMINISTRACION })
    await consultas.invalidateQueries({ queryKey: CLAVE_DE_LOS_TRAMITES_PUBLICOS })
  }

  const activar = useMutation({
    mutationFn: (tramite: TramiteAdmin) =>
      resolver(cliente.POST('/admin/tramites/{tramiteId}/activar', { params: { path: { tramiteId: tramite.id } } })),
    onSuccess: async (_respuesta, tramite) => {
      await actualizar()
      setAviso(`Trámite «${tramite.nombre}» activado.`)
    },
  })
  const desactivar = useMutation({
    mutationFn: (tramite: TramiteAdmin) =>
      resolver(cliente.POST('/admin/tramites/{tramiteId}/desactivar', { params: { path: { tramiteId: tramite.id } } })),
    onSuccess: async (_respuesta, tramite) => {
      await actualizar()
      setAviso(`Trámite «${tramite.nombre}» desactivado.`)
    },
  })
  const semilla = useMutation({
    mutationFn: () => resolver(cliente.POST('/admin/tramites/semilla')),
    onSuccess: async (resultado) => {
      await actualizar()
      await consultas.invalidateQueries({ queryKey: CLAVE_DEL_HORARIO }) // la semilla puede crear el horario de demostración
      setAviso(resumenDeLaSemilla(resultado.tramitesCreados, resultado.horarioDeDemostracionCreado))
    },
  })

  if (lista.isError) {
    return (
      <>
        <SinSesion error={lista.error} />
        <ErrorDeCarga error={lista.error} alReintentar={() => void lista.refetch()} />
      </>
    )
  }

  const error = activar.error ?? desactivar.error ?? semilla.error

  return (
    <div className="flex flex-col gap-5">
      <CabeceraDeSeccion
        titulo={`Trámites (${rotulo})`}
        descripcion="Los trámites que atiende la institución. Un trámite desactivado deja de verse en el catálogo público, pero conserva su historial."
      />
      {aviso !== null ? <Aviso tono="exito">{aviso}</Aviso> : null}
      {advertencias.map((numero) => (
        <Aviso key={numero} tono="nota">
          {advertenciaDeDni(numero)}
        </Aviso>
      ))}
      {error !== null ? <Aviso tono="error">{mensajeDe(error)}</Aviso> : null}
      {sinHorario ? (
        <Aviso tono="nota">
          <p>
            Los plazos se cuentan con el horario de atención, y la institución todavía no tiene uno. Mientras tanto no se puede activar
            ningún trámite.
          </p>
          <Link to={RUTAS.institucion.horario} className="mt-2 inline-block min-h-11 py-2 text-lacre underline">
            Configurar el horario de atención
          </Link>
        </Aviso>
      ) : null}
      <div className="flex flex-wrap gap-2.5">
        <Boton asChild>
          <Link to={RUTAS.institucion.tramiteNuevo}>Nuevo trámite</Link>
        </Boton>
      </div>
      {lista.isPending ? (
        <p role="status" aria-busy="true" className="py-6 text-base">
          Cargando los trámites…
        </p>
      ) : lista.data.length === 0 ? (
        <div className="rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro">
          <EstadoVacio
            titulo="Aún no hay trámites"
            descripcion={`Cree el primero con «Nuevo trámite» o cargue el ${rotulo} de ejemplo de un colegio para probar el sistema.`}
            accion={
              <Boton variante="secundario" cargando={semilla.isPending} onClick={() => { limpiarAvisos();semilla.mutate() }}>
                {`Cargar ${rotulo} de ejemplo`}
              </Boton>
            }
          />
        </div>
      ) : (
        <div className={CAJA_DE_TABLA}>
          <table className="w-full min-w-[36rem] border-collapse">
            <thead>
              <tr>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>TRÁMITE</th>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>COSTO</th>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>PLAZO</th>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>ESTADO</th>
                <th scope="col" className={CELDA_DE_ENCABEZADO}>
                  <span className="sr-only">Acciones</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {lista.data.map((tramite) => (
                <tr key={tramite.id}>
                  <td className={CELDA}>{tramite.nombre}</td>
                  <td className={CELDA}>{formatearCosto(tramite.costo)}</td>
                  <td className={CELDA}>{formatearPlazo(tramite.plazoDiasHabiles)}</td>
                  <td className={CELDA}>
                    <Sello tono={tramite.activo ? 'positivo' : 'aviso'}>{tramite.activo ? 'ACTIVO' : 'INACTIVO'}</Sello>
                  </td>
                  <td className={CELDA}>
                    <Link
                      to={rutaDeEdicionDelTramite(tramite.id)}
                      aria-label={`Editar el trámite ${tramite.nombre}`}
                      className={ACCION_DE_LA_FILA}
                    >
                      Editar
                    </Link>
                    {tramite.activo ? (
                      <button
                        type="button"
                        className={ACCION_DE_LA_FILA}
                        aria-label={`Desactivar el trámite ${tramite.nombre}`}
                        disabled={desactivar.isPending}
                        onClick={() => { limpiarAvisos();desactivar.mutate(tramite) }}
                      >
                        Desactivar
                      </button>
                    ) : (
                      <button
                        type="button"
                        className={ACCION_DE_LA_FILA}
                        aria-label={`Activar el trámite ${tramite.nombre}`}
                        disabled={sinHorario || activar.isPending}
                        onClick={() => { limpiarAvisos();activar.mutate(tramite) }}
                      >
                        Activar
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  )
}

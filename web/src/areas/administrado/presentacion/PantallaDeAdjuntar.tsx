/*
 * Pantalla 39, paso 3 de 4 de la presentación: adjuntar los documentos (T255, FR-207, FR-209, FR-214, RNF-16). Muestra solo los
 * requisitos de adjuntar que la API dejó según la relación (la carta poder, solo con apoderado), en el orden que definió la
 * institución. Cada archivo se sube con su progreso; el tamaño de más de 5 MB se rechaza antes de subir y el formato lo decide el
 * servidor por la firma de bytes. Un error mueve el foco a su mensaje. Se continúa cuando están todos los obligatorios.
 */
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState, type ChangeEvent } from 'react'
import { useNavigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import { claveDelBorrador, megabytes, subirConProgreso, useBorrador, type AdjuntoDeBorrador, type SubirArchivo } from '../../../api/presentacion'
import { Aviso, Boton, NombreDeArchivo, Tarjeta } from '../../../componentes'
import { RUTAS, rutaDeEnvio, rutaDePresentacion } from '../../../rutas/areas'
import { ErrorDeCarga } from '../../institucion/comunes'
import { AsistenteDePresentacion, avisoDeBorrador, CabeceraDelPaso, Cargando, PieDelPaso } from './comunes'

import {
  ADJUNTO_BYTES_MAXIMOS,
  ADJUNTOS_BYTES_MAXIMOS_POR_EXPEDIENTE,
  ADJUNTOS_MAXIMOS_POR_EXPEDIENTE,
  enMegabytes,
  TEXTO_DE_ARCHIVOS_ACEPTADOS,
  textoDeArchivoDemasiadoGrande,
} from '../../../reglasDelServidor'

export type { SubirArchivo } from '../../../api/presentacion'

/** Límites del expediente (FR-209), con las cifras de `ReglasDeDocumentos` (T476); el servidor los vuelve a aplicar. */
const TAMANO_MAXIMO = ADJUNTO_BYTES_MAXIMOS
const ARCHIVOS_MAXIMOS = ADJUNTOS_MAXIMOS_POR_EXPEDIENTE
const MEGABYTES_MAXIMOS = enMegabytes(ADJUNTOS_BYTES_MAXIMOS_POR_EXPEDIENTE)

export interface PropiedadesDeAdjuntar {
  cliente?: typeof clienteDeApi
  borradorId: string
  /** Subida con progreso; las pruebas pasan una simulada. */
  subir?: SubirArchivo
}

interface Subida {
  requisitoId: string
  nombre: string
  porcentaje: number
}

export function PantallaDeAdjuntar({ cliente = clienteDeApi, borradorId, subir = subirConProgreso }: PropiedadesDeAdjuntar) {
  const navegar = useNavigate()
  const consultas = useQueryClient()
  const consulta = useBorrador(borradorId, cliente)
  const [subida, setSubida] = useState<Subida | undefined>()
  const [error, setError] = useState<{ mensaje: string; vez: number } | undefined>()

  function mostrarError(mensaje: string) {
    setError((anterior) => ({ mensaje, vez: (anterior?.vez ?? 0) + 1 }))
  }

  const actualizar = () => consultas.invalidateQueries({ queryKey: claveDelBorrador(borradorId) })

  const quitar = useMutation({
    mutationFn: (adjunto: AdjuntoDeBorrador) =>
      resolver(
        cliente.DELETE('/presentaciones/borradores/{borradorId}/adjuntos/{adjuntoId}', { params: { path: { borradorId, adjuntoId: adjunto.id } } }),
      ),
    onSuccess: () => actualizar(),
    onError: (fallo) => mostrarError(fallo instanceof ErrorDeApi ? fallo.message : mensajeParaCodigo(undefined)),
  })

  async function alElegir(requisitoId: string, evento: ChangeEvent<HTMLInputElement>) {
    const archivo = evento.target.files?.[0]
    evento.target.value = '' // permite elegir otra vez el mismo archivo tras un error
    if (archivo === undefined) {
      return
    }
    if (archivo.size > TAMANO_MAXIMO) {
      mostrarError(textoDeArchivoDemasiadoGrande(archivo.name))
      return
    }
    setError(undefined)
    setSubida({ requisitoId, nombre: archivo.name, porcentaje: 0 })
    try {
      await subir(borradorId, requisitoId, archivo, (porcentaje) => setSubida((actual) => (actual === undefined ? actual : { ...actual, porcentaje })))
      await actualizar()
    } catch (fallo) {
      mostrarError(fallo instanceof ErrorDeApi ? fallo.message : mensajeParaCodigo(undefined))
    } finally {
      setSubida(undefined)
    }
  }

  if (consulta.isPending) {
    return <Cargando texto="Cargando su solicitud…" />
  }
  if (consulta.isError) {
    return (
      avisoDeBorrador(consulta.error, RUTAS.administrado.tramites, 'Ver los trámites') ?? (
        <ErrorDeCarga error={consulta.error} alReintentar={() => void consulta.refetch()} />
      )
    )
  }

  const borrador = consulta.data
  const requisitos = borrador.requisitos.filter((r) => r.modalidad === 'adjuntar')
  const bytes = borrador.adjuntos.reduce((total, a) => total + a.tamanoBytes, 0)
  const faltan = requisitos.filter((r) => r.obligatorio && !borrador.adjuntos.some((a) => a.requisitoId === r.id))

  return (
    <AsistenteDePresentacion paso={3} tramiteId={borrador.tramite.id} tramite={{ nombre: borrador.tramite.nombre }}>
    <div className="flex flex-col gap-4 lg:gap-5">
      <CabeceraDelPaso
        paso={3}
        titulo="Adjunte sus documentos"
        descripcion={TEXTO_DE_ARCHIVOS_ACEPTADOS}
        tramite={{ nombre: borrador.tramite.nombre, costo: borrador.tramite.costo }}
      />
      {error === undefined ? null : (
        <Aviso key={error.vez} tono="error">
          {error.mensaje}
        </Aviso>
      )}
      <p className="text-sm text-tinta-suave">{`${borrador.adjuntos.length} de ${ARCHIVOS_MAXIMOS} archivos · ${megabytes(bytes)} de ${MEGABYTES_MAXIMOS} MB`}</p>

      {requisitos.length === 0 ? (
        <Aviso tono="nota">No necesita adjuntar documentos para este trámite. Continúe para revisar y enviar.</Aviso>
      ) : (
        <ul aria-label="Documentos que pide el trámite" className="flex flex-col gap-3">
          {requisitos.map((requisito) => {
            const adjuntos = borrador.adjuntos.filter((a) => a.requisitoId === requisito.id)
            const documento = requisito.nombreDocumento ?? requisito.texto
            const idDelCampo = `archivo-${requisito.id}`
            return (
              <li key={requisito.id}>
                <Tarjeta>
                  <h2 className="font-titulo text-lg">{requisito.texto}</h2>
                  <p className="text-sm text-tinta-tenue">{requisito.obligatorio ? 'Obligatorio' : 'Opcional'}</p>
                  {adjuntos.length === 0 ? null : (
                    <ul className="mt-2 flex flex-col gap-1">
                      {adjuntos.map((adjunto) => (
                        <li key={adjunto.id} className="flex items-center justify-between gap-2 text-base">
                          <NombreDeArchivo nombre={adjunto.nombre} className="min-w-0" />
                          <Boton variante="secundario" aria-label={`Quitar ${adjunto.nombre}`} cargando={quitar.isPending} onClick={() => quitar.mutate(adjunto)}>
                            Quitar
                          </Boton>
                        </li>
                      ))}
                    </ul>
                  )}
                  {subida?.requisitoId === requisito.id ? (
                    <div className="mt-2 flex flex-col gap-1">
                      <progress
                        aria-label={`Subiendo ${subida.nombre}`}
                        aria-valuenow={subida.porcentaje}
                        aria-valuemin={0}
                        aria-valuemax={100}
                        max={100}
                        value={subida.porcentaje}
                        className="w-full"
                      />
                      <p className="text-sm">{`Subiendo… ${subida.porcentaje} %`}</p>
                    </div>
                  ) : null}
                  <label
                    htmlFor={idDelCampo}
                    className="mt-2 inline-flex min-h-11 cursor-pointer items-center text-base text-lacre underline has-[:focus-visible]:outline-2"
                  >
                    {`Adjuntar ${documento}`}
                  </label>
                  <input
                    id={idDelCampo}
                    type="file"
                    accept="application/pdf,image/jpeg,image/png"
                    disabled={subida !== undefined}
                    onChange={(evento) => void alElegir(requisito.id, evento)}
                    className="sr-only"
                  />
                </Tarjeta>
              </li>
            )
          })}
        </ul>
      )}

      {faltan.length === 0 ? null : <p className="text-sm text-tinta-suave">{`Falta adjuntar ${faltan.map((r) => `«${r.texto}»`).join(', ')}.`}</p>}
      <PieDelPaso volverA={rutaDePresentacion(borrador.tramite.id)}>
        <Boton anchoCompleto disabled={faltan.length > 0 || subida !== undefined} onClick={() => void navegar(rutaDeEnvio(borradorId))}>
          Continuar
        </Boton>
      </PieDelPaso>
    </div>
    </AsistenteDePresentacion>
  )
}

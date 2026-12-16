/*
 * Legajo del expediente para el personal (T498, FR-308, FR-309, FR-311, FR-325): los documentos del administrado, los internos de
 * las oficinas y el documento resultado, cada uno con su botón «Descargar» por la ruta del personal, y el adjuntar de documentos
 * internos con un botón visible «Seleccionar archivo» mientras la oficina tiene el expediente.
 */
import { useRef, useState, type ChangeEvent } from 'react'
import type { AdjuntoDeGestion, ExpedienteDeGestion, SubirDocumentoInterno } from '../../../api/gestion'
import { megabytes } from '../../../api/presentacion'
import { Aviso, Boton } from '../../../componentes'
import { mensajeDe } from '../../institucion/comunes'
import { enlaceDelDocumento } from './comunes'

type Legajo = NonNullable<ExpedienteDeGestion['legajo']>

const TIPOS_PERMITIDOS = new Set(['application/pdf', 'image/jpeg', 'image/png'])

export interface PropiedadesDelLegajo {
  expedienteId: string
  legajo: Legajo
  version: number
  /** Verdadero mientras la oficina de la persona tiene el expediente (FR-311). */
  puedeAdjuntar: boolean
  subirDocumentoInterno: SubirDocumentoInterno
  /** Se llama tras guardar el documento para volver a leer el expediente. */
  alSubir: () => void
}

export function LegajoDelExpediente({ expedienteId, legajo, version, puedeAdjuntar, subirDocumentoInterno, alSubir }: PropiedadesDelLegajo) {
  return (
    <section aria-labelledby="titulo-legajo" className="flex flex-col gap-4">
      <h2 id="titulo-legajo" className="font-titulo text-xl">
        Legajo
      </h2>
      <GrupoDeDocumentos titulo="Documentos del administrado" expedienteId={expedienteId} documentos={legajo.documentosDelAdministrado} />
      <GrupoDeDocumentos
        titulo="Documentos internos"
        expedienteId={expedienteId}
        documentos={legajo.documentosInternos}
        aclaracion="No se entregan al administrado."
        vacio="Ninguna oficina adjuntó documentos internos."
      />
      {legajo.documentoResultado === undefined || legajo.documentoResultado === null ? null : (
        <GrupoDeDocumentos
          titulo="Documento resultado"
          expedienteId={expedienteId}
          documentos={[legajo.documentoResultado]}
          aclaracion="Es el único documento que recibe el administrado."
        />
      )}
      {puedeAdjuntar ? (
        <AdjuntarDocumentoInterno expedienteId={expedienteId} version={version} subir={subirDocumentoInterno} alSubir={alSubir} />
      ) : null}
    </section>
  )
}

type DocumentoDelLegajo = AdjuntoDeGestion & { area?: string; subidoPor?: string }

function GrupoDeDocumentos({
  titulo,
  expedienteId,
  documentos,
  aclaracion,
  vacio,
}: {
  titulo: string
  expedienteId: string
  documentos: readonly DocumentoDelLegajo[]
  /** Dice si el grupo se entrega o no al administrado (FR-329). */
  aclaracion?: string
  vacio?: string
}) {
  if (documentos.length === 0 && vacio === undefined) {
    return null
  }
  return (
    <div role="group" aria-label={titulo} className="flex flex-col gap-2">
      <h3 className="text-base font-semibold" aria-hidden="true">
        {titulo}
      </h3>
      {aclaracion === undefined ? null : <p className="text-sm text-tinta-suave">{aclaracion}</p>}
      {documentos.length === 0 ? (
        <p className="text-base text-tinta-suave">{vacio}</p>
      ) : (
        <ul className="flex flex-col gap-2">
          {documentos.map((documento) => (
            <li key={documento.id} className="flex flex-wrap items-center gap-x-3 gap-y-2 rounded-control border border-filete px-3 py-2">
              <div className="flex min-w-0 flex-1 flex-col">
                <span className="break-all text-base">{documento.nombre}</span>
                <span className="text-sm text-tinta-suave">{megabytes(documento.tamanoBytes)}</span>
                {/* T526 (FR-339): el documento que una subsanación reemplazó queda visible con su marca. */}
                {documento.reemplazado === true ? <span className="text-sm font-semibold text-tinta-suave">Reemplazado</span> : null}
                {documento.area === undefined && documento.subidoPor === undefined ? null : (
                  <span className="text-sm text-tinta-suave">{[documento.area, documento.subidoPor].filter(Boolean).join(' · ')}</span>
                )}
              </div>
              <Boton asChild variante="secundario">
                <a href={enlaceDelDocumento(expedienteId, documento.id)} aria-label={`Descargar documento ${documento.nombre}`}>
                  Descargar documento
                </a>
              </Boton>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

function AdjuntarDocumentoInterno({
  expedienteId,
  version,
  subir,
  alSubir,
}: {
  expedienteId: string
  version: number
  subir: SubirDocumentoInterno
  alSubir: () => void
}) {
  const campo = useRef<HTMLInputElement>(null)
  const [error, setError] = useState<string | null>(null)
  const [subiendo, setSubiendo] = useState(false)

  async function alElegir(evento: ChangeEvent<HTMLInputElement>) {
    const archivo = evento.target.files?.[0]
    evento.target.value = ''
    if (archivo === undefined) {
      return
    }
    if (!TIPOS_PERMITIDOS.has(archivo.type)) {
      // El navegador devuelve el foco al campo después del evento: el aviso se muestra un instante después (RNF-16).
      await Promise.resolve()
      setError('Solo se permite un archivo PDF, JPG o PNG.')
      return
    }
    setError(null)
    setSubiendo(true)
    try {
      await subir(expedienteId, archivo, version)
      alSubir()
    } catch (fallo) {
      setError(mensajeDe(fallo))
    } finally {
      setSubiendo(false)
    }
  }

  return (
    <div role="group" aria-label="Adjuntar documento interno" className="flex flex-col gap-2">
      <h3 className="text-base font-semibold" aria-hidden="true">
        Adjuntar documento interno
      </h3>
      <p className="text-sm text-tinta-suave">PDF, JPG o PNG. Lo ven las oficinas y la Dirección.</p>
      <p className="text-sm text-tinta-suave">Nunca se entrega al administrado y no es el documento resultado.</p>
      <input
        ref={campo}
        type="file"
        aria-label="Documento interno"
        accept="application/pdf,image/jpeg,image/png"
        disabled={subiendo}
        onChange={(evento) => void alElegir(evento)}
        className="sr-only"
        tabIndex={-1}
      />
      <div>
        <Boton variante="secundario" cargando={subiendo} onClick={() => campo.current?.click()}>
          Seleccionar archivo
        </Boton>
      </div>
      {error === null ? null : <Aviso tono="error">{error}</Aviso>}
    </div>
  )
}

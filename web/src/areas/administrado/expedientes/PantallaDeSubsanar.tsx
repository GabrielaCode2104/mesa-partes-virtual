/*
 * Pantalla 46: subsanar la observación (T293, FR-215, FR-231, FR-263, RNF-16). La persona ve qué se observó, qué requisitos debe
 * corregir y hasta cuándo, sube los documentos corregidos (PDF, JPG o PNG de hasta 5 MB) y los envía con un comentario opcional. Si el
 * plazo venció o ya no hay observación pendiente lo dice y no ofrece enviar nada. Al enviar, el expediente vuelve a revisión.
 */
import { useState, type ChangeEvent } from 'react'
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { fechaYHoraDeLima } from '../../../api/formatoDeFechas'
import { subirSubsanacionConProgreso, useMiExpediente, useSubsanar, type SubirSubsanacion } from '../../../api/presentacion'
import { Aviso, Boton, CampoDeTexto, NombreDeArchivo } from '../../../componentes'
import { ADJUNTO_BYTES_MAXIMOS, TEXTO_DE_ARCHIVOS_ACEPTADOS, textoDeArchivoDemasiadoGrande } from '../../../reglasDelServidor'
import { RUTAS, rutaDelExpediente } from '../../../rutas/areas'
import { ErrorDeCarga, mensajeDe } from '../../institucion/comunes'
import { Cargando } from '../presentacion/comunes'

export type { SubirSubsanacion } from '../../../api/presentacion'

/** Tamaño máximo de un archivo (`ReglasDeDocumentos.TamanoMaximoPorArchivo`, T476); el servidor lo vuelve a aplicar. */
const TAMANO_MAXIMO = ADJUNTO_BYTES_MAXIMOS

export interface PropiedadesDeSubsanar {
  cliente?: typeof clienteDeApi
  expedienteId: string
  /** Sube un documento corregido e informa el progreso; las pruebas pasan una simulada. */
  subir?: SubirSubsanacion
}

interface DocumentoSubido {
  id: string
  nombre: string
  /** Requisito observado que corrige; sin él, lo observado no pedía documentos (enmienda 19, FR-292). */
  requisitoId?: string
}

interface Subida {
  nombre: string
  porcentaje: number
  requisitoId?: string
}

/** Un lugar para adjuntar: el de un requisito observado que pide documento, o uno general si ninguno lo pide. */
interface Lugar {
  requisitoId?: string
  titulo?: string
}

interface PropiedadesDelCampo {
  lugar: Lugar
  documentos: readonly DocumentoSubido[]
  subida: Subida | undefined
  ocupado: boolean
  alElegir: (evento: ChangeEvent<HTMLInputElement>, requisitoId: string | undefined) => void
  alQuitar: (id: string) => void
}

/** Los documentos corregidos de un lugar, el progreso de su subida y el campo para adjuntar. */
function CampoDeCorreccion({ lugar, documentos, subida, ocupado, alElegir, alQuitar }: PropiedadesDelCampo) {
  const id = `documento-corregido-${lugar.requisitoId ?? 'general'}`
  const contenido = (
    <>
      {documentos.length === 0 ? null : (
        <ul aria-label="Documentos corregidos" className="flex flex-col gap-1">
          {documentos.map((documento) => (
            <li key={documento.id} className="flex items-center justify-between gap-2 text-base">
              <NombreDeArchivo nombre={documento.nombre} className="min-w-0" />
              <Boton variante="secundario" aria-label={`Quitar ${documento.nombre}`} disabled={ocupado} onClick={() => alQuitar(documento.id)}>
                Quitar
              </Boton>
            </li>
          ))}
        </ul>
      )}
      {subida === undefined ? null : (
        <div className="flex flex-col gap-1">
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
      )}
      <label htmlFor={id} className="inline-flex min-h-11 w-fit cursor-pointer items-center text-base text-lacre underline has-[:focus-visible]:outline-2">
        Adjuntar documento corregido
      </label>
      <input
        id={id}
        type="file"
        accept="application/pdf,image/jpeg,image/png"
        disabled={ocupado}
        onChange={(evento) => alElegir(evento, lugar.requisitoId)}
        className="sr-only"
      />
    </>
  )
  if (lugar.titulo === undefined) {
    return <div className="flex flex-col gap-2">{contenido}</div>
  }
  return (
    <fieldset className="flex flex-col gap-2 rounded-tarjeta border border-filete p-4">
      <legend className="px-1 text-base font-semibold">{lugar.titulo}</legend>
      {contenido}
    </fieldset>
  )
}

/** Pantalla con un título, su explicación y el camino de vuelta. */
function Aparte({ titulo, texto, enlace, destino }: { titulo: string; texto: string; enlace: string; destino: string }) {
  return (
    <div className="flex flex-col items-center gap-3 rounded-tarjeta border-2 border-dashed border-dorado bg-papel-claro px-4 py-8 text-center">
      <h1 className="font-titulo text-xl font-bold">{titulo}</h1>
      <p className="max-w-prose text-base text-tinta-suave">{texto}</p>
      <Boton asChild>
        <Link to={destino}>{enlace}</Link>
      </Boton>
    </div>
  )
}

export function PantallaDeSubsanar({ cliente = clienteDeApi, expedienteId, subir = subirSubsanacionConProgreso }: PropiedadesDeSubsanar) {
  const consulta = useMiExpediente(expedienteId, cliente)
  const subsanar = useSubsanar(cliente)
  const [documentos, setDocumentos] = useState<DocumentoSubido[]>([])
  const [subida, setSubida] = useState<Subida | undefined>()
  const [errorDeSubida, setErrorDeSubida] = useState<{ mensaje: string; vez: number } | undefined>()
  const [comentario, setComentario] = useState('')

  function mostrarError(mensaje: string) {
    setErrorDeSubida((anterior) => ({ mensaje, vez: (anterior?.vez ?? 0) + 1 }))
  }

  async function alElegir(evento: ChangeEvent<HTMLInputElement>, requisitoId: string | undefined) {
    const archivo = evento.target.files?.[0]
    evento.target.value = '' // permite elegir otra vez el mismo archivo tras un error
    if (archivo === undefined) {
      return
    }
    if (archivo.size > TAMANO_MAXIMO) {
      mostrarError(textoDeArchivoDemasiadoGrande(archivo.name))
      return
    }
    setErrorDeSubida(undefined)
    setSubida({ nombre: archivo.name, porcentaje: 0, ...(requisitoId === undefined ? {} : { requisitoId }) })
    try {
      const adjunto = await subir(
        expedienteId,
        archivo,
        (porcentaje) => setSubida((actual) => (actual === undefined ? actual : { ...actual, porcentaje })),
        requisitoId,
      )
      setDocumentos((actuales) => [...actuales, { id: adjunto.id, nombre: adjunto.nombre, ...(requisitoId === undefined ? {} : { requisitoId }) }])
    } catch (fallo) {
      mostrarError(mensajeDe(fallo))
    } finally {
      setSubida(undefined)
    }
  }

  if (consulta.isPending) {
    return <Cargando texto="Cargando su expediente…" />
  }
  if (consulta.isError) {
    if (consulta.error instanceof ErrorDeApi && consulta.error.estado === 404) {
      return (
        <Aparte
          titulo="No encontramos este expediente"
          texto="Revise sus solicitudes en la casilla. Ahí están todos los expedientes que presentó."
          enlace="Ir a mi casilla"
          destino={RUTAS.administrado.casilla}
        />
      )
    }
    return <ErrorDeCarga error={consulta.error} alReintentar={() => void consulta.refetch()} />
  }

  if (subsanar.isSuccess) {
    return (
      <Aparte
        titulo="Recibimos su subsanación"
        texto="Su expediente volvió a revisión y el plazo de atención se reanudó."
        enlace="Ver el seguimiento"
        destino={rutaDelExpediente(expedienteId)}
      />
    )
  }

  const expediente = consulta.data
  const observacion = expediente.observacion
  if (expediente.estado !== 'observado' || observacion === undefined) {
    return (
      <Aparte
        titulo="Este expediente no tiene observaciones pendientes"
        texto="No hay nada que subsanar. Puede ver cómo avanza en su seguimiento."
        enlace="Ver el seguimiento"
        destino={rutaDelExpediente(expedienteId)}
      />
    )
  }
  if (observacion.vencida === true) {
    return (
      <Aparte
        titulo="El plazo para subsanar venció"
        texto={`${observacion.subsanarHasta === undefined ? 'El plazo terminó.' : `El plazo terminó el ${fechaYHoraDeLima(observacion.subsanarHasta)}`} La institución puede archivar el trámite como no presentado.`}
        enlace="Ir a mi casilla"
        destino={RUTAS.administrado.casilla}
      />
    )
  }

  const ocupado = subida !== undefined || subsanar.isPending
  const comentarioLimpio = comentario.trim()
  // Enmienda 19 (FR-292): un lugar por requisito observado que pide documento; si ninguno lo pide, uno general sin requisito.
  const conDocumento = (observacion.requisitosObservados ?? []).filter((requisito) => requisito.nombreDocumento !== undefined)
  const lugares: Lugar[] =
    conDocumento.length === 0 ? [{}] : conDocumento.map((requisito) => ({ requisitoId: requisito.clave, titulo: requisito.nombreDocumento }))
  const completo =
    conDocumento.length === 0
      ? documentos.length > 0
      : lugares.every((lugar) => documentos.some((documento) => documento.requisitoId === lugar.requisitoId))

  return (
    <div className="flex flex-col gap-4 py-4">
      <div>
        <h1 className="font-titulo text-2xl leading-snug">Subsanar la observación</h1>
        <p className="mt-1 text-base">{`Expediente ${expediente.numero}`}</p>
        {expediente.paraBeneficiario ? <p className="text-base">{`Para ${expediente.paraBeneficiario}`}</p> : null}
      </div>

      <section aria-label="Lo observado" className="flex flex-col gap-2 rounded-tarjeta border-2 border-lacre p-4">
        {observacion.motivo === undefined ? null : <p className="text-base">{observacion.motivo}</p>}
        <ul aria-label="Requisitos observados" className="list-disc pl-5 text-base">
          {(observacion.requisitos ?? []).map((requisito) => (
            <li key={requisito}>{requisito}</li>
          ))}
        </ul>
        {observacion.subsanarHasta === undefined ? null : (
          <p className="text-base font-semibold">{`Tiene hasta el ${fechaYHoraDeLima(observacion.subsanarHasta)} para subsanar.`}</p>
        )}
      </section>

      {errorDeSubida === undefined ? null : (
        <Aviso key={errorDeSubida.vez} tono="error">
          {errorDeSubida.mensaje}
        </Aviso>
      )}
      {subsanar.isError ? <Aviso tono="error">{mensajeDe(subsanar.error)}</Aviso> : null}

      <div className="flex flex-col gap-2">
        {lugares.map((lugar) => (
          <CampoDeCorreccion
            key={lugar.requisitoId ?? 'general'}
            lugar={lugar}
            documentos={documentos.filter((documento) => documento.requisitoId === lugar.requisitoId)}
            subida={subida?.requisitoId === lugar.requisitoId ? subida : undefined}
            ocupado={ocupado}
            alElegir={(evento, requisitoId) => void alElegir(evento, requisitoId)}
            alQuitar={(id) => setDocumentos((actuales) => actuales.filter((actual) => actual.id !== id))}
          />
        ))}
        <p className="text-sm text-tinta-suave">{TEXTO_DE_ARCHIVOS_ACEPTADOS}</p>
        {completo ? null : (
          <p className="text-sm text-tinta-suave">
            {conDocumento.length === 0 ? 'Adjunte al menos un documento corregido.' : 'Adjunte el documento corregido de cada requisito observado.'}
          </p>
        )}
      </div>

      <CampoDeTexto etiqueta="Comentario (opcional)" valor={comentario} alCambiar={setComentario} />

      <Boton
        anchoCompleto
        cargando={subsanar.isPending}
        disabled={!completo || subida !== undefined}
        onClick={() =>
          subsanar.mutate({
            expedienteId,
            adjuntoIds: documentos.map((documento) => documento.id),
            ...(comentarioLimpio === '' ? {} : { comentario: comentarioLimpio }),
          })
        }
      >
        {subsanar.isPending ? 'Enviando…' : 'Enviar subsanación'}
      </Boton>
    </div>
  )
}

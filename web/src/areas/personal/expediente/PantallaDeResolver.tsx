/*
 * Aprobar o denegar y firmar (pantalla 58, T305, bloque A de la enmienda 23; FR-246, FR-247, FR-302, FR-305, RNF-16, RNF-31). El
 * director revisa el último documento de respuesta y decide; al firmar queda registrada una firma electrónica simple con la huella
 * SHA-256 del documento, recalculada en ese momento. Denegar exige el motivo, que leerá el administrado. Sin documento no se puede
 * firmar y se ofrece devolver al área que lo envió. Al abrir un expediente ya firmado se muestra la firma comprobada contra el
 * documento guardado y, si ya no coincide, la posible alteración, que la API registra en la auditoría.
 */
import { useQueryClient } from '@tanstack/react-query'
import { ChevronLeft, CircleCheck, FileText } from 'lucide-react'
import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { Link, useNavigate } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { fechaDeLima, horaDeLima } from '../../../api/formatoDeFechas'
import {
  claveDelExpedienteDeGestion,
  useDevolverExpediente,
  useExpedienteDeGestion,
  useResolverExpediente,
  type AdjuntoDeGestion,
  type ExpedienteDeGestion,
} from '../../../api/gestion'
import { megabytes } from '../../../api/presentacion'
import { AnchoDePantalla, Aviso, Boton, CampoDeTexto } from '../../../componentes'
import { RUTAS, rutaDelExpedienteDeGestion } from '../../../rutas/areas'
import { mensajeDe } from '../../institucion/comunes'
import type { EstadoConAvisoDeGestion } from '../avisoDeGestion'
import { DialogoDeMotivo } from '../DialogoDeMotivo'
import { Cargando, enlaceDelDocumento, ErrorDeLaAccion, ErrorDelExpediente } from './comunes'
import { EtiquetaDeFirma } from './EtiquetaDeFirma'
type ClienteDeLaApi = typeof clienteDeApi
type Decision = 'aprobado' | 'denegado'
type FirmaDeGestion = NonNullable<ExpedienteDeGestion['firma']>

const RESULTADOS: Record<string, string> = { aprobado: 'Aprobado', denegado: 'Denegado' }

export interface PropiedadesDeResolver {
  cliente?: ClienteDeLaApi
  expedienteId: string
}

export function PantallaDeResolver({ cliente = clienteDeApi, expedienteId }: PropiedadesDeResolver) {
  const consulta = useExpedienteDeGestion(expedienteId, cliente)

  // RNF-31 (regla 4): un solo ancho de contenido, el de las pantallas de dos columnas (65 rem).
  return (
    <AnchoDePantalla ancho="catalogo">
      {consulta.isPending ? (
        <Cargando />
      ) : consulta.isError ? (
        <ErrorDelExpediente error={consulta.error} alReintentar={() => void consulta.refetch()} />
      ) : (
        <Contenido expediente={consulta.data} cliente={cliente} alActualizar={() => void consulta.refetch()} />
      )}
    </AnchoDePantalla>
  )
}

/** El documento de respuesta vigente: el último adjuntado, que es el que se firma (FR-234). */
function documentoVigente(adjuntos: readonly AdjuntoDeGestion[]): AdjuntoDeGestion | undefined {
  return adjuntos
    .filter((adjunto) => adjunto.rol === 'respuesta')
    .reduce<AdjuntoDeGestion | undefined>((ultimo, adjunto) => (ultimo === undefined || adjunto.subidoEn >= ultimo.subidoEn ? adjunto : ultimo), undefined)
}

/** El área que envió el expediente a aprobación, a la que se devuelve si falta el documento. */
function areaQueLoEnvio(expediente: ExpedienteDeGestion): string | undefined {
  return expediente.movimientos.filter((movimiento) => movimiento.accion === 'enviado_a_aprobacion').at(-1)?.desde
}

/** «04/12/2026, 10:12 a. m.», como en el lienzo. */
function fechaYHora(instante: string): string {
  return `${fechaDeLima(instante)}, ${horaDeLima(instante)}`
}

function Contenido({
  expediente,
  cliente,
  alActualizar,
}: {
  expediente: ExpedienteDeGestion
  cliente: ClienteDeLaApi
  alActualizar: () => void
}) {
  const consultas = useQueryClient()
  const navegar = useNavigate()
  const resolver = useResolverExpediente(cliente)
  const devolver = useDevolverExpediente(cliente)
  const [decision, setDecision] = useState<Decision>('aprobado')
  const [motivo, setMotivo] = useState('')
  const [faltaMotivo, setFaltaMotivo] = useState(false)
  const [faltaDocumento, setFaltaDocumento] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [firmado, setFirmado] = useState<ExpedienteDeGestion | null>(null)
  // T499 (FR-312): «Devolver al área anterior» devuelve para corregir y «Pedir complemento» pide un documento más.
  const [devolviendo, setDevolviendo] = useState<false | 'correccion' | 'complemento'>(false)
  const campoDelMotivo = useRef<HTMLTextAreaElement>(null)
  const tituloDelExito = useRef<HTMLHeadingElement>(null)

  // Al firmar el formulario desaparece: el foco pasa al mensaje para que se anuncie y no se pierda (RNF-16).
  useEffect(() => {
    if (firmado !== null) {
      tituloDelExito.current?.focus()
    }
  }, [firmado])

  const acciones = expediente.accionesPermitidas ?? []
  const firma = (firmado ?? expediente).firma
  const respuesta = documentoVigente(expediente.adjuntos)
  const area = areaQueLoEnvio(expediente)

  if (firma === undefined && !acciones.includes('resolver')) {
    return <NoEstaParaAprobacion expedienteId={expediente.id} />
  }

  function firmar(evento: FormEvent) {
    evento.preventDefault()
    setError(null)
    const motivoLimpio = motivo.trim()
    if (decision === 'denegado' && motivoLimpio === '') {
      setFaltaMotivo(true)
      campoDelMotivo.current?.focus()
      return
    }
    resolver.mutate(
      { expedienteId: expediente.id, versionEsperada: expediente.version, resultado: decision, motivo: motivoLimpio },
      {
        onSuccess: (nuevo) => {
          consultas.setQueryData(claveDelExpedienteDeGestion(expediente.id), nuevo)
          setFirmado(nuevo)
        },
        onError: (fallo) => {
          // Si el documento ya no está guardado la API no deja firmar: se explica igual que cuando falta.
          if (fallo instanceof ErrorDeApi && fallo.codigo === 'documento_de_respuesta_requerido') {
            setFaltaDocumento(true)
            return
          }
          setError(fallo)
        },
      },
    )
  }

  // Sin documento firmable la devolución nombra el área que lo envió; con documento es «Devolver al área anterior» (T499).
  const textoDeDevolver = area === undefined ? 'Devolver al área anterior' : `Devolver a ${area}`
  const textoDeDevolverAhora = respuesta === undefined || faltaDocumento ? textoDeDevolver : 'Devolver al área anterior'

  return (
    <div className="flex flex-col gap-6">
      <Link
        to={RUTAS.institucion.bandeja}
        className="inline-flex min-h-11 w-fit items-center gap-1 text-base text-lacre no-underline hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
      >
        <ChevronLeft aria-hidden="true" className="size-5 shrink-0" />
        Volver a mi bandeja
      </Link>

      <Encabezado expediente={expediente} />

      {error === null ? null : (
        <ErrorDeLaAccion
          error={error}
          alActualizar={() => {
            setError(null)
            alActualizar()
          }}
        />
      )}

      {firma !== undefined ? (
        <>
          {firmado === null ? null : (
            <Aviso tono="exito">
              <h2 ref={tituloDelExito} tabIndex={-1} className="font-semibold focus-visible:outline-2 focus-visible:outline-tinta-sepia">
                Resuelto y firmado
              </h2>
              <p>{`El expediente quedó resuelto (${firma.resultado ?? ''}). Ya se puede notificar al administrado.`}</p>
            </Aviso>
          )}
          {firma.documentoIntegro === false ? <PosibleAlteracion /> : null}
          <FirmaComprobada firma={firma} />
          <div className="flex flex-wrap gap-3">
            {firmado === null ? null : (
              <Boton asChild>
                <Link to={RUTAS.institucion.bandeja}>Volver a mi bandeja</Link>
              </Boton>
            )}
            <Boton variante="secundario" asChild>
              <Link to={rutaDelExpedienteDeGestion(expediente.id)}>Ver la hoja de ruta</Link>
            </Boton>
          </div>
        </>
      ) : respuesta === undefined || faltaDocumento ? (
        <div className="flex flex-col items-start gap-4">
          <Aviso tono="error">
            <p className="font-semibold">No se puede firmar todavía</p>
            <p>
              {`Falta el documento de respuesta. Devuelva el expediente ${area === undefined ? 'al área anterior' : `a ${area}`} para que lo adjunte. Sin documento no se puede aprobar ni denegar.`}
            </p>
          </Aviso>
          {acciones.includes('devolver') ? (
            <Boton
              variante="devolucion"
              onClick={() => {
                devolver.reset()
                setDevolviendo('correccion')
              }}
            >
              {textoDeDevolver}
            </Boton>
          ) : null}
        </div>
      ) : (
        <div className="grid items-start gap-5 lg:grid-cols-2">
          <DocumentoDeRespuesta expedienteId={expediente.id} documento={respuesta} />

          <section aria-labelledby="titulo-decision" className="rounded-tarjeta border border-filete bg-papel-claro p-4">
            <h2 id="titulo-decision" className="font-titulo text-lg">
              Su decisión
            </h2>
            <form onSubmit={firmar} noValidate className="mt-3 flex flex-col gap-4">
              <fieldset className="flex flex-col">
                <legend className="mb-1 text-base font-semibold">¿Qué resuelve?</legend>
                {(['aprobado', 'denegado'] as const).map((opcion) => (
                  <label key={opcion} className="flex min-h-11 items-center gap-2.5 text-base">
                    <input
                      type="radio"
                      name="decision"
                      checked={decision === opcion}
                      onChange={() => {
                        setDecision(opcion)
                        setFaltaMotivo(false)
                      }}
                      className="size-5 accent-lacre"
                    />
                    {opcion === 'aprobado' ? 'Aprobar' : 'Denegar'}
                  </label>
                ))}
              </fieldset>

              {decision === 'denegado' ? (
                <CampoDeTexto
                  etiqueta="Motivo de la denegación"
                  ayuda="El administrado leerá este motivo en su notificación."
                  valor={motivo}
                  alCambiar={(valor) => {
                    setMotivo(valor)
                    setFaltaMotivo(false)
                  }}
                  requerido
                  error={faltaMotivo ? 'Escriba el motivo de la denegación.' : undefined}
                  referencia={campoDelMotivo}
                />
              ) : null}

              <p className="text-sm leading-relaxed">
                Al firmar quedan registrados quién resolvió, cuándo y la huella SHA-256 del documento. Es una firma electrónica simple, no
                una firma digital con certificado acreditado.
              </p>

              <div>
                <Boton type="submit" cargando={resolver.isPending}>
                  {resolver.isPending ? 'Firmando…' : 'Firmar y resolver'}
                </Boton>
              </div>
            </form>
            {acciones.includes('devolver') ? (
              <div className="mt-4 flex flex-wrap gap-3 border-t border-filete pt-4">
                <Boton
                  variante="devolucion"
                  onClick={() => {
                    devolver.reset()
                    setDevolviendo('correccion')
                  }}
                >
                  Devolver al área anterior
                </Boton>
                <Boton
                  variante="secundario"
                  onClick={() => {
                    devolver.reset()
                    setDevolviendo('complemento')
                  }}
                >
                  Pedir complemento
                </Boton>
              </div>
            ) : null}
          </section>
        </div>
      )}

      {devolviendo !== false ? (
        <DialogoDeMotivo
          titulo={devolviendo === 'complemento' ? 'Pedir complemento' : textoDeDevolverAhora}
          accion={devolviendo === 'complemento' ? 'Enviar el pedido' : 'Devolver'}
          enviando={devolver.isPending}
          error={devolver.isError ? mensajeDe(devolver.error) : null}
          alConfirmar={(motivoDeDevolucion) =>
            devolver.mutate(
              { expedienteId: expediente.id, versionEsperada: expediente.version, motivo: motivoDeDevolucion, tipo: devolviendo },
              {
                onSuccess: () => {
                  const aviso =
                    devolviendo === 'complemento'
                      ? `Pidió un complemento para el expediente ${expediente.numero} al área anterior.`
                      : `Devolvió el expediente ${expediente.numero} ${area === undefined ? 'al área anterior' : `a ${area}`}.`
                  void navegar(RUTAS.institucion.bandeja, { state: { avisoDeGestion: aviso } satisfies EstadoConAvisoDeGestion })
                },
              },
            )
          }
          alCerrar={() => setDevolviendo(false)}
        />
      ) : null}
    </div>
  )
}

/** Título y la línea del expediente, sin dos puntos, con el número sin partirse (RNF-31, regla 11). */
function Encabezado({ expediente }: { expediente: ExpedienteDeGestion }) {
  const partes = [
    expediente.tramite,
    expediente.solicitante.nombres === undefined ? undefined : `Solicitante ${expediente.solicitante.nombres}`,
    expediente.beneficiario.relacion === 'propio' || expediente.beneficiario.nombres === undefined
      ? undefined
      : `Estudiante ${expediente.beneficiario.nombres}`,
  ].filter((parte): parte is string => parte !== undefined && parte !== '')

  return (
    <div>
      <h1 className="font-titulo text-2xl leading-snug">Aprobar o denegar y firmar</h1>
      <p className="mt-1.5 text-base text-tinta-suave">
        <span className="whitespace-nowrap">{expediente.numero}</span>
        {partes.map((parte) => ` · ${parte}`).join('')}
      </p>
    </div>
  )
}

function DocumentoDeRespuesta({ expedienteId, documento }: { expedienteId: string; documento: AdjuntoDeGestion }) {
  return (
    <section aria-labelledby="titulo-documento" className="flex flex-col gap-3 rounded-tarjeta border border-filete bg-papel-claro p-4">
      <h2 id="titulo-documento" className="font-titulo text-lg">
        Documento resultado
      </h2>
      <div className="flex flex-wrap items-center gap-3 rounded-tarjeta bg-papel-viejo px-3.5 py-3">
        <FileText aria-hidden="true" className="size-7 shrink-0" />
        <div className="min-w-0 flex-1">
          <p className="break-all text-base font-semibold">{documento.nombre}</p>
          <p className="text-sm text-tinta-suave">
            {`${documento.tipoContenido.toUpperCase()} · ${megabytes(documento.tamanoBytes)} · adjuntado el ${fechaYHora(documento.subidoEn)}`}
          </p>
        </div>
        <Boton variante="secundario" asChild>
          {/* FR-289: se abre en la misma pestaña, como los demás documentos del expediente; nunca en una ventana nueva. */}
          <a href={enlaceDelDocumento(expedienteId, documento.id)} aria-label={`Abrir documento ${documento.nombre}`}>
            Abrir documento
          </a>
        </Boton>
      </div>
      {documento.sha256 === undefined ? null : (
        <div>
          <p className="text-sm uppercase tracking-wide text-tinta-suave">Huella SHA-256 del documento</p>
          <p className="mt-1 break-all font-mono text-sm">{documento.sha256}</p>
        </div>
      )}
    </section>
  )
}

/** La firma comprobada contra el documento guardado (FR-246, FR-305): con la verificación, o con las dos huellas si ya no coincide. */
function FirmaComprobada({ firma }: { firma: FirmaDeGestion }) {
  const filas: [string, ReactNode][] = [
    ['Firmó', firma.firmante],
    ['Cuándo', firma.firmadoEn === undefined ? undefined : fechaYHora(firma.firmadoEn)],
    ['Resultado', firma.resultado === undefined ? undefined : (RESULTADOS[firma.resultado] ?? firma.resultado)],
  ]
  if (firma.documentoIntegro === false) {
    filas.push(['Huella firmada', <Huella key="firmada" valor={firma.sha256} />])
    filas.push(['Huella actual', firma.sha256Actual === undefined ? 'No se encontró el documento guardado' : <Huella key="actual" valor={firma.sha256Actual} />])
  } else {
    filas.push(['Huella SHA-256', <Huella key="firmada" valor={firma.sha256} />])
    filas.push([
      'Verificación',
      <span key="verificacion" className="inline-flex items-center gap-1.5">
        El documento guardado coincide con la firma
        <CircleCheck aria-hidden="true" className="size-4 shrink-0 text-cuero-verde" />
      </span>,
    ])
  }

  return (
    <section aria-labelledby="titulo-firma" className="rounded-tarjeta border border-filete bg-papel-claro p-4">
      <h2 id="titulo-firma" className="font-titulo text-lg">
        Firma electrónica simple
      </h2>
      {firma.etiqueta === undefined ? null : (
        <div className="mt-2">
          <EtiquetaDeFirma etiqueta={firma.etiqueta} />
        </div>
      )}      <dl className="mt-2 grid grid-cols-[max-content_1fr] gap-x-3.5 gap-y-2 text-base">
        {filas.map(([etiqueta, valor]) => (
          <div key={etiqueta} className="contents">
            <dt className="text-tinta-suave">{etiqueta}</dt>
            <dd className="min-w-0 font-semibold">{valor ?? '—'}</dd>
          </div>
        ))}
      </dl>
    </section>
  )
}

function Huella({ valor }: { valor: string | undefined }) {
  return <span className="break-all font-mono text-sm">{valor ?? '—'}</span>
}

/** El documento guardado ya no coincide con la firma (escenario 9 de la historia 6); la API ya lo registró en la auditoría. */
function PosibleAlteracion() {
  return (
    <Aviso tono="error">
      <p className="font-semibold">Posible alteración del documento</p>
      <p>
        El documento guardado ya no coincide con la huella registrada en la firma. Puede haber sido modificado. El hecho quedó registrado en
        la auditoría. No use este documento y avise a la administración de la institución.
      </p>
    </Aviso>
  )
}

/** Un expediente que no está para aprobación y aún no tiene firma: otra persona lo devolvió o todavía no llegó a dirección. */
function NoEstaParaAprobacion({ expedienteId }: { expedienteId: string }) {
  return (
    <div className="flex flex-col gap-3">
      <h1 className="font-titulo text-2xl leading-snug">Este expediente no está para aprobación</h1>
      <p className="text-base">Puede que otra persona lo haya devuelto o que todavía no llegue a dirección. Abra el expediente para ver su estado actual.</p>
      <Link to={rutaDelExpedienteDeGestion(expedienteId)} className="inline-block min-h-11 py-2.5 text-base underline">
        Ver el expediente
      </Link>
    </div>
  )
}

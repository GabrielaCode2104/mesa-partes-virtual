/*
 * Expediente y hoja de ruta para el personal (pantalla 55, T292, FR-228 a FR-240, FR-243, FR-266). Muestra a quien presentó y al
 * estudiante, el plazo, la ruta sugerida, la hoja de ruta, los documentos y la observación vigente, y ofrece solo las acciones que
 * la API permite al rol según el estado. Verificar y observar se hacen en sus propias pantallas, a las que lleva «Verificar los
 * requisitos». Cada acción envía la versión que vio la persona y, si otra persona cambió el expediente, lo explica (FR-238). Desde
 * T448 y T447 lleva a la pantalla 58 («Revisar y firmar») y a la 59 («Notificar al administrado» o «Ver la notificación»), devuelve
 * un resuelto para corregir la respuesta y archiva un notificado con su motivo (enmienda 23).
 */
import { useQueryClient } from '@tanstack/react-query'
import { useState, type ChangeEvent } from 'react'
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { fechaDeLima, fechaYHoraDeLima } from '../../../api/formatoDeFechas'
import {
  claveDelExpedienteDeGestion,
  subirDocumentoInternoDelExpediente,
  subirRespuestaDelExpediente,
  useArchivarExpediente,
  useDevolverExpediente,
  useEnviarAAprobacion,
  useExpedienteDeGestion,
  useTomarExpediente,
  type AdjuntoDeGestion,
  type ExpedienteDeGestion,
  type SubirDocumentoInterno,
  type SubirRespuesta,
} from '../../../api/gestion'
import { megabytes } from '../../../api/presentacion'
import { Aviso, Boton, Sello, SelectorDeArchivo } from '../../../componentes'
import { rutaDeNotificar, rutaDeResolver, rutaDeVerificarYDerivar } from '../../../rutas/areas'
import { mensajeDe } from '../../institucion/comunes'
import { DialogoDeMotivo } from '../DialogoDeMotivo'
import {
  Cargando,
  enlaceDelDocumento,
  ErrorDeLaAccion,
  ErrorDelExpediente,
  textoDeLaAccionDeLaRuta,
  textoDelEstadoDeGestion,
  textoDelMovimiento,
} from './comunes'
import { DarVistoBueno } from './DarVistoBueno'
import { EtiquetaDeFirma } from './EtiquetaDeFirma'
import { LegajoDelExpediente } from './LegajoDelExpediente'

export type { SubirRespuesta } from '../../../api/gestion'

type ClienteDeLaApi = typeof clienteDeApi

const RELACIONES: Record<string, string> = { propio: 'Trámite propio', padre: 'Padre', madre: 'Madre', apoderado: 'Apoderado' }
const SITUACIONES: Record<string, string> = { estudiante: 'Estudiante', exalumno: 'Exalumno' }

const TEXTOS_DEL_PASO: Record<string, string> = { hecho: 'Completado', actual: 'En curso', pendiente: 'Pendiente' }

export interface PropiedadesDelExpedienteDeGestion {
  cliente?: ClienteDeLaApi
  expedienteId: string
  /** Sube la respuesta en PDF; las pruebas pasan una simulada. */
  subirRespuesta?: SubirRespuesta
  /** Sube un documento interno (T498); las pruebas pasan una simulada. */
  subirDocumentoInterno?: SubirDocumentoInterno
}

export function PantallaDeExpedienteDeGestion({
  cliente = clienteDeApi,
  expedienteId,
  subirRespuesta = subirRespuestaDelExpediente,
  subirDocumentoInterno = subirDocumentoInternoDelExpediente,
}: PropiedadesDelExpedienteDeGestion) {
  const consulta = useExpedienteDeGestion(expedienteId, cliente)

  if (consulta.isPending) {
    return <Cargando />
  }
  if (consulta.isError) {
    return <ErrorDelExpediente error={consulta.error} alReintentar={() => void consulta.refetch()} />
  }
  return (
    <Contenido
      expediente={consulta.data}
      cliente={cliente}
      subirRespuesta={subirRespuesta}
      subirDocumentoInterno={subirDocumentoInterno}
      alActualizar={() => void consulta.refetch()}
    />
  )
}

/** Estados en que una oficina puede adjuntar documentos internos (FR-311), los mismos que acepta la API. */
const ESTADOS_CON_DOCUMENTOS_INTERNOS = new Set(['en_revision', 'derivado', 'en_atencion', 'para_aprobacion'])

type Dialogo = 'devolver' | 'archivar' | 'archivar_notificado' | null

function Contenido({
  expediente,
  cliente,
  subirRespuesta,
  subirDocumentoInterno,
  alActualizar,
}: {
  expediente: ExpedienteDeGestion
  cliente: ClienteDeLaApi
  subirRespuesta: SubirRespuesta
  subirDocumentoInterno: SubirDocumentoInterno
  alActualizar: () => void
}) {
  const consultas = useQueryClient()
  const tomar = useTomarExpediente(cliente)
  const devolver = useDevolverExpediente(cliente)
  const enviar = useEnviarAAprobacion(cliente)
  const archivar = useArchivarExpediente(cliente)
  const [aviso, setAviso] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [dialogo, setDialogo] = useState<Dialogo>(null)
  const [errorDeLaRespuesta, setErrorDeLaRespuesta] = useState<string | null>(null)
  const [subiendo, setSubiendo] = useState(false)

  const acciones = expediente.accionesPermitidas ?? []
  const respuesta = expediente.adjuntos.find((adjunto) => adjunto.rol === 'respuesta')
  const accionDelPasoActual = expediente.ruta.find((paso) => paso.estado === 'actual')?.accion
  const archivable = acciones.includes('archivar_no_presentado') && expediente.observacion?.vencida === true
  const ofrece = {
    verificar: acciones.includes('verificar_y_derivar'),
    resolver: acciones.includes('resolver'),
    // T447 (enmienda 23, FR-303): notificar el resuelto, ver la notificación y archivar el notificado con su motivo.
    notificar: acciones.includes('notificar') && expediente.estado === 'resuelto',
    verNotificacion: expediente.notificacion !== undefined,
    tomar: acciones.includes('tomar'),
    devolver: acciones.includes('devolver'),
    // T499 (FR-313, FR-314): el visto bueno es la acción de un paso de visto bueno y enviar a aprobación, la del paso aprobar y firmar.
    vistoBueno: acciones.includes('derivar') && expediente.estado === 'en_atencion' && accionDelPasoActual === 'revisar_visto_bueno',
    enviar: acciones.includes('enviar_a_aprobacion') && accionDelPasoActual === 'aprobar_firmar',
    archivar: archivable,
    archivarNotificado: acciones.includes('archivar') && expediente.estado === 'notificado',
  }
  const hayAcciones = Object.values(ofrece).some(Boolean)
  // Enmienda 32 (FR-318): firmada la respuesta ya no se devuelve; el botón queda deshabilitado y dice por qué.
  const respuestaFirmada = expediente.estado === 'resuelto'
  const textoDeDevolver = 'Devolver al área anterior'

  /** Con la respuesta de la acción el expediente queda al día sin volver a pedirlo, y las bandejas ya se invalidaron. */
  function alTerminar(mensaje: string) {
    return (nuevo: ExpedienteDeGestion) => {
      consultas.setQueryData(claveDelExpedienteDeGestion(expediente.id), nuevo)
      setAviso(mensaje)
      setError(null)
      setDialogo(null)
    }
  }

  function actualizar() {
    setError(null)
    setAviso(null)
    alActualizar()
  }

  function tomarElExpediente() {
    setAviso(null)
    setError(null)
    tomar.mutate(
      { expedienteId: expediente.id, versionEsperada: expediente.version },
      { onSuccess: alTerminar(`Tomó el expediente ${expediente.numero}.`), onError: setError },
    )
  }

  function enviarAAprobacion() {
    setAviso(null)
    setError(null)
    enviar.mutate(
      { expedienteId: expediente.id, versionEsperada: expediente.version },
      { onSuccess: alTerminar(`Envió el expediente ${expediente.numero} a aprobación.`), onError: setError },
    )
  }

  async function adjuntarLaRespuesta(evento: ChangeEvent<HTMLInputElement>) {
    const archivo = evento.target.files?.[0]
    evento.target.value = ''
    if (archivo === undefined) {
      return
    }
    setAviso(null)
    setError(null)
    if (archivo.type !== 'application/pdf') {
      // Al elegir un archivo el navegador devuelve el foco al campo después del evento: el aviso se muestra un instante
      // después para que sea él quien reciba el foco (RNF-16).
      await Promise.resolve()
      setErrorDeLaRespuesta('Solo se permite un archivo PDF.')
      return
    }
    setErrorDeLaRespuesta(null)
    setSubiendo(true)
    try {
      await subirRespuesta(expediente.id, archivo, expediente.version)
      await consultas.invalidateQueries({ queryKey: claveDelExpedienteDeGestion(expediente.id) })
    } catch (fallo) {
      setErrorDeLaRespuesta(mensajeDe(fallo))
    } finally {
      setSubiendo(false)
    }
  }

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="font-titulo text-2xl leading-snug">{`Expediente ${expediente.numero}`}</h1>
          {expediente.tramite === undefined ? null : <p className="mt-1 text-base">{expediente.tramite}</p>}
        </div>
        <Sello tono={expediente.estado === 'observado' || expediente.estado === 'archivado' ? 'aviso' : 'positivo'}>
          {textoDelEstadoDeGestion(expediente.estado)}
        </Sello>
      </div>

      {aviso === null ? null : <Aviso tono="exito">{aviso}</Aviso>}
      {error === null ? null : <ErrorDeLaAccion error={error} alActualizar={actualizar} />}

      <div className="grid gap-4 md:grid-cols-2">
        <Persona titulo="Solicitante" nombres={expediente.solicitante.nombres} dni={expediente.solicitante.dniOculto} />
        <Persona
          titulo="Estudiante"
          nombres={expediente.beneficiario.nombres}
          dni={expediente.beneficiario.dniOculto}
          detalles={[
            expediente.beneficiario.situacion === undefined ? undefined : (SITUACIONES[expediente.beneficiario.situacion] ?? expediente.beneficiario.situacion),
            expediente.beneficiario.gradoOAnioEgreso,
            expediente.beneficiario.relacion === undefined ? undefined : RELACIONES[expediente.beneficiario.relacion],
          ]}
        />
      </div>

      <PlazoDelExpediente expediente={expediente} />

      {expediente.observacion === undefined ? null : <ObservacionVigente observacion={expediente.observacion} />}

      <section aria-labelledby="titulo-ruta" className="flex flex-col gap-2">
        <h2 id="titulo-ruta" className="font-titulo text-xl">
          Ruta sugerida
        </h2>
        <ol aria-label="Ruta sugerida" className="flex flex-col gap-2">
          {expediente.ruta.map((paso, indice) => (
            <li
              key={`${paso.areaId ?? paso.area}-${indice}`}
              aria-current={paso.estado === 'actual' ? 'step' : undefined}
              className="flex flex-wrap items-baseline gap-x-3 rounded-control border border-filete px-3 py-2"
            >
              <span className="font-semibold">{paso.area}</span>
              {paso.accion === undefined ? null : <span className="text-tinta-suave">{textoDeLaAccionDeLaRuta(paso.accion)}</span>}
              {paso.estado === undefined ? null : <span className="text-sm">{TEXTOS_DEL_PASO[paso.estado]}</span>}
            </li>
          ))}
        </ol>
      </section>

      <section aria-labelledby="titulo-hoja" className="flex flex-col gap-2">
        <h2 id="titulo-hoja" className="font-titulo text-xl">
          Hoja de ruta
        </h2>
        <ol aria-label="Hoja de ruta" className="flex flex-col gap-3">
          {expediente.movimientos.map((movimiento) => (
            <li key={movimiento.secuencia} className="rounded-control border border-filete px-3 py-2">
              <p className="font-semibold">{textoDelMovimiento(movimiento.accion)}</p>
              <p className="text-sm text-tinta-suave">
                {[movimiento.actor, fechaYHoraDeLima(movimiento.creadoEn)].filter((parte) => parte !== undefined).join(' · ')}
              </p>
              {movimiento.desde !== undefined && movimiento.hacia !== undefined ? (
                <p className="text-base">{`De ${movimiento.desde} a ${movimiento.hacia}`}</p>
              ) : null}
              {movimiento.esDesvio === true ? <p className="text-base font-semibold text-lacre">Desvío de la ruta sugerida</p> : null}
              {movimiento.comentario === undefined ? null : <p className="text-base">{movimiento.comentario}</p>}
              {/* T500 (FR-326): el evento «Firmado» lleva la etiqueta de la firma, congelada al firmar. */}
              {movimiento.accion === 'resuelto' && expediente.firma?.etiqueta !== undefined ? (
                <div className="mt-2">
                  <EtiquetaDeFirma etiqueta={expediente.firma.etiqueta} />
                </div>
              ) : null}              {/* Enmienda 19 (FR-292): lo observado y los documentos con que se subsanó. */}
              {movimiento.requisitosObservados === undefined || movimiento.requisitosObservados.length === 0 ? null : (
                <ul aria-label="Requisitos observados" className="list-disc pl-5 text-base">
                  {movimiento.requisitosObservados.map((requisito) => (
                    <li key={requisito}>{requisito}</li>
                  ))}
                </ul>
              )}
              {movimiento.adjuntos === undefined || movimiento.adjuntos.length === 0 ? null : (
                <ul aria-label="Documentos de la subsanación" className="flex flex-col gap-1 text-base">
                  {movimiento.adjuntos.map((id) => (
                    <li key={id}>
                      <a href={enlaceDelDocumento(expediente.id, id)} className="underline">
                        {expediente.adjuntos.find((adjunto) => adjunto.id === id)?.nombre ?? 'Documento corregido'}
                      </a>
                    </li>
                  ))}
                </ul>
              )}
            </li>
          ))}
        </ol>
      </section>

      {/* T498 (FR-308): con el legajo, los documentos van agrupados; sin él (sin acceso) queda la lista simple. */}
      {expediente.legajo === undefined || expediente.legajo === null ? (
        <Documentos expedienteId={expediente.id} adjuntos={expediente.adjuntos} />
      ) : (
        <LegajoDelExpediente
          expedienteId={expediente.id}
          legajo={expediente.legajo}
          version={expediente.version}
          // La API no dice si la oficina tiene el expediente; sin acciones permitidas no lo tiene (FR-311).
          puedeAdjuntar={ESTADOS_CON_DOCUMENTOS_INTERNOS.has(expediente.estado) && acciones.length > 0}
          subirDocumentoInterno={subirDocumentoInterno}
          alSubir={() => void consultas.invalidateQueries({ queryKey: claveDelExpedienteDeGestion(expediente.id) })}
        />
      )}

      <section aria-labelledby="titulo-acciones" className="flex flex-col gap-4">
        <h2 id="titulo-acciones" className="font-titulo text-xl">
          Acciones
        </h2>
        {hayAcciones ? null : <p className="text-base">No tiene acciones disponibles para este expediente.</p>}

        {ofrece.verificar ? (
          <div>
            <Boton asChild>
              <Link to={rutaDeVerificarYDerivar(expediente.id)}>Verificar los requisitos</Link>
            </Boton>
          </div>
        ) : null}

        {/* T448 (FR-246): la decisión y la firma se hacen en la pantalla 58, que se abre en la misma pestaña (FR-289). */}
        {ofrece.resolver ? (
          <div>
            <Boton asChild>
              <Link to={rutaDeResolver(expediente.id)}>Revisar y firmar</Link>
            </Boton>
          </div>
        ) : null}

        {/* La pantalla 59 se abre en la misma pestaña (FR-289), para notificar o para ver la notificación y sus avisos (FR-306). */}
        {ofrece.notificar ? (
          <div>
            <Boton asChild>
              <Link to={rutaDeNotificar(expediente.id)}>Notificar al administrado</Link>
            </Boton>
          </div>
        ) : ofrece.verNotificacion ? (
          <div>
            <Boton asChild variante="secundario">
              <Link to={rutaDeNotificar(expediente.id)}>Ver la notificación</Link>
            </Boton>
          </div>
        ) : null}

        {ofrece.enviar ? (
          // T518 (FR-329): esta zona es la del documento resultado, el único que recibe el administrado; la de documentos internos
          // está en el legajo y dice que no se entrega.
          <div role="group" aria-label="Adjuntar el documento resultado" className="flex flex-col gap-2">
            <p className="text-base font-semibold">Adjuntar el documento resultado (PDF)</p>
            <p className="text-sm text-tinta-suave">Es el único documento que recibe el administrado. Lo emite Dirección y se firma.</p>
            <SelectorDeArchivo
              id="respuesta-pdf"
              etiqueta="Adjuntar el documento resultado (PDF)"
              accept="application/pdf"
              disabled={subiendo}
              onChange={(evento) => void adjuntarLaRespuesta(evento)}
            />
            {errorDeLaRespuesta === null ? null : <Aviso tono="error">{errorDeLaRespuesta}</Aviso>}
            {respuesta === undefined ? <p className="text-sm text-tinta-suave">Adjunte primero el documento resultado en PDF.</p> : null}
          </div>
        ) : null}

        {ofrece.vistoBueno ? (
          <DarVistoBueno
            cliente={cliente}
            expediente={expediente}
            alTerminar={(mensaje, nuevo) => alTerminar(mensaje)(nuevo)}
            alFallar={setError}
          />
        ) : null}

        <div className="flex flex-wrap gap-3">
          {ofrece.tomar ? (
            <Boton cargando={tomar.isPending} onClick={tomarElExpediente}>
              Tomar el expediente
            </Boton>
          ) : null}
          {ofrece.enviar ? (
            <Boton cargando={enviar.isPending} disabled={respuesta === undefined || subiendo} onClick={enviarAAprobacion}>
              Enviar a aprobación
            </Boton>
          ) : null}
          {respuestaFirmada ? (
            <Boton variante="devolucion" razonDeshabilitado="La respuesta ya está firmada y no puede devolverse.">
              {textoDeDevolver}
            </Boton>
          ) : null}
          {ofrece.devolver && !respuestaFirmada ? (
            <Boton
              variante="devolucion"
              onClick={() => {
                devolver.reset()
                setDialogo('devolver')
              }}
            >
              {textoDeDevolver}
            </Boton>
          ) : null}
          {ofrece.archivarNotificado ? (
            <Boton
              variante="secundario"
              onClick={() => {
                archivar.reset()
                setDialogo('archivar_notificado')
              }}
            >
              Archivar el expediente
            </Boton>
          ) : null}
          {ofrece.archivar ? (
            <Boton
              variante="secundario"
              onClick={() => {
                archivar.reset()
                setDialogo('archivar')
              }}
            >
              Archivar como no presentado
            </Boton>
          ) : null}
        </div>
      </section>

      {dialogo === 'devolver' ? (
        <DialogoDeMotivo
          titulo={textoDeDevolver}
          accion="Devolver"
          enviando={devolver.isPending}
          error={devolver.isError ? mensajeDe(devolver.error) : null}
          alConfirmar={(motivo) =>
            devolver.mutate(
              { expedienteId: expediente.id, versionEsperada: expediente.version, motivo },
              {
                onSuccess: alTerminar(
                  `Devolvió el expediente ${expediente.numero} al área anterior.`,
                ),
              },
            )
          }
          alCerrar={() => setDialogo(null)}
        />
      ) : null}
      {dialogo === 'archivar_notificado' ? (
        <DialogoDeMotivo
          titulo="Archivar el expediente"
          accion="Archivar"
          enviando={archivar.isPending}
          error={archivar.isError ? mensajeDe(archivar.error) : null}
          alConfirmar={(motivo) =>
            archivar.mutate(
              { expedienteId: expediente.id, versionEsperada: expediente.version, motivo },
              { onSuccess: alTerminar(`Archivó el expediente ${expediente.numero}.`) },
            )
          }
          alCerrar={() => setDialogo(null)}
        />
      ) : null}
      {dialogo === 'archivar' ? (
        <DialogoDeMotivo
          titulo="Archivar como no presentado"
          accion="Archivar"
          enviando={archivar.isPending}
          error={archivar.isError ? mensajeDe(archivar.error) : null}
          alConfirmar={(motivo) =>
            archivar.mutate(
              { expedienteId: expediente.id, versionEsperada: expediente.version, motivo },
              { onSuccess: alTerminar(`Archivó el expediente ${expediente.numero} como no presentado.`) },
            )
          }
          alCerrar={() => setDialogo(null)}
        />
      ) : null}
    </div>
  )
}

function Persona({
  titulo,
  nombres,
  dni,
  detalles = [],
}: {
  titulo: string
  nombres: string | undefined
  dni: string | undefined
  detalles?: (string | undefined)[]
}) {
  return (
    <div role="group" aria-label={titulo} className="rounded-tarjeta border border-filete p-4">
      <p className="text-sm font-semibold uppercase tracking-wide text-tinta-suave" aria-hidden="true">
        {titulo}
      </p>
      {nombres === undefined ? null : <p className="mt-1 text-base font-semibold">{nombres}</p>}
      {dni === undefined ? null : <p className="text-base">{`DNI ${dni}`}</p>}
      {detalles
        .filter((detalle): detalle is string => detalle !== undefined)
        .map((detalle) => (
          <p key={detalle} className="text-base">
            {detalle}
          </p>
        ))}
    </div>
  )
}

function PlazoDelExpediente({ expediente }: { expediente: ExpedienteDeGestion }) {
  if (expediente.plazoSuspendido === true) {
    const dias = expediente.diasHabilesRestantes
    const texto =
      dias === undefined
        ? 'El plazo está suspendido.'
        : `El plazo está suspendido. ${dias === 1 ? 'Queda 1 día hábil.' : `Quedan ${dias} días hábiles.`}`
    return <p className="text-base">{texto}</p>
  }
  return expediente.venceEn === undefined ? null : <p className="text-base">{`Plazo de atención hasta el ${fechaDeLima(expediente.venceEn)}`}</p>
}

function ObservacionVigente({ observacion }: { observacion: NonNullable<ExpedienteDeGestion['observacion']> }) {
  return (
    <section aria-labelledby="titulo-observacion" className="flex flex-col gap-2 rounded-tarjeta border-2 border-lacre p-4">
      <h2 id="titulo-observacion" className="font-titulo text-xl">
        Observación vigente
      </h2>
      <p className="text-base">{observacion.motivo}</p>
      <ul className="list-disc pl-5 text-base">
        {observacion.requisitos.map((requisito) => (
          <li key={requisito}>{requisito}</li>
        ))}
      </ul>
      <p className="text-base font-semibold">
        {observacion.vencida
          ? `La subsanación venció el ${fechaYHoraDeLima(observacion.subsanarHasta)}`
          : `Subsanar hasta el ${fechaYHoraDeLima(observacion.subsanarHasta)}`}
      </p>
      {/* T409 (enmienda 20, FR-294): cuándo surte efecto la notificación de la observación en la casilla del solicitante. */}
      {observacion.surteEfectoEn ? (
        <p className="text-sm text-tinta-suave">{`La notificación surte efecto el ${fechaYHoraDeLima(observacion.surteEfectoEn)}`}</p>
      ) : null}
    </section>
  )
}

function Documentos({ expedienteId, adjuntos }: { expedienteId: string; adjuntos: readonly AdjuntoDeGestion[] }) {
  if (adjuntos.length === 0) {
    return null
  }
  return (
    <section aria-labelledby="titulo-documentos" className="flex flex-col gap-2">
      <h2 id="titulo-documentos" className="font-titulo text-xl">
        Documentos
      </h2>
      <ul className="flex flex-col gap-2">
        {adjuntos.map((adjunto) => (
          <li key={adjunto.id} className="flex flex-wrap items-baseline gap-x-3 rounded-control border border-filete px-3 py-2">
            <a href={enlaceDelDocumento(expedienteId, adjunto.id)} className="underline">
              {adjunto.nombre}
            </a>
            <span className="text-sm text-tinta-suave">{megabytes(adjunto.tamanoBytes)}</span>
            {adjunto.reemplazado === true ? <span className="text-sm font-semibold text-tinta-suave">Reemplazado</span> : null}
            {adjunto.rol === 'respuesta' && adjunto.sha256 !== undefined ? (
              <span className="w-full break-all text-sm text-tinta-suave">{`Huella SHA-256 ${adjunto.sha256}`}</span>
            ) : null}
          </li>
        ))}
      </ul>
    </section>
  )
}

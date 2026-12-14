/*
 * Notificar la respuesta (pantalla 59, T447, bloque B de la enmienda 23; FR-248 a FR-251, FR-303 a FR-306, RNF-16, RNF-31). Mesa de
 * partes o el responsable del área actual deposita la respuesta firmada en la casilla del solicitante, con su constancia y los avisos
 * por correo y, solo con el canal SMS encendido y un celular verificado, por SMS (enmienda 30). La pantalla dice si es dentro o fuera del horario con la fecha de efecto que calcula la API, y a dónde irán los
 * avisos con los datos ocultos. Después muestra la constancia, la lectura y el estado de cada aviso; un aviso fallido se explica sin
 * botón de reintento, porque el reintento es automático (R-08). Abrir un expediente ya notificado muestra lo mismo.
 */
import { useQueryClient } from '@tanstack/react-query'
import { ChevronLeft } from 'lucide-react'
import { useEffect, useRef, useState, type ReactNode, type RefObject } from 'react'
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { CODIGO_SIN_CONEXION, ErrorDeApi } from '../../../api/errores'
import { fechaYHoraDeLima, finDeOracion } from '../../../api/formatoDeFechas'
import { claveDelExpedienteDeGestion, useExpedienteDeGestion, useNotificarExpediente, type ExpedienteDeGestion } from '../../../api/gestion'
import { AnchoDePantalla, Aviso, Boton } from '../../../componentes'
import { rutaDelExpedienteDeGestion } from '../../../rutas/areas'
import { Cargando, enlaceDelDocumento, ErrorDeLaAccion, ErrorDelExpediente } from './comunes'

type ClienteDeLaApi = typeof clienteDeApi
type NotificacionDeGestion = NonNullable<ExpedienteDeGestion['notificacion']>
type NotificacionPrevista = NonNullable<ExpedienteDeGestion['notificacionPrevista']>
type EstadoDelAviso = NotificacionDeGestion['avisoCorreo']

const RESULTADOS: Record<string, string> = { aprobado: 'Aprobado', denegado: 'Denegado' }
const ESTADOS_DEL_AVISO: Record<EstadoDelAviso, string> = { pendiente: 'Por enviar', enviado: 'Enviado', fallido: 'No entregado' }

/** Clases de los enlaces de texto de la pantalla, con su foco visible. */
const ENLACE =
  'inline-flex min-h-11 w-fit items-center gap-1 text-base text-lacre no-underline hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia'

export interface PropiedadesDeNotificar {
  cliente?: ClienteDeLaApi
  expedienteId: string
}

export function PantallaDeNotificar({ cliente = clienteDeApi, expedienteId }: PropiedadesDeNotificar) {
  const consulta = useExpedienteDeGestion(expedienteId, cliente)

  // RNF-31 (regla 4): un solo ancho de contenido, el de una columna de 45 rem, como el prototipo.
  return (
    <AnchoDePantalla ancho="asistente">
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
  const notificar = useNotificarExpediente(cliente)
  const [error, setError] = useState<unknown>(null)
  // El expediente que devolvió notificar: se usa de inmediato, sin esperar a que la caché avise del cambio.
  const [notificado, setNotificado] = useState<ExpedienteDeGestion | null>(null)
  const tituloDelExito = useRef<HTMLHeadingElement>(null)

  // Al notificar el formulario desaparece: el foco pasa al mensaje para que se anuncie y no se pierda (RNF-16).
  useEffect(() => {
    if (notificado !== null) {
      tituloDelExito.current?.focus()
    }
  }, [notificado])

  const { notificacion, notificacionPrevista } = notificado ?? expediente
  const puedeNotificar = notificacionPrevista !== undefined && (expediente.accionesPermitidas ?? []).includes('notificar')
  const alterado = error instanceof ErrorDeApi && error.codigo === 'documento_alterado'

  if (notificacion === undefined && !puedeNotificar) {
    return <NoEstaParaNotificar expedienteId={expediente.id} />
  }

  function depositar() {
    setError(null)
    notificar.mutate(
      { expedienteId: expediente.id, versionEsperada: expediente.version },
      {
        onSuccess: (nuevo) => {
          consultas.setQueryData(claveDelExpedienteDeGestion(expediente.id), nuevo)
          setNotificado(nuevo)
        },
        onError: setError,
      },
    )
  }

  return (
    <div className="flex flex-col gap-6">
      <Link to={rutaDelExpedienteDeGestion(expediente.id)} className={ENLACE}>
        <ChevronLeft aria-hidden="true" className="size-5 shrink-0" />
        Volver al expediente
      </Link>

      <div>
        <h1 className="font-titulo text-2xl leading-snug">Notificar la respuesta</h1>
        <p className="mt-1.5 text-base text-tinta-suave">El administrado la recibirá en su casilla electrónica con su constancia.</p>
      </div>

      {error === null ? null : (
        <ErrorAlNotificar
          error={error}
          alActualizar={() => {
            setError(null)
            alActualizar()
          }}
        />
      )}

      {notificacion !== undefined ? (
        <NotificacionDepositada expedienteId={expediente.id} notificacion={notificacion} titulo={tituloDelExito} />
      ) : notificacionPrevista === undefined ? null : (
        <>
          <RespuestaQueSeDepositara expediente={expediente} />
          <HorarioDeNotificacion prevista={notificacionPrevista} />
          <AvisosAlAdministrado prevista={notificacionPrevista} />
          {alterado ? null : (
            <div className="flex flex-wrap items-center gap-x-5 gap-y-2">
              <Boton cargando={notificar.isPending} onClick={depositar}>
                {notificar.isPending ? 'Depositando en la casilla…' : 'Notificar al administrado'}
              </Boton>
              <Link to={rutaDelExpedienteDeGestion(expediente.id)} className={ENLACE}>
                Cancelar
              </Link>
            </div>
          )}
        </>
      )}
    </div>
  )
}

/**
 * El error de notificar. Sin conexión se explica que no se depositó nada; un conflicto ofrece «Actualizar» (FR-238); los demás, con
 * el mensaje de su código, incluido `documento_alterado` (FR-304), tras el cual ya no se ofrece notificar.
 */
function ErrorAlNotificar({ error, alActualizar }: { error: unknown; alActualizar: () => void }) {
  if (error instanceof ErrorDeApi && error.codigo === CODIGO_SIN_CONEXION) {
    return (
      <Aviso tono="error">
        <p className="font-semibold">No se pudo notificar</p>
        <p>No pudimos depositar la respuesta por un problema de conexión. No se notificó nada y el expediente sigue «resuelto». Inténtelo de nuevo.</p>
      </Aviso>
    )
  }
  return <ErrorDeLaAccion error={error} alActualizar={alActualizar} />
}

/** Lista de datos con la etiqueta a la izquierda y el valor a la derecha, sin dos puntos (RNF-29 a). */
function Datos({ filas }: { filas: readonly (readonly [string, ReactNode])[] }) {
  return (
    <dl className="mt-2 grid grid-cols-[max-content_1fr] gap-x-3.5 gap-y-2 text-base">
      {filas.map(([etiqueta, valor]) => (
        <div key={etiqueta} className="contents">
          <dt className="text-tinta-suave">{etiqueta}</dt>
          <dd className="min-w-0 font-semibold">{valor}</dd>
        </div>
      ))}
    </dl>
  )
}

function Seccion({ id, titulo, children }: { id: string; titulo: string; children: ReactNode }) {
  return (
    <section aria-labelledby={id} className="rounded-tarjeta border border-filete bg-papel-claro p-4">
      <h2 id={id} className="font-titulo text-lg">
        {titulo}
      </h2>
      {children}
    </section>
  )
}

/** El documento firmado que se notifica: el último de respuesta, que es el que firmó el director (FR-234). */
function documentoFirmado(expediente: ExpedienteDeGestion) {
  return expediente.adjuntos
    .filter((adjunto) => adjunto.rol === 'respuesta')
    .reduce<ExpedienteDeGestion['adjuntos'][number] | undefined>(
      (ultimo, adjunto) => (ultimo === undefined || adjunto.subidoEn >= ultimo.subidoEn ? adjunto : ultimo),
      undefined,
    )
}

function RespuestaQueSeDepositara({ expediente }: { expediente: ExpedienteDeGestion }) {
  const { firma, beneficiario } = expediente
  const documento = documentoFirmado(expediente)
  const resultado =
    firma?.resultado === undefined
      ? undefined
      : `${RESULTADOS[firma.resultado] ?? firma.resultado}${firma.firmadoEn === undefined ? '' : `, firmado el ${fechaYHoraDeLima(firma.firmadoEn)}`}`

  const filas: [string, ReactNode][] = [['Expediente', <span key="numero" className="whitespace-nowrap">{expediente.numero}</span>]]
  if (expediente.tramite !== undefined) {
    filas.push(['Trámite', expediente.tramite])
  }
  if (expediente.solicitante.nombres !== undefined) {
    filas.push(['Solicitante', expediente.solicitante.nombres])
  }
  if (beneficiario.relacion !== 'propio' && beneficiario.nombres !== undefined) {
    filas.push(['Estudiante', beneficiario.nombres])
  }
  if (resultado !== undefined) {
    filas.push(['Resultado', resultado])
  }
  if (documento !== undefined) {
    filas.push([
      'Documento',
      // FR-289: se abre en la misma pestaña, como los demás documentos del expediente.
      <a key="documento" href={enlaceDelDocumento(expediente.id, documento.id)} className="break-all text-lacre underline">
        {documento.nombre}
      </a>,
    ])
  }

  return (
    <Seccion id="titulo-respuesta" titulo="Respuesta que se depositará">
      <Datos filas={filas} />
    </Seccion>
  )
}

/** Dentro o fuera del horario de atención, con la fecha de efecto que calculó la API (FR-250). */
function HorarioDeNotificacion({ prevista }: { prevista: NotificacionPrevista }) {
  const efecto = fechaYHoraDeLima(prevista.surteEfectoEn)
  return (
    <Seccion id="titulo-horario" titulo="Horario de notificación">
      <p className="mt-2 text-base">
        {prevista.dentroDelHorario
          ? finDeOracion(`Está dentro del horario de atención. La notificación surte efecto de inmediato, el ${efecto}`)
          : `Está fuera del horario de atención. Se depositará ahora, pero surte efecto el ${efecto} (Ley 31736).`}
      </p>
      <p className="mt-2 text-sm text-tinta-suave">
        El administrado no necesita confirmar nada y dispone de 5 días hábiles para abrir la notificación. Su lectura se registra automáticamente.
      </p>
    </Seccion>
  )
}

/**
 * A dónde irán los avisos, con el correo y el celular ocultos (FR-249, FR-305). La API anuncia el celular solo con el canal SMS
 * encendido y un celular verificado (enmienda 30); sin él, el aviso sale solo por correo.
 */
function AvisosAlAdministrado({ prevista }: { prevista: NotificacionPrevista }) {
  return (
    <Seccion id="titulo-avisos" titulo="Avisos al administrado">
      <ul className="mt-2 flex flex-col gap-1 text-base">
        <li>{`Correo a ${prevista.correoOculto}`}</li>
        {prevista.celularOculto === undefined ? null : <li>{`SMS al ${prevista.celularOculto}`}</li>}
      </ul>
      <p className="mt-2 text-sm text-tinta-suave">
        {prevista.celularOculto === undefined
          ? 'El aviso se enviará solo por correo.'
          : 'La Ley 31736 exige los dos avisos para que la notificación sea válida.'}
      </p>
    </Seccion>
  )
}

/** Los avisos fallidos, que figuran así desde su primer intento fallido mientras no se envíen (FR-306). */
function AvisosNoEntregados({ notificacion }: { notificacion: NotificacionDeGestion }) {
  const correo = notificacion.avisoCorreo === 'fallido'
  const sms = notificacion.avisoSms === 'fallido'
  if (!correo && !sms) {
    return null
  }
  const resto = 'El depósito se mantiene y el sistema reintentará el envío. Si no se entrega, comuníquese con el administrado por otro medio.'
  return (
    <Aviso tono="error">
      <p className="font-semibold">{correo && sms ? 'Los avisos no se entregaron' : 'Un aviso no se entregó'}</p>
      <p>
        {correo && sms
          ? `Los avisos por correo y por SMS no se pudieron entregar. ${resto}`
          : `El aviso por ${correo ? 'correo' : 'SMS'} no se pudo entregar. ${resto}`}
      </p>
    </Aviso>
  )
}

function NotificacionDepositada({
  expedienteId,
  notificacion,
  titulo,
}: {
  expedienteId: string
  notificacion: NotificacionDeGestion
  titulo: RefObject<HTMLHeadingElement | null>
}) {
  const filas: [string, ReactNode][] = [
    ['Depositada', fechaYHoraDeLima(notificacion.depositadaEn)],
    ['Surte efecto', fechaYHoraDeLima(notificacion.surteEfectoEn)],
    ['Código', <span key="codigo" className="whitespace-nowrap font-mono">{notificacion.codigoConstancia}</span>],
    [
      'Lectura del administrado',
      notificacion.primeraLecturaEn === undefined
        ? 'Aún sin leer. Se registrará automáticamente.'
        : `Leída el ${fechaYHoraDeLima(notificacion.primeraLecturaEn)}`,
    ],
    ['Aviso por correo', ESTADOS_DEL_AVISO[notificacion.avisoCorreo]],
  ]
  if (notificacion.avisoSms !== undefined) {
    filas.push(['Aviso por SMS', ESTADOS_DEL_AVISO[notificacion.avisoSms]])
  }

  return (
    <>
      <Aviso tono="exito">
        <h2 ref={titulo} tabIndex={-1} className="font-semibold focus-visible:outline-2 focus-visible:outline-tinta-sepia">
          Notificación depositada
        </h2>
        <p>La respuesta ya está en la casilla del administrado. El expediente pasó a «notificado».</p>
      </Aviso>
      <AvisosNoEntregados notificacion={notificacion} />
      <Seccion id="titulo-constancia" titulo="Constancia de notificación">
        <Datos filas={filas} />
      </Seccion>
      <div>
        <Boton variante="secundario" asChild>
          <Link to={rutaDelExpedienteDeGestion(expedienteId)}>Ver la hoja de ruta</Link>
        </Boton>
      </div>
    </>
  )
}

/** Un expediente que no está resuelto ni notificado, o que la persona no puede notificar. */
function NoEstaParaNotificar({ expedienteId }: { expedienteId: string }) {
  return (
    <div className="flex flex-col gap-3">
      <h1 className="font-titulo text-2xl leading-snug">Este expediente no está para notificar</h1>
      <p className="text-base">
        Solo se notifica un expediente resuelto, y lo hace mesa de partes o el área que lo tiene. Abra el expediente para ver su estado actual.
      </p>
      <Link to={rutaDelExpedienteDeGestion(expedienteId)} className="inline-block min-h-11 py-2.5 text-base underline">
        Ver el expediente
      </Link>
    </div>
  )
}

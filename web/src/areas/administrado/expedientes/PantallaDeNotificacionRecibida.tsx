/*
 * Notificación recibida (pantalla 47, T447, bloque B de la enmienda 23; FR-248, FR-250, FR-251, PA-12, RNF-16, RNF-31). El titular ve
 * la respuesta de su expediente: si fue aprobada o denegada con el motivo, el documento firmado para descargar en la misma pestaña
 * (FR-289), la constancia de notificación con el depósito, el efecto, su lectura, el plazo de cinco días hábiles y los avisos. Abrir
 * la pantalla registra la lectura una sola vez: no hay botón para confirmar. La frase del reembolso del prototipo no se muestra,
 * porque FR-267 solo reembolsa pagos de expedientes archivados o duplicados (enmienda 23).
 */
import { ChevronLeft, FileText } from 'lucide-react'
import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { useNotificacionAbierta, type NotificacionDeCasilla } from '../../../api/casilla'
import { clienteDeApi, RUTA_BASE_DE_LA_API } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { fechaDeLima, fechaYHoraDeLima } from '../../../api/formatoDeFechas'
import { megabytes } from '../../../api/presentacion'
import { AnchoDePantalla, Aviso, Boton } from '../../../componentes'
import { RUTAS, rutaDeLaConstancia } from '../../../rutas/areas'

const ESTADOS_DEL_AVISO: Record<string, string> = { pendiente: 'por enviar', enviado: 'enviado', fallido: 'no entregado' }

/** Clases de los enlaces de texto de la pantalla, con su foco visible. */
const ENLACE =
  'inline-flex min-h-11 w-fit items-center gap-1 text-base text-lacre no-underline hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia'

export interface PropiedadesDeLaNotificacionRecibida {
  cliente?: typeof clienteDeApi
  notificacionId: string
}

export function PantallaDeNotificacionRecibida({ cliente = clienteDeApi, notificacionId }: PropiedadesDeLaNotificacionRecibida) {
  const consulta = useNotificacionAbierta(notificacionId, cliente)

  // RNF-31 (regla 4): un solo ancho de contenido, el de una columna de 45 rem.
  return (
    <AnchoDePantalla ancho="asistente" className="flex flex-col gap-5">
      {consulta.isPending ? (
        <p role="status" aria-busy="true" className="py-6 text-base">
          Cargando, un momento…
        </p>
      ) : consulta.isError ? (
        <ErrorAlAbrir error={consulta.error} alReintentar={() => void consulta.refetch()} />
      ) : (
        <Contenido notificacion={consulta.data} />
      )}
    </AnchoDePantalla>
  )
}

function ErrorAlAbrir({ error, alReintentar }: { error: unknown; alReintentar: () => void }) {
  if (error instanceof ErrorDeApi && error.estado === 404) {
    return (
      <div className="flex flex-col items-start gap-3">
        <h1 className="font-titulo text-2xl leading-snug">No encontramos esta notificación</h1>
        <p className="text-base">Sus notificaciones están en la pestaña Avisos de su casilla.</p>
        <Boton asChild>
          <Link to={RUTAS.administrado.casilla}>Ir a mi casilla</Link>
        </Boton>
      </div>
    )
  }
  return (
    <div className="flex flex-col items-start gap-3">
      <h1 className="font-titulo text-2xl leading-snug">No pudimos abrir la notificación</h1>
      <p className="text-base">Revise su conexión e inténtelo de nuevo. La notificación sigue en su casilla.</p>
      <Boton onClick={alReintentar}>Intentar de nuevo</Boton>
    </div>
  )
}

/** «Quedan 5 días hábiles.» o «Queda 1 día hábil.» */
function diasRestantes(dias: number): string {
  return dias === 1 ? 'Queda 1 día hábil.' : `Quedan ${dias} días hábiles.`
}

function Contenido({ notificacion }: { notificacion: NotificacionDeCasilla }) {
  const { adjunto, expedienteId } = notificacion
  const fueraDelHorario =
    notificacion.surteEfectoEn !== undefined && Date.parse(notificacion.surteEfectoEn) > Date.parse(notificacion.depositadaEn)

  return (
    <>
      <Link to={RUTAS.administrado.casilla} className={ENLACE}>
        <ChevronLeft aria-hidden="true" className="size-5 shrink-0" />
        Volver a mi casilla
      </Link>

      <h1 className="font-titulo text-2xl leading-snug">{notificacion.titulo}</h1>

      {notificacion.resultado === 'denegado' ? (
        <>
          <p className="text-base font-semibold">Su trámite fue denegado.</p>
          {notificacion.motivoDenegacion === undefined ? null : (
            <section aria-labelledby="titulo-motivo" className="rounded-tarjeta border-2 border-lacre p-4">
              <h2 id="titulo-motivo" className="font-titulo text-lg">
                Motivo de la denegación
              </h2>
              <p className="mt-1 text-base">{`«${notificacion.motivoDenegacion}»`}</p>
            </section>
          )}
        </>
      ) : notificacion.resultado === 'aprobado' ? (
        <p className="text-base font-semibold">Su trámite fue aprobado. La respuesta de la institución está disponible para descargar.</p>
      ) : null}

      {adjunto === undefined || expedienteId === undefined ? null : (
        <div className="flex flex-wrap items-center gap-3 rounded-tarjeta border border-filete bg-papel-claro px-3.5 py-3">
          <FileText aria-hidden="true" className="size-7 shrink-0" />
          <div className="min-w-0 flex-1">
            <p className="break-all text-base font-semibold">{adjunto.nombre}</p>
            <p className="text-sm text-tinta-suave">{`${adjunto.tipoContenido.toUpperCase()} · ${megabytes(adjunto.tamanoBytes)} · firmado electrónicamente`}</p>
          </div>
          <Boton variante="secundario" asChild>
            {/* FR-289: la descarga se abre en la misma pestaña; nunca en una ventana nueva. */}
            <a
              href={`${RUTA_BASE_DE_LA_API}/expedientes/${encodeURIComponent(expedienteId)}/adjuntos/${encodeURIComponent(adjunto.id)}/contenido`}
              aria-label={`Descargar documento ${adjunto.nombre}`}
            >
              Descargar documento
            </a>
          </Boton>
        </div>
      )}

      <ConstanciaDeNotificacion notificacion={notificacion} />

      {fueraDelHorario ? (
        <p className="text-base">
          Se depositó fuera del horario de atención, por eso la notificación surte efecto a primera hora del siguiente día hábil (Ley 31736).
        </p>
      ) : null}

      <Aviso tono="nota">
        <p>Su lectura se registra automáticamente. No necesita confirmar nada.</p>
      </Aviso>

      {notificacion.constanciaId === undefined ? null : (
        <Boton asChild variante="secundario" className="self-start">
          <Link to={rutaDeLaConstancia(notificacion.constanciaId)}>Ver la constancia de notificación</Link>
        </Boton>
      )}
    </>
  )
}

function ConstanciaDeNotificacion({ notificacion }: { notificacion: NotificacionDeCasilla }) {
  const filas: [string, ReactNode][] = [['Depositada', fechaYHoraDeLima(notificacion.depositadaEn)]]
  if (notificacion.surteEfectoEn !== undefined) {
    filas.push(['Surte efecto', fechaYHoraDeLima(notificacion.surteEfectoEn)])
  }
  if (notificacion.primeraLecturaEn !== undefined) {
    filas.push(['Su lectura', `Registrada el ${fechaYHoraDeLima(notificacion.primeraLecturaEn)}`])
  }
  if (notificacion.plazoConfirmacionHasta !== undefined) {
    const restantes = notificacion.diasHabilesRestantes === undefined ? '' : ` ${diasRestantes(notificacion.diasHabilesRestantes)}`
    filas.push(['Plazo para abrir la notificación', `5 días hábiles, hasta el ${fechaDeLima(notificacion.plazoConfirmacionHasta)}.${restantes}`])
  }
  const avisos = [
    notificacion.avisoCorreo === undefined ? undefined : `Correo ${ESTADOS_DEL_AVISO[notificacion.avisoCorreo] ?? notificacion.avisoCorreo}`,
    notificacion.avisoSms === undefined ? undefined : `SMS ${ESTADOS_DEL_AVISO[notificacion.avisoSms] ?? notificacion.avisoSms}`,
  ].filter((aviso): aviso is string => aviso !== undefined)
  if (avisos.length > 0) {
    filas.push(['Avisos', avisos.join(' · ')])
  }

  return (
    <section aria-labelledby="titulo-constancia" className="rounded-tarjeta border border-filete bg-papel-claro p-4">
      <h2 id="titulo-constancia" className="font-titulo text-lg">
        Constancia de notificación
      </h2>
      <dl className="mt-2 grid grid-cols-[max-content_1fr] gap-x-3.5 gap-y-2 text-base">
        {filas.map(([etiqueta, valor]) => (
          <div key={etiqueta} className="contents">
            <dt className="text-tinta-suave">{etiqueta}</dt>
            <dd className="min-w-0 font-semibold">{valor}</dd>
          </div>
        ))}
      </dl>
    </section>
  )
}

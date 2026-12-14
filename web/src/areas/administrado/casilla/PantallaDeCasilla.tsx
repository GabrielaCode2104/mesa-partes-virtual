/*
 * Casilla electrónica del administrado (pantalla 4 de T072, T098; FR-016, FR-017), ampliada en el módulo 2 como pantalla 44 (T256,
 * FR-215, R-212): sello con la fecha de activación, contadores reales y pestañas Solicitudes, Avisos y Documentos. Sin expedientes
 * muestra que la casilla está lista e invita a ver los trámites. «Cómo funciona la casilla» no se muestra. La casilla es siempre la
 * de la sesión: la ruta no lleva identificadores. La tarjeta pendiente de pago ofrece «Pagar ahora» en lugar de la nota y, con un
 * pago en curso, el sello, la advertencia y «Continuar el pago» (T364, FR-278).
 */
import { useQuery } from '@tanstack/react-query'
import { Mail } from 'lucide-react'
import { useState } from 'react'
import { Link, Navigate, useNavigate } from 'react-router'
import { type NotificacionDeCasilla, useAbrirNotificacion, useNotificacionesDeLaCasilla } from '../../../api/casilla'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { fechaDeLima, fechaYHoraDeLima } from '../../../api/formatoDeFechas'
import { textoDelEstado, useMisConstancias, useMisExpedientes } from '../../../api/presentacion'
import { AnchoDePantalla, Aviso, Boton, Filete, Sello } from '../../../componentes'
import { RUTAS, rutaDeLaConstancia, rutaDeLaNotificacion, rutaDelExpediente, rutaDelPago } from '../../../rutas/areas'
import { useAvisosPorSms } from '../../comun/ContextoDeInstitucion'
import { porCorreoYSms } from '../../comun/avisosPorSms'
import { TITULOS_DE_CONSTANCIA } from '../expedientes/PantallaDeSeguimiento'
import { AdvertenciaDePagoEnCurso, SelloDePagoEnCurso } from '../pago/PagoEnCurso'

export interface PropiedadesDeLaCasilla {
  cliente?: typeof clienteDeApi
}

export function PantallaDeCasilla({ cliente = clienteDeApi }: PropiedadesDeLaCasilla) {
  const casilla = useQuery({ queryKey: ['casilla'], queryFn: () => resolver(cliente.GET('/casilla')), retry: false })
  const sesion = useQuery({ queryKey: ['sesion'], queryFn: () => resolver(cliente.GET('/auth/sesion')), retry: false })

  if (casilla.error instanceof ErrorDeApi && casilla.error.codigo === 'no_autenticado') {
    return <Navigate to={RUTAS.administrado.ingresar} replace />
  }
  if (casilla.data === undefined && !casilla.isError) {
    return (
      <p role="status" aria-busy="true" className="py-8 text-center text-base">
        Abriendo su casilla…
      </p>
    )
  }
  if (casilla.isError || casilla.data === undefined) {
    return (
      <Aviso tono="error">
        <p>{casilla.error instanceof ErrorDeApi ? casilla.error.message : 'No pudimos abrir su casilla. Revise su conexión e inténtelo de nuevo.'}</p>
        {casilla.error instanceof ErrorDeApi && casilla.error.codigo === 'sin_casilla' ? null : (
          <Boton variante="secundario" className="mt-2" onClick={() => void casilla.refetch()}>
            Reintentar
          </Boton>
        )}
      </Aviso>
    )
  }

  const { activadaEn, contadores } = casilla.data
  const contadoresVisibles = [
    { rotulo: 'Notificaciones', cantidad: contadores.notificaciones },
    { rotulo: 'Solicitudes', cantidad: contadores.solicitudes },
    { rotulo: 'Documentos', cantidad: contadores.documentos },
  ]

  // T412 (RNF-31, lienzo versión 41): en escritorio una sola columna de 50 rem, con «Presentar un trámite» a la derecha del título,
  // los contadores con la etiqueta arriba y el valor abajo, y las pestañas debajo. En el celular se conserva el sello.
  return (
    <AnchoDePantalla ancho="casilla" className="flex flex-col gap-4 lg:gap-6">
      {sesion.data?.nombres ? <p className="text-sm text-tinta-suave lg:hidden">{`Casilla de ${sesion.data.nombres}`}</p> : null}
      <div className="flex flex-col gap-4 lg:flex-row lg:items-center lg:justify-between">
      <div className="flex items-start justify-between gap-3">
        <div>
          <h1 className="font-titulo text-2xl leading-snug lg:text-[1.625rem] lg:font-normal">Su casilla electrónica</h1>
          <p className="mt-1.5 text-base text-tinta-suave">
            Domicilio digital ante la institución
            <span className="hidden lg:inline">{`. Activa desde el ${fechaDeLima(activadaEn)}.`}</span>
          </p>
        </div>
        <div
          role="img"
          aria-label={`Casilla activa desde el ${fechaDeLima(activadaEn)}`}
          className="flex size-19 shrink-0 -rotate-12 items-center justify-center rounded-full border-2 border-cuero-verde text-center text-[0.6875rem] leading-snug tracking-widest text-cuero-verde lg:hidden"
        >
          <span aria-hidden="true">
            CASILLA
            <br />
            ACTIVA
            <br />
            {fechaDeLima(activadaEn)}
          </span>
        </div>
      </div>
      {/* T365 (FR-279): presentar otro trámite es la acción principal de la casilla. */}
      <Boton asChild anchoCompleto>
        <Link to={RUTAS.administrado.tramites}>Presentar un trámite</Link>
      </Boton>
      </div>
      <div className="grid grid-cols-3 gap-2 lg:gap-4">
        {contadoresVisibles.map(({ rotulo, cantidad }) => (
          <div key={rotulo} className="rounded-tarjeta bg-papel-viejo px-2 py-3 text-center lg:border lg:border-filete lg:bg-pergamino lg:px-5 lg:py-4 lg:text-left">
            <p className="text-sm lg:text-tinta-suave">{rotulo}</p>
            <p className="mt-1 font-titulo text-2xl lg:text-[1.75rem]">{cantidad}</p>
          </div>
        ))}
      </div>
      <Filete />
      <PestanasDeLaCasilla cliente={cliente} contadores={contadores} />
    </AnchoDePantalla>
  )
}

type Pestana = 'solicitudes' | 'avisos' | 'documentos'

const PESTANAS: readonly { id: Pestana; rotulo: string; contador: 'solicitudes' | 'notificaciones' | 'documentos' }[] = [
  { id: 'solicitudes', rotulo: 'Solicitudes', contador: 'solicitudes' },
  { id: 'avisos', rotulo: 'Avisos', contador: 'notificaciones' },
  { id: 'documentos', rotulo: 'Documentos', contador: 'documentos' },
]

/**
 * Pestañas de la casilla (pantalla 44, T256, FR-215, R-212): Solicitudes lista los expedientes del titular con su estado, para quién
 * son y el enlace al seguimiento; Documentos, sus constancias (T366); Avisos, las notificaciones de la casilla (T409).
 */
function PestanasDeLaCasilla({
  cliente,
  contadores,
}: {
  cliente: typeof clienteDeApi
  contadores: { notificaciones: number; solicitudes: number; documentos: number }
}) {
  const [elegida, setElegida] = useState<Pestana>('solicitudes')
  const expedientes = useMisExpedientes(cliente)

  return (
    <div className="flex flex-col gap-3">
      <div role="tablist" aria-label="Contenido de la casilla" className="flex gap-1 border-b-2 border-filete">
        {PESTANAS.map((pestana) => (
          <button
            key={pestana.id}
            id={`pestana-${pestana.id}`}
            type="button"
            role="tab"
            aria-selected={elegida === pestana.id}
            aria-controls={`panel-${pestana.id}`}
            onClick={() => setElegida(pestana.id)}
            className={`min-h-11 flex-1 px-2 text-base focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia ${
              elegida === pestana.id ? 'border-b-4 border-lacre font-semibold text-tinta-sepia' : 'text-tinta-suave'
            }`}
          >
            {`${pestana.rotulo} (${contadores[pestana.contador]})`}
          </button>
        ))}
      </div>
      <div role="tabpanel" id={`panel-${elegida}`} aria-labelledby={`pestana-${elegida}`}>
        {elegida === 'solicitudes' ? <Solicitudes consulta={expedientes} /> : null}
        {elegida === 'avisos' ? <Avisos cliente={cliente} /> : null}
        {elegida === 'documentos' ? <Documentos cliente={cliente} /> : null}
      </div>
    </div>
  )
}

/**
 * Pestaña Avisos (T409, enmienda 20, FR-294, PA-12): las notificaciones de la casilla, de la más reciente a la más antigua, cada una
 * con su título, el expediente, cuándo se depositó, cuándo surte efecto y el sello «Sin leer» hasta la primera lectura. «Abrir»
 * registra la lectura (no hay botón de confirmación) y lleva al seguimiento del expediente.
 */
function Avisos({ cliente }: { cliente: typeof clienteDeApi }) {
  const consulta = useNotificacionesDeLaCasilla(cliente)
  const abrir = useAbrirNotificacion(cliente)
  const navegar = useNavigate()

  if (consulta.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-2 text-base">
        Cargando sus avisos…
      </p>
    )
  }
  if (consulta.isError) {
    return (
      <Aviso tono="error">
        <p>{consulta.error instanceof ErrorDeApi ? consulta.error.message : 'No pudimos cargar sus avisos. Revise su conexión e inténtelo de nuevo.'}</p>
        <Boton variante="secundario" className="mt-2" onClick={() => void consulta.refetch()}>
          Reintentar
        </Boton>
      </Aviso>
    )
  }
  if (consulta.data.notificaciones.length === 0) {
    return <p className="py-2 text-base text-tinta-suave">No tiene avisos. Aquí verá los avisos de la institución sobre sus trámites, como un plazo por vencer.</p>
  }

  const abrirNotificacion = (notificacion: NotificacionDeCasilla) => {
    // T447: la respuesta se lee en su propia pantalla (47), que es la que registra la lectura al abrirse.
    if (notificacion.tipo === 'respuesta') {
      void navegar(rutaDeLaNotificacion(notificacion.id))
      return
    }
    abrir.mutate(notificacion.id, {
      onSuccess: () => {
        if (notificacion.expedienteId !== undefined) {
          void navegar(rutaDelExpediente(notificacion.expedienteId))
        }
      },
    })
  }

  return (
    <div className="flex flex-col gap-2">
      {abrir.isError ? (
        <Aviso tono="error">
          <p>{abrir.error instanceof ErrorDeApi ? abrir.error.message : 'No pudimos abrir el aviso. Revise su conexión e inténtelo de nuevo.'}</p>
        </Aviso>
      ) : null}
      <ul aria-label="Sus avisos" className="flex flex-col gap-2">
        {consulta.data.notificaciones.map((notificacion) => {
          // T497 (FR-317): la respuesta se titula con el trámite, así dos respuestas de expedientes distintos no se llaman igual.
          const respuestaDelTramite = notificacion.tipo === 'respuesta' && notificacion.tramiteNombre ? notificacion.tramiteNombre : undefined
          const titulo = respuestaDelTramite ?? notificacion.titulo
          const nombreDelBoton = respuestaDelTramite
            ? `Abrir la respuesta de ${respuestaDelTramite}, expediente ${notificacion.numeroExpediente ?? ''}`
            : `Abrir la ${notificacion.titulo.charAt(0).toLowerCase()}${notificacion.titulo.slice(1)}`
          return (
          <li key={notificacion.id} className="flex flex-col gap-1 rounded-tarjeta border border-filete bg-papel-claro px-3 py-3">
            <div className="flex items-start justify-between gap-2">
              <p className="font-titulo text-lg">{titulo}</p>
              {notificacion.primeraLecturaEn === undefined ? <Sello tono="aviso">Sin leer</Sello> : null}
            </div>
            {respuestaDelTramite && notificacion.resultado ? (
              <p className="text-base font-semibold">{notificacion.resultado === 'aprobado' ? 'Aprobado' : 'Denegado'}</p>
            ) : null}
            {respuestaDelTramite && notificacion.documentoNombre ? <p className="text-base">{notificacion.documentoNombre}</p> : null}
            {notificacion.numeroExpediente ? <p className="text-base">{`Expediente ${notificacion.numeroExpediente}`}</p> : null}
            <p className="text-sm text-tinta-suave">
              {respuestaDelTramite
                ? `Depositada el ${fechaDeLima(notificacion.depositadaEn)}`
                : `Depositada el ${fechaYHoraDeLima(notificacion.depositadaEn)}`}
            </p>
            {notificacion.surteEfectoEn === undefined ? null : (
              <p className="text-sm text-tinta-suave">{`Surte efecto el ${fechaYHoraDeLima(notificacion.surteEfectoEn)}`}</p>
            )}
            {notificacion.primeraLecturaEn === undefined ? null : (
              <p className="text-sm text-tinta-suave">{`Leída el ${fechaYHoraDeLima(notificacion.primeraLecturaEn)}`}</p>
            )}
            <Boton
              variante="secundario"
              className="self-start"
              disabled={abrir.isPending}
              aria-label={nombreDelBoton}
              onClick={() => abrirNotificacion(notificacion)}
            >
              Abrir
            </Boton>
          </li>
          )
        })}
      </ul>
    </div>
  )
}

/**
 * Pestaña Documentos (T366, FR-280): las constancias de todos los trámites del titular, de la más reciente a la más antigua, cada
 * una con su tipo, el número de expediente, la fecha y los enlaces a la constancia y al seguimiento.
 */
function Documentos({ cliente }: { cliente: typeof clienteDeApi }) {
  const consulta = useMisConstancias(cliente)
  if (consulta.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-2 text-base">
        Cargando sus constancias…
      </p>
    )
  }
  if (consulta.isError) {
    return (
      <Aviso tono="error">
        <p>{consulta.error instanceof ErrorDeApi ? consulta.error.message : 'No pudimos cargar sus constancias. Revise su conexión e inténtelo de nuevo.'}</p>
        <Boton variante="secundario" className="mt-2" onClick={() => void consulta.refetch()}>
          Reintentar
        </Boton>
      </Aviso>
    )
  }
  if (consulta.data.length === 0) {
    return (
      <p className="py-2 text-base text-tinta-suave">
        Todavía no tiene constancias. Cada trámite le deja aquí sus constancias de presentación, de pago y de notificación.
      </p>
    )
  }
  return (
    <ul aria-label="Sus constancias" className="flex flex-col gap-2">
      {consulta.data.map((constancia) => {
        const titulo = TITULOS_DE_CONSTANCIA[constancia.tipo] ?? 'Constancia'
        return (
          <li key={constancia.id} className="flex flex-col gap-1 rounded-tarjeta border border-filete bg-papel-claro px-3 py-3">
            <p className="font-titulo text-lg">{titulo}</p>
            <p className="text-base">{`Expediente ${constancia.numeroExpediente}`}</p>
            <p className="text-sm text-tinta-suave">{`Emitida el ${fechaDeLima(constancia.emitidaEn)}`}</p>
            <div className="flex flex-wrap items-center gap-x-4 gap-y-1">
              <Link
                to={rutaDeLaConstancia(constancia.id)}
                aria-label={`Ver la ${titulo.toLowerCase()} del ${constancia.numeroExpediente}`}
                className="inline-flex min-h-11 items-center text-base text-lacre underline"
              >
                Ver la constancia
              </Link>
              {constancia.expedienteId ? (
                <Link
                  to={rutaDelExpediente(constancia.expedienteId)}
                  aria-label={`Ver seguimiento del ${constancia.numeroExpediente}`}
                  className="inline-flex min-h-11 items-center text-base text-lacre underline"
                >
                  Ver seguimiento
                </Link>
              ) : null}
            </div>
          </li>
        )
      })}
    </ul>
  )
}

function Solicitudes({ consulta }: { consulta: ReturnType<typeof useMisExpedientes> }) {
  const avisosPorSms = useAvisosPorSms()
  if (consulta.isPending) {
    return (
      <p role="status" aria-busy="true" className="py-2 text-base">
        Cargando sus solicitudes…
      </p>
    )
  }
  if (consulta.isError) {
    return (
      <Aviso tono="error">
        <p>{consulta.error instanceof ErrorDeApi ? consulta.error.message : 'No pudimos cargar sus solicitudes. Revise su conexión e inténtelo de nuevo.'}</p>
        <Boton variante="secundario" className="mt-2" onClick={() => void consulta.refetch()}>
          Reintentar
        </Boton>
      </Aviso>
    )
  }
  if (consulta.data.expedientes.length === 0) {
    return (
      <div className="flex flex-col items-center gap-2.5 px-2 py-2 text-center">
        <Mail aria-hidden="true" className="size-14 text-tinta-tenue" strokeWidth={1.2} />
        <h2 className="font-titulo text-lg">Su casilla está lista</h2>
        <p className="text-base leading-relaxed text-tinta-suave">
          Aquí recibirá las respuestas de la institución. {`Cada notificación llegará con su constancia, y le avisaremos ${porCorreoYSms(avisosPorSms)}.`}
        </p>
        <Boton asChild variante="secundario">
          <Link to={RUTAS.administrado.tramites}>Presentar mi primer trámite</Link>
        </Boton>
      </div>
    )
  }
  return (
    <ul aria-label="Sus solicitudes" className="flex flex-col gap-2">
      {consulta.data.expedientes.map((expediente) => {
        const porPagar = expediente.estado === 'pendiente_pago'
        const pagoEnCurso = porPagar && expediente.pagoEnCurso === true
        return (
          <li key={expediente.id} className="flex flex-col gap-1 rounded-tarjeta border border-filete bg-papel-claro px-3 py-3">
            <div className="flex items-start justify-between gap-2">
              <p className="font-titulo text-lg">{expediente.numero}</p>
              <div className="flex flex-wrap justify-end gap-1.5">
                <Sello>{textoDelEstado(expediente.estado)}</Sello>
                {pagoEnCurso ? <SelloDePagoEnCurso /> : null}
              </div>
            </div>
            <p className="text-base">{expediente.tramite}</p>
            {expediente.paraBeneficiario ? <p className="text-sm text-tinta-suave">{`Para ${expediente.paraBeneficiario}`}</p> : null}
            {/* T364 (observación 16): pendiente de pago, el botón reemplaza a la nota. */}
            {!porPagar && expediente.nota ? <p className="text-sm text-tinta-suave">{expediente.nota}</p> : null}
            {pagoEnCurso ? <AdvertenciaDePagoEnCurso /> : null}
            <div className="flex flex-wrap items-center gap-x-4 gap-y-1">
              {porPagar ? (
                <Boton asChild>
                  <Link
                    to={rutaDelPago(expediente.id)}
                    aria-label={pagoEnCurso ? `Continuar el pago del ${expediente.numero}` : `Pagar ahora el ${expediente.numero}`}
                  >
                    {pagoEnCurso ? 'Continuar el pago' : 'Pagar ahora'}
                  </Link>
                </Boton>
              ) : null}
              <Link
                to={rutaDelExpediente(expediente.id)}
                aria-label={`Ver seguimiento del ${expediente.numero}`}
                className="inline-flex min-h-11 items-center self-start text-base text-lacre underline"
              >
                Ver seguimiento
              </Link>
            </div>
          </li>
        )
      })}
    </ul>
  )
}

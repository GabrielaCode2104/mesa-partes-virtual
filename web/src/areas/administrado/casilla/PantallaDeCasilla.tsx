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
import { Link, Navigate } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi } from '../../../api/errores'
import { textoDelEstado, useMisConstancias, useMisExpedientes } from '../../../api/presentacion'
import { Aviso, Boton, Filete, Sello } from '../../../componentes'
import { RUTAS, rutaDeLaConstancia, rutaDelExpediente, rutaDelPago } from '../../../rutas/areas'
import { TITULOS_DE_CONSTANCIA } from '../expedientes/PantallaDeSeguimiento'
import { AdvertenciaDePagoEnCurso, SelloDePagoEnCurso } from '../pago/PagoEnCurso'

const MESES_EN_ROMANO = ['I', 'II', 'III', 'IV', 'V', 'VI', 'VII', 'VIII', 'IX', 'X', 'XI', 'XII'] as const
const ZONA = 'America/Lima'

/** Partes de la fecha en la zona horaria de Perú (America/Lima, R-18). */
function partesDeLaFecha(iso: string): { dia: number; mes: number; anio: number } {
  const partes = new Intl.DateTimeFormat('es-PE', { timeZone: ZONA, day: 'numeric', month: 'numeric', year: 'numeric' }).formatToParts(new Date(iso))
  const valor = (tipo: string) => Number(partes.find((parte) => parte.type === tipo)?.value)
  return { dia: valor('day'), mes: valor('month'), anio: valor('year') }
}

function fechaLarga(iso: string): string {
  return new Intl.DateTimeFormat('es-PE', { timeZone: ZONA, day: 'numeric', month: 'long', year: 'numeric' }).format(new Date(iso))
}

function fechaDelSello(iso: string): string {
  const { dia, mes, anio } = partesDeLaFecha(iso)
  return `${dia}·${MESES_EN_ROMANO[mes - 1] ?? ''}·${String(anio).slice(-2)}`
}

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

  return (
    <div className="flex flex-col gap-4">
      {sesion.data?.nombres ? <p className="text-sm text-tinta-suave">{`Casilla de ${sesion.data.nombres}`}</p> : null}
      <div className="flex items-start justify-between gap-3">
        <div>
          <h1 className="font-titulo text-2xl leading-snug">Su casilla electrónica</h1>
          <p className="mt-1.5 text-base text-tinta-suave">Domicilio digital ante la institución</p>
        </div>
        <div
          role="img"
          aria-label={`Sello: casilla activa desde el ${fechaLarga(activadaEn)}`}
          className="flex size-19 shrink-0 -rotate-12 items-center justify-center rounded-full border-2 border-cuero-verde text-center text-[0.6875rem] leading-snug tracking-widest text-cuero-verde"
        >
          <span aria-hidden="true">
            CASILLA
            <br />
            ACTIVA
            <br />
            {fechaDelSello(activadaEn)}
          </span>
        </div>
      </div>
      {/* T365 (FR-279): presentar otro trámite es la acción principal de la casilla. */}
      <Boton asChild anchoCompleto>
        <Link to={RUTAS.administrado.tramites}>Presentar un trámite</Link>
      </Boton>
      <div className="grid grid-cols-3 gap-2">
        {contadoresVisibles.map(({ rotulo, cantidad }) => (
          <div key={rotulo} className="rounded-tarjeta bg-papel-viejo px-2 py-3 text-center">
            <p className="font-titulo text-2xl">{cantidad}</p>
            <p className="mt-1 text-sm">{rotulo}</p>
          </div>
        ))}
      </div>
      <Filete />
      <PestanasDeLaCasilla cliente={cliente} contadores={contadores} />
    </div>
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
 * son y el enlace al seguimiento; Documentos, sus constancias (T366); Avisos explica dónde estarán hasta el corte 5.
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
        {elegida === 'avisos' ? (
          <p className="py-2 text-base text-tinta-suave">No tiene avisos. Aquí verá los avisos de la institución sobre sus trámites, como un plazo por vencer.</p>
        ) : null}
        {elegida === 'documentos' ? <Documentos cliente={cliente} /> : null}
      </div>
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
            <p className="text-sm text-tinta-suave">{`Emitida el ${fechaLarga(constancia.emitidaEn)}`}</p>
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
          Aquí recibirá las respuestas de la institución. Cada notificación llegará con su constancia, y le avisaremos por correo y SMS.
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

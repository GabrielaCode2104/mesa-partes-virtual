/*
 * Pantallas 41 (resumen antes de pagar) y 42 (redirección a Mercado Pago) (T274; FR-216, FR-217, FR-224, FR-259). El botón inicia
 * el pago sin cuerpo: el monto lo fija la institución según su TUPA y el servidor lo toma del expediente. Antes del botón se avisa
 * que el pago no se devuelve automáticamente si el trámite se deniega. El aviso de entorno de prueba depende del modo de la
 * credencial guardada (`obtenerEstadoDelPago`), no de un selector de la interfaz.
 *
 * El monto sale del expediente (`costo`, enmienda 9, FR-282), así se ve también al entrar directo, sin pasar por la pantalla 40.
 * Solo se muestra: nunca se envía al iniciar el pago. Después de iniciar, manda el de `PagoIniciado.monto`.
 */
import { useMutation } from '@tanstack/react-query'
import { CreditCard, LockKeyhole } from 'lucide-react'
import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import { iniciarPago, useEstadoDelPago, type PagoIniciado } from '../../../api/pagos'
import { useMiExpediente } from '../../../api/presentacion'
import { Aviso, Boton, DosColumnas, Tarjeta } from '../../../componentes'
import { RUTAS, rutaDelExpediente } from '../../../rutas/areas'
import { Cargando } from '../presentacion/comunes'
import { formatearCosto } from '../tramites/formatos'

interface Propiedades {
  expedienteId: string
  cliente?: typeof clienteDeApi
  /** Lleva el navegador a la página de pago; las pruebas lo reemplazan. */
  irA?: (url: string) => void
}

// FR-289: la página de pago se abre en la misma pestaña, nunca en una ventana nueva.
const irAPorDefecto = (url: string) => window.location.assign(url)

export function PantallaDePago({ expedienteId, cliente = clienteDeApi, irA = irAPorDefecto }: Propiedades) {
  const expediente = useMiExpediente(expedienteId, cliente)
  const estado = useEstadoDelPago(expedienteId, cliente)
  const [error, setError] = useState<{ codigo: string; vez: number }>()
  const [iniciado, setIniciado] = useState<PagoIniciado>()

  const inicio = useMutation({
    mutationFn: () => iniciarPago(expedienteId, cliente),
    onMutate: () => setError(undefined),
    onSuccess: setIniciado,
    onError: (fallo) => setError({ codigo: fallo instanceof ErrorDeApi ? fallo.codigo : '', vez: Date.now() }),
  })

  // Primero se muestra la pantalla 42 y después se deja la aplicación.
  useEffect(() => {
    if (iniciado !== undefined) {
      irA(iniciado.urlDePago)
    }
  }, [iniciado, irA])

  if (iniciado !== undefined) {
    const aPagar = iniciado.monto ?? expediente.data?.costo
    return (
      <div role="status" className="flex flex-col items-center gap-4 py-10 text-center">
        <div aria-hidden="true" className="size-14 animate-spin rounded-full border-[5px] border-filete border-t-lacre" />
        <h1 className="font-titulo text-2xl leading-snug">Lo llevamos a Mercado Pago</h1>
        <p className="text-base text-tinta-suave">
          {aPagar === undefined
            ? 'Pagará en la página segura de Mercado Pago. No cierre esta ventana.'
            : `Pagará ${formatearCosto(aPagar)} en la página segura de Mercado Pago. No cierre esta ventana.`}
        </p>
        <p className="text-sm text-tinta-suave">
          Cuando termine, volverá aquí automáticamente. Nunca escriba los datos de su tarjeta fuera de la página de Mercado Pago.
        </p>
        <Boton asChild variante="secundario">
          <Link to={rutaDelExpediente(expedienteId)}>Cancelar y volver</Link>
        </Boton>
      </div>
    )
  }

  if (expediente.isPending) {
    return <Cargando texto="Cargando su expediente…" />
  }
  if (expediente.isError) {
    return (
      <div className="flex flex-col gap-4 py-4">
        <Aviso tono="error">
          {expediente.error instanceof ErrorDeApi && expediente.error.estado === 404
            ? 'No encontramos este expediente entre los suyos.'
            : mensajeParaCodigo(expediente.error instanceof ErrorDeApi ? expediente.error.codigo : undefined)}
        </Aviso>
        <Boton asChild variante="secundario" anchoCompleto>
          <Link to={RUTAS.administrado.casilla}>Ir a mi casilla</Link>
        </Boton>
      </div>
    )
  }

  const datos = expediente.data
  const monto = datos.costo
  const volver = (
    <Link to={rutaDelExpediente(expedienteId)} className="inline-flex min-h-11 items-center text-base">
      ‹ Volver a mi expediente
    </Link>
  )

  if (datos.estado !== 'pendiente_pago') {
    return (
      <div className="flex flex-col gap-4 py-4">
        {volver}
        <h1 className="font-titulo text-2xl leading-snug">Pagar su trámite</h1>
        <Aviso>{mensajeParaCodigo('pago_no_pendiente')}</Aviso>
        <Boton asChild anchoCompleto>
          <Link to={rutaDelExpediente(expedienteId)}>Ver mi expediente</Link>
        </Boton>
      </div>
    )
  }

  const sinPagos = error?.codigo === 'pagos_no_habilitados'
  const enPrueba = estado.data !== undefined && estado.data.modo !== undefined && estado.data.modo !== 'produccion'
  return (
    <div className="flex flex-col gap-4 py-4">
      {volver}
      <h1 className="font-titulo text-2xl leading-snug">Pagar su trámite</h1>
      {/* T382 (RNF-30): el resumen del pago a la izquierda; las advertencias y el botón de pagar, a la derecha. */}
      <DosColumnas
        izquierda={
          <>
      {enPrueba ? (
        <Aviso>
          <p className="font-semibold">Entorno de prueba</p>
          <p>No se cobrará dinero real. Use una tarjeta de prueba de Mercado Pago.</p>
        </Aviso>
      ) : null}
      <Tarjeta>
        <dl className="grid grid-cols-[max-content_1fr] gap-x-3.5 gap-y-2 text-base">
          <dt className="text-tinta-suave">Expediente</dt>
          <dd className="font-semibold">{datos.numero}</dd>
          <dt className="text-tinta-suave">Trámite</dt>
          <dd className="font-semibold">{datos.tramite}</dd>
        </dl>
        {monto === undefined ? null : (
          <>
            <div aria-hidden="true" className="my-3 h-px bg-dorado" />
            <p className="text-sm text-tinta-suave">Monto a pagar</p>
            <p className="font-titulo text-3xl">{formatearCosto(monto)}</p>
            <p className="mt-1.5 text-sm text-tinta-suave">Este monto lo fija la institución según su TUPA. No se puede modificar.</p>
          </>
        )}
      </Tarjeta>
          </>
        }
        derecha={
          <>
      <div className="flex items-start gap-2.5">
        <LockKeyhole aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-cuero-verde" />
        <p className="text-base">
          <strong>Puede pagar con tarjeta o Yape.</strong> Pagará en la página segura de Mercado Pago. Esta plataforma{' '}
          <strong>nunca recibe ni guarda los datos de su tarjeta</strong>.
        </p>
      </div>
      <Aviso>
        <p className="font-semibold">Antes de pagar</p>
        <p>
          Si el trámite se deniega, el pago <strong>no se devuelve automáticamente</strong>. La devolución solo la evalúa la institución,
          de forma manual.
        </p>
      </Aviso>
      {error === undefined ? null : <ErrorAlIniciar key={error.vez} codigo={error.codigo} />}
      <Boton anchoCompleto cargando={inicio.isPending} disabled={sinPagos} onClick={() => inicio.mutate()}>
        <CreditCard aria-hidden="true" className="size-5" />
        {monto === undefined ? 'Pagar con Mercado Pago' : `Pagar ${formatearCosto(monto)} con Mercado Pago`}
      </Boton>
          </>
        }
      />
    </div>
  )
}

/** Error al iniciar el pago con lo que ocurrió y cómo seguir (RNF-16). */
function ErrorAlIniciar({ codigo }: { codigo: string }) {
  if (codigo === 'pagos_no_habilitados') {
    return (
      <Aviso tono="error">
        <p className="font-semibold">No se puede pagar en línea por ahora</p>
        <p>La institución todavía no habilitó el pago en línea. Comuníquese con la institución para pagar de otra forma. Su expediente sigue registrado.</p>
      </Aviso>
    )
  }
  if (codigo === 'pasarela_no_disponible') {
    return (
      <Aviso tono="error">
        <p className="font-semibold">No se pudo iniciar el pago</p>
        <p>No pudimos conectarnos con Mercado Pago. No se le cobró nada. Inténtelo de nuevo en unos minutos.</p>
      </Aviso>
    )
  }
  return <Aviso tono="error">{mensajeParaCodigo(codigo === '' ? undefined : codigo)}</Aviso>
}

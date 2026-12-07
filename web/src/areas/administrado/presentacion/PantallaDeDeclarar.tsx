/*
 * Pantalla 40, paso 4 de 4 de la presentación: revisar, declarar y enviar (T255, FR-207, FR-208, FR-210 a FR-213, FR-261, RNF-16).
 * El resumen muestra el trámite, para quién es, la relación y los documentos. El envío lleva una clave de solicitud
 * (`Idempotency-Key`) que se genera una vez por pantalla: un doble clic o un reintento tras un error de red devuelven el mismo
 * expediente. Los bloqueos del servidor (trámite retirado, institución sin horario o desactivada) se explican con el foco en el
 * mensaje y sin perder lo marcado. Al terminar se muestran el número y los enlaces a la constancia y al seguimiento.
 */
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useRef, useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import { CLAVE_DE_MIS_EXPEDIENTES, useBorrador, type ExpedientePresentado } from '../../../api/presentacion'
import { Aviso, Boton, NombreDeArchivo, Sello, Tarjeta } from '../../../componentes'
import { RUTAS, rutaDeDocumentos, rutaDeLaConstancia, rutaDelExpediente, rutaDelPago } from '../../../rutas/areas'
import { ErrorDeCarga } from '../../institucion/comunes'
import { formatearCosto, formatearPlazo } from '../tramites/formatos'
import { AsistenteDePresentacion, avisoDeBorrador, CabeceraDelPaso, Cargando, PieDelPaso, useNombreDelSolicitante } from './comunes'

export interface PropiedadesDeDeclarar {
  cliente?: typeof clienteDeApi
  borradorId: string
}

const TEXTO_DE_LA_RELACION: Record<string, string> = { padre: 'Padre', madre: 'Madre', apoderado: 'Apoderado, con carta poder simple' }

/** Una fila de la lista del resumen: la etiqueta a la izquierda y el valor a la derecha desde 1024 px. */
function FilaDelResumen({ etiqueta, fuerte = false, children }: { etiqueta: string; fuerte?: boolean; children: ReactNode }) {
  return (
    <div className="lg:grid lg:grid-cols-[12.5rem_minmax(0,1fr)] lg:gap-5">
      <dt className="text-sm text-tinta-tenue lg:text-base lg:text-tinta-suave">{etiqueta}</dt>
      <dd className={fuerte ? 'font-semibold' : 'lg:font-semibold'}>{children}</dd>
    </div>
  )
}

export function PantallaDeDeclarar({ cliente = clienteDeApi, borradorId }: PropiedadesDeDeclarar) {
  const consultas = useQueryClient()
  const consulta = useBorrador(borradorId, cliente)
  const solicitante = useNombreDelSolicitante(cliente)
  const clave = useRef<string>(crypto.randomUUID())
  const [declara, setDeclara] = useState(false)
  const [error, setError] = useState<{ mensaje: string; vez: number } | undefined>()
  const [presentado, setPresentado] = useState<ExpedientePresentado | undefined>()

  function mostrarError(mensaje: string) {
    setError((anterior) => ({ mensaje, vez: (anterior?.vez ?? 0) + 1 }))
  }

  const enviar = useMutation({
    mutationFn: () =>
      resolver(
        cliente.POST('/presentaciones/borradores/{borradorId}/enviar', {
          params: { path: { borradorId }, header: { 'Idempotency-Key': clave.current } },
          body: { declaracionDeVeracidad: true },
        }),
      ),
    onSuccess: (expediente) => {
      setPresentado(expediente)
      void consultas.invalidateQueries({ queryKey: CLAVE_DE_MIS_EXPEDIENTES })
      void consultas.invalidateQueries({ queryKey: ['casilla'] })
    },
    onError: (fallo) => mostrarError(fallo instanceof ErrorDeApi ? fallo.message : mensajeParaCodigo(undefined)),
  })

  function alEnviar() {
    if (enviar.isPending) {
      return
    }
    if (!declara) {
      mostrarError(mensajeParaCodigo('declaracion_requerida'))
      return
    }
    setError(undefined)
    enviar.mutate()
  }

  if (presentado !== undefined) {
    return (
      <div className="flex flex-col gap-4 py-4">
        <Aviso tono="exito">Su trámite se presentó correctamente. Le enviamos el número a su correo.</Aviso>
        <h1 className="font-titulo text-2xl leading-snug">Trámite presentado</h1>
        <Tarjeta>
          <p className="text-sm text-tinta-tenue">Número de expediente</p>
          <p className="font-titulo text-3xl tracking-wide">{presentado.numero}</p>
          <p className="mt-2 text-base">
            {presentado.debePagar
              ? `Su expediente queda pendiente de pago de ${formatearCosto(presentado.costo ?? '0.00')}. El plazo de atención empieza cuando se confirme el pago.`
              : 'Su expediente ya está en revisión. El plazo de atención empezó a contar.'}
          </p>
        </Tarjeta>
        {/* T376 (observación 14): un solo botón principal. Con costo es «Pagar ahora»; sin costo, «Ir a mi casilla». */}
        {presentado.debePagar === true ? (
          // T368: la pantalla 41 lee el monto del expediente; no viaja en la navegación.
          <Boton asChild anchoCompleto>
            <Link to={rutaDelPago(presentado.id)}>Pagar ahora</Link>
          </Boton>
        ) : (
          <Boton asChild anchoCompleto>
            <Link to={RUTAS.administrado.casilla}>Ir a mi casilla</Link>
          </Boton>
        )}
        {presentado.constanciaId === undefined ? null : (
          <Boton asChild variante="secundario" anchoCompleto>
            <Link to={rutaDeLaConstancia(presentado.constanciaId)}>Ver constancia de presentación</Link>
          </Boton>
        )}
        <Boton asChild variante="secundario" anchoCompleto>
          <Link to={rutaDelExpediente(presentado.id)}>Ver el seguimiento</Link>
        </Boton>
      </div>
    )
  }

  if (consulta.isPending) {
    return <Cargando texto="Cargando su solicitud…" />
  }
  if (consulta.isError) {
    return (
      avisoDeBorrador(consulta.error, RUTAS.administrado.casilla, 'Ir a mi casilla') ?? (
        <ErrorDeCarga error={consulta.error} alReintentar={() => void consulta.refetch()} />
      )
    )
  }

  const borrador = consulta.data
  const esPropio = borrador.paraQuien === 'propio'
  const conCosto = Number(borrador.tramite.costo) !== 0
  return (
    <AsistenteDePresentacion paso={4} tramiteId={borrador.tramite.id} tramite={{ nombre: borrador.tramite.nombre }}>
    <div className="flex flex-col gap-4 lg:gap-5">
      <CabeceraDelPaso
        paso={4}
        titulo="Revise y envíe su trámite"
        descripcion="Confirme los datos antes de presentar el trámite."
        tramite={{ nombre: borrador.tramite.nombre, costo: borrador.tramite.costo }}
      />
      {error === undefined ? null : (
        <Aviso key={error.vez} tono="error">
          {error.mensaje}
        </Aviso>
      )}
      {/* T415 (RNF-31): una sola columna; el resumen, el aviso del pago, la declaración y el pie con «Volver» y «Enviar trámite». */}
      <section aria-labelledby="resumen" className="flex flex-col gap-2">
        <h2 id="resumen" className="font-titulo text-lg">
          Resumen
        </h2>
        <Tarjeta className="lg:border-0 lg:bg-transparent lg:p-0">
          {/* T424: lista de etiqueta y valor como en el prototipo (RNF-31); en el celular cada fila apila la etiqueta sobre el valor. */}
          <dl className="flex flex-col gap-2 text-base lg:gap-3">
            {solicitante === undefined ? null : (
              <FilaDelResumen etiqueta="Solicitante">{`${solicitante} (usted)`}</FilaDelResumen>
            )}
            <FilaDelResumen etiqueta="Para">{esPropio ? 'Usted' : 'Un estudiante que usted representa'}</FilaDelResumen>
            {esPropio ? null : <FilaDelResumen etiqueta="Su relación">{TEXTO_DE_LA_RELACION[borrador.relacion ?? ''] ?? '—'}</FilaDelResumen>}
            <FilaDelResumen etiqueta="Trámite" fuerte>
              {borrador.tramite.nombre}
            </FilaDelResumen>
            <FilaDelResumen etiqueta="Documentos">
              {borrador.adjuntos.length === 0 ? (
                'Sin documentos adjuntos'
              ) : (
                <ul className="flex flex-col gap-1">
                  {borrador.adjuntos.map((adjunto) => (
                    <li key={adjunto.id}>
                      <NombreDeArchivo nombre={adjunto.nombre} />
                    </li>
                  ))}
                </ul>
              )}
            </FilaDelResumen>
            <FilaDelResumen etiqueta="Costo">{conCosto ? formatearCosto(borrador.tramite.costo) : 'Gratuito'}</FilaDelResumen>
            <FilaDelResumen etiqueta="Plazo">{`${formatearPlazo(borrador.tramite.plazoDiasHabiles)} ${conCosto ? 'desde el pago' : 'desde la presentación'}`}</FilaDelResumen>
          </dl>
          {borrador.requisitos.some((r) => r.modalidad === 'declarar') ? (
            <div className="mt-3">
              <p className="text-sm text-tinta-tenue">Además declara</p>
              <ul className="list-disc pl-5 text-base">
                {borrador.requisitos
                  .filter((r) => r.modalidad === 'declarar')
                  .map((r) => (
                    <li key={r.id}>{r.texto}</li>
                  ))}
              </ul>
            </div>
          ) : null}
        </Tarjeta>
      </section>
      {conCosto ? (
        <p className="text-[0.9375rem] leading-normal text-tinta-suave">
          Después de enviar podrá pagar. Su expediente no pasará a revisión hasta que el pago se confirme.
        </p>
      ) : null}
      <label className="flex items-start gap-3 rounded-control border-2 border-borde-campo bg-papel-claro px-3 py-3 text-base">
        <input type="checkbox" checked={declara} onChange={(e) => setDeclara(e.target.checked)} className="mt-1 size-5 shrink-0 accent-tinta-sepia" />
        <span>
          Declaro que los datos {esPropio ? '' : 'del estudiante '}y los documentos que presento son verdaderos, y que sé que una declaración falsa
          tiene consecuencias legales.
        </span>
      </label>
      {conCosto ? (
        <Sello tono="aviso" className="self-start">
          {`Trámite con costo de ${formatearCosto(borrador.tramite.costo)}`}
        </Sello>
      ) : null}
      <PieDelPaso volverA={rutaDeDocumentos(borradorId)}>
        <Boton anchoCompleto cargando={enviar.isPending} onClick={alEnviar}>
          {enviar.isPending ? 'Enviando…' : 'Enviar trámite'}
        </Boton>
      </PieDelPaso>
    </div>
    </AsistenteDePresentacion>
  )
}

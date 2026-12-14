/*
 * Pantalla 40, paso 4 de 4 de la presentación: revisar, declarar y enviar (T255, FR-207, FR-208, FR-210 a FR-213, FR-261, RNF-16).
 * El resumen muestra el trámite, para quién es, la relación y los documentos. El envío lleva una clave de solicitud
 * (`Idempotency-Key`) que se genera una vez por pantalla: un doble clic o un reintento tras un error de red devuelven el mismo
 * expediente. Los bloqueos del servidor (trámite retirado, institución sin horario o desactivada) se explican con el foco en el
 * mensaje y sin perder lo marcado. Al terminar se muestran el número y los enlaces a la constancia y al seguimiento.
 */
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { CircleCheck } from 'lucide-react'
import { useRef, useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import { fechaDeLima, horaDeLima } from '../../../api/formatoDeFechas'
import { CLAVE_DE_MIS_EXPEDIENTES, useBorrador, type ExpedientePresentado } from '../../../api/presentacion'
import { AnchoDePantalla, Aviso, Boton, NombreDeArchivo, Sello, Tarjeta } from '../../../componentes'
import { RUTAS, rutaDeDocumentos, rutaDeLaConstancia, rutaDelPago } from '../../../rutas/areas'
import { ErrorDeCarga } from '../../institucion/comunes'
import { formatearCosto, formatearPlazo } from '../tramites/formatos'
import { AsistenteDePresentacion, avisoDeBorrador, CabeceraDelPaso, Cargando, PieDelPaso, useNombreDelSolicitante } from './comunes'

export interface PropiedadesDeDeclarar {
  cliente?: typeof clienteDeApi
  borradorId: string
}

/** Enlace de las acciones que no son la principal (RNF-31, regla 8). */
const ENLACE_SECUNDARIO = 'inline-flex min-h-11 items-center text-base text-lacre underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia'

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
  const [presentadoEn, setPresentadoEn] = useState(() => new Date())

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
      setPresentadoEn(new Date())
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
    // T416 (RNF-31, lienzo versión 41): tarjeta de 45 rem. Con costo «Pagar ahora» es la única acción principal y lo demás son enlaces;
    // sin costo la principal es «Ir a mi casilla». El contrato no devuelve la fecha de presentación ni el nombre del estudiante, así
    // que se usa la hora en que respondió el envío y «Para» dice si es para uno mismo o para un estudiante representado.
    const tramite = consulta.data?.tramite.nombre ?? ''
    const esPropioPresentado = consulta.data?.paraQuien === 'propio'
    return (
      <AnchoDePantalla ancho="asistente" className="flex flex-col gap-4 py-4 lg:py-0">
        <section className="flex flex-col gap-5 lg:rounded-tarjeta lg:border lg:border-filete lg:bg-pergamino lg:px-9 lg:py-8">
          <div className="flex items-center gap-3.5">
            <CircleCheck aria-hidden="true" className="size-10 shrink-0 text-cuero-verde" strokeWidth={1.8} />
            <h1 className="font-titulo text-2xl leading-snug lg:font-normal">Su trámite fue presentado</h1>
          </div>
          <dl className="flex flex-col gap-2 text-base lg:grid lg:grid-cols-[12.5rem_minmax(0,1fr)] lg:gap-x-5 lg:gap-y-3">
            <dt className="text-tinta-suave">Número de expediente</dt>
            <dd className="whitespace-nowrap font-titulo font-semibold lg:font-normal">{presentado.numero}</dd>
            <dt className="text-tinta-suave">Trámite</dt>
            <dd className="font-semibold">{tramite}</dd>
            <dt className="text-tinta-suave">Para</dt>
            <dd className="font-semibold">{esPropioPresentado ? 'Usted' : 'Un estudiante que usted representa'}</dd>
            <dt className="text-tinta-suave">Fecha y hora</dt>
            <dd className="font-semibold">{`${fechaDeLima(presentadoEn)}, ${horaDeLima(presentadoEn)}`}</dd>
            <dt className="text-tinta-suave">Constancia</dt>
            <dd className="font-semibold">Depositada en su casilla</dd>
          </dl>
          {presentado.debePagar === true ? (
            <div role="status" className="rounded-control border-[1.5px] border-borde-campo bg-papel-viejo px-4 py-3.5 text-base leading-normal">
              {`Falta un paso. Pague ${formatearCosto(presentado.costo ?? '0.00')} para que su expediente pase a revisión. Si no paga en 5 días hábiles, se archivará.`}
            </div>
          ) : null}
          <div className="flex flex-col gap-3 lg:flex-row lg:flex-wrap lg:items-center lg:gap-x-6">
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
              <Boton asChild variante="secundario">
                <Link to={rutaDeLaConstancia(presentado.constanciaId)}>Ver la constancia de presentación</Link>
              </Boton>
            )}
            {presentado.debePagar === true ? (
              <Link to={RUTAS.administrado.casilla} className={ENLACE_SECUNDARIO}>
                Ir a mi casilla
              </Link>
            ) : null}
          </div>
        </section>
      </AnchoDePantalla>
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

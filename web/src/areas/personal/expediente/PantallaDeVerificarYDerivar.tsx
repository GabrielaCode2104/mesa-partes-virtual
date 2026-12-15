/*
 * Verificar los requisitos y derivar (pantalla 57, T292, FR-229, FR-235, FR-236, FR-238, FR-266). Mesa de partes marca cada requisito
 * como conforme o no conforme y deriva el expediente al paso siguiente de la ruta sugerida o, con su motivo, a otra área (desvío).
 * Un requisito no conforme impide derivar y lleva a observar con ese requisito ya marcado. Si el expediente ya no está en revisión
 * no se ofrece nada. Al derivar la persona vuelve a su bandeja con el aviso del resultado.
 */
import { useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { useAreasDeGestion, useExpedienteDeGestion, useVerificarYDerivar, type ExpedienteDeGestion } from '../../../api/gestion'
import { Aviso, Boton, CampoDeTexto } from '../../../componentes'
import { RUTAS, rutaDeObservar } from '../../../rutas/areas'
import { ErrorDeCarga } from '../../institucion/comunes'
import type { EstadoConAvisoDeGestion } from '../avisoDeGestion'
import { LARGO_MINIMO_DEL_MOTIVO } from '../DialogoDeMotivo'
import { Cargando, enlaceDelDocumento, ErrorDeLaAccion, ErrorDelExpediente, ResumenDelExpediente, YaNoEstaEnRevision } from './comunes'

type ClienteDeLaApi = typeof clienteDeApi
/** Área de destino; `atendida` en falso si nadie la atiende (enmienda 19, FR-293). */
type Area = { id: string; nombre: string; atendida?: boolean }

export interface PropiedadesDeVerificarYDerivar {
  cliente?: ClienteDeLaApi
  expedienteId: string
}

export function PantallaDeVerificarYDerivar({ cliente = clienteDeApi, expedienteId }: PropiedadesDeVerificarYDerivar) {
  const expediente = useExpedienteDeGestion(expedienteId, cliente)
  const areas = useAreasDeGestion(cliente)

  if (expediente.isError) {
    return <ErrorDelExpediente error={expediente.error} alReintentar={() => void expediente.refetch()} />
  }
  if (areas.isError) {
    return <ErrorDeCarga error={areas.error} alReintentar={() => void areas.refetch()} />
  }
  if (expediente.isPending || areas.isPending) {
    return <Cargando />
  }
  if (!(expediente.data.accionesPermitidas ?? []).includes('verificar_y_derivar')) {
    return <YaNoEstaEnRevision expedienteId={expedienteId} />
  }
  return <Formulario expediente={expediente.data} areas={areas.data} cliente={cliente} alActualizar={() => void expediente.refetch()} />
}

function Formulario({
  expediente,
  areas,
  cliente,
  alActualizar,
}: {
  expediente: ExpedienteDeGestion
  areas: readonly Area[]
  cliente: ClienteDeLaApi
  alActualizar: () => void
}) {
  const navegar = useNavigate()
  const derivar = useVerificarYDerivar(cliente)
  const requisitos = (expediente.requisitosAVerificar ?? []).flatMap((requisito) =>
    requisito.clave === undefined ? [] : [{ clave: requisito.clave, texto: requisito.texto ?? requisito.clave }],
  )
  // El paso sugerido es el primero pendiente. Si el primer paso de la ruta no es el de mesa de partes, el expediente ya lo tiene en
  // curso desde que se presentó y la primera derivación va a ese paso (FR-328). Si su área ya no está activa no se puede proponer.
  const primerPaso = expediente.ruta[0]
  const primerPasoEnCurso = primerPaso?.estado === 'actual' && primerPaso.accion !== 'revisar_requisitos'
  const pendiente = primerPasoEnCurso ? primerPaso.areaId : expediente.ruta.find((paso) => paso.estado === 'pendiente')?.areaId
  const sugerida = pendiente !== undefined && areas.some((area) => area.id === pendiente) ? pendiente : ''

  const [marcas, setMarcas] = useState<Record<string, boolean>>({})
  const [elegida, setElegida] = useState<string | null>(null)
  const [indicacion, setIndicacion] = useState('')
  const [motivo, setMotivo] = useState('')
  const [faltaMotivo, setFaltaMotivo] = useState(false)
  const [sinMarcar, setSinMarcar] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)
  const radios = useRef<Record<string, HTMLInputElement | null>>({})
  const campoDelMotivo = useRef<HTMLTextAreaElement>(null)
  const campoDelDestino = useRef<HTMLSelectElement>(null)

  const destino = elegida ?? sugerida
  const esDesvio = destino !== sugerida
  // Enmienda 19 (FR-293): no se deriva a un área que nadie atiende; se avisa antes de enviar.
  const areaDelDestino = areas.find((area) => area.id === destino)
  const destinoSinPersonal = areaDelDestino?.atendida === false
  const noConformes = requisitos.filter((requisito) => marcas[requisito.clave] === false)

  function marcar(clave: string, conforme: boolean) {
    setMarcas((actuales) => ({ ...actuales, [clave]: conforme }))
    setSinMarcar(null)
  }

  function enviar(evento: FormEvent) {
    evento.preventDefault()
    setError(null)
    const faltante = requisitos.find((requisito) => marcas[requisito.clave] === undefined)
    if (faltante !== undefined) {
      setSinMarcar(`Falta marcar el requisito «${faltante.texto}».`)
      radios.current[faltante.clave]?.focus()
      return
    }
    if (destino === '') {
      return
    }
    if (destinoSinPersonal) {
      campoDelDestino.current?.focus()
      return
    }
    const motivoLimpio = motivo.trim()
    if (esDesvio && motivoLimpio.length < LARGO_MINIMO_DEL_MOTIVO) {
      setFaltaMotivo(true)
      campoDelMotivo.current?.focus()
      return
    }
    const indicacionLimpia = indicacion.trim()
    const nombreDelDestino = areas.find((area) => area.id === destino)?.nombre ?? 'el área elegida'
    derivar.mutate(
      {
        expedienteId: expediente.id,
        versionEsperada: expediente.version,
        verificaciones: requisitos.map((requisito) => ({ clave: requisito.clave, conforme: marcas[requisito.clave] === true })),
        areaId: destino,
        ...(indicacionLimpia === '' ? {} : { indicacion: indicacionLimpia }),
        ...(esDesvio ? { motivoDesvio: motivoLimpio } : {}),
      },
      {
        onSuccess: () => {
          const aviso = `El expediente ${expediente.numero} se derivó a ${nombreDelDestino}${esDesvio ? ' como desvío de la ruta sugerida' : ''}.`
          void navegar(RUTAS.institucion.bandeja, { state: { avisoDeGestion: aviso } satisfies EstadoConAvisoDeGestion })
        },
        onError: setError,
      },
    )
  }

  return (
    <form onSubmit={enviar} noValidate className="flex flex-col gap-6">
      <h1 className="font-titulo text-2xl leading-snug">Verificar los requisitos y derivar</h1>
      <ResumenDelExpediente expediente={expediente} />

      {error === null ? null : <ErrorDeLaAccion error={error} alActualizar={() => {
        setError(null)
        alActualizar()
      }} />}

      <div className="flex flex-col gap-3">
        {requisitos.map((requisito) => {
          // Enmienda 19 (FR-292): se verifica el documento vigente; el reemplazado por una subsanación queda aparte con su marca.
          const documentos = expediente.adjuntos.filter((adjunto) => adjunto.requisitoId === requisito.clave)
          const vigentes = documentos.filter((documento) => documento.reemplazado !== true)
          const reemplazados = documentos.filter((documento) => documento.reemplazado === true)
          return (
            <fieldset key={requisito.clave} className="flex flex-col gap-2 rounded-tarjeta border border-filete p-4">
              <legend className="px-1 text-base font-semibold">{requisito.texto}</legend>
              {vigentes.map((documento) => (
                <div key={documento.id} className="flex flex-col">
                  <a href={enlaceDelDocumento(expediente.id, documento.id)} className="w-fit text-base underline">
                    {`Ver ${documento.nombre}`}
                  </a>
                  {documento.rol === 'subsanacion' ? <span className="text-sm font-semibold text-lacre">Documento corregido en la subsanación</span> : null}
                </div>
              ))}
              {reemplazados.length === 0 ? null : (
                <ul aria-label="Documentos reemplazados" className="flex flex-col gap-1 text-tinta-suave">
                  {reemplazados.map((documento) => (
                    <li key={documento.id} className="flex flex-wrap items-baseline gap-x-2">
                      <a href={enlaceDelDocumento(expediente.id, documento.id)} className="text-base underline">
                        {`Ver ${documento.nombre}`}
                      </a>
                      <span className="text-sm">Reemplazado</span>
                    </li>
                  ))}
                </ul>
              )}
              <div className="flex flex-wrap gap-x-6 gap-y-1">
                {[
                  { valor: true, etiqueta: 'Conforme' },
                  { valor: false, etiqueta: 'No conforme' },
                ].map((opcion) => (
                  <label key={opcion.etiqueta} className="flex min-h-11 items-center gap-2 text-base">
                    <input
                      type="radio"
                      name={`requisito-${requisito.clave}`}
                      checked={marcas[requisito.clave] === opcion.valor}
                      onChange={() => marcar(requisito.clave, opcion.valor)}
                      ref={opcion.valor ? (campo) => void (radios.current[requisito.clave] = campo) : undefined}
                      className="size-5"
                    />
                    {opcion.etiqueta}
                  </label>
                ))}
              </div>
            </fieldset>
          )
        })}
        {sinMarcar === null ? null : (
          <p role="alert" className="text-sm font-semibold text-lacre">
            {sinMarcar}
          </p>
        )}
      </div>

      <div className="flex flex-col gap-1.5">
        <label htmlFor="destino-de-la-derivacion" className="font-texto text-base font-semibold">
          Derivar a
        </label>
        <select
          id="destino-de-la-derivacion"
          ref={campoDelDestino}
          value={destino}
          aria-describedby={destinoSinPersonal ? 'destino-sin-personal' : undefined}
          onChange={(evento) => {
            setElegida(evento.target.value)
            setFaltaMotivo(false)
          }}
          className="min-h-11 rounded-control border-2 border-borde-campo bg-papel-claro px-3 py-2 font-texto text-campo"
        >
          {destino === '' ? <option value="">Elija un área</option> : null}
          {areas.map((area) => (
            <option key={area.id} value={area.id}>
              {area.atendida === false ? `${area.nombre} (sin personal)` : area.nombre}
            </option>
          ))}
        </select>
        {destinoSinPersonal ? (
          <div id="destino-sin-personal">
            <Aviso>{`Nadie atiende ${areaDelDestino.nombre} en este momento. Elija otra área o pida al administrador que asigne a alguien.`}</Aviso>
          </div>
        ) : null}
        {esDesvio ? (
          <p className="text-sm text-tinta-suave">Esta derivación se registrará como desvío de la ruta sugerida.</p>
        ) : (
          <p className="text-sm text-tinta-suave">Siguiente paso de la ruta sugerida.</p>
        )}
      </div>

      {esDesvio ? (
        <CampoDeTexto
          etiqueta="Motivo del desvío"
          valor={motivo}
          alCambiar={(valor) => {
            setMotivo(valor)
            setFaltaMotivo(false)
          }}
          requerido
          error={faltaMotivo ? 'Escriba el motivo del desvío con al menos 3 letras.' : undefined}
          referencia={campoDelMotivo}
        />
      ) : null}

      <CampoDeTexto etiqueta="Indicación para el área (opcional)" valor={indicacion} alCambiar={setIndicacion} />

      {noConformes.length > 0 ? (
        <div className="flex flex-col gap-2">
          <p className="text-base">Hay requisitos no conformes. No se puede derivar el expediente. Obsérvelo para que el administrado los corrija.</p>
          <div>
            <Boton asChild variante="secundario">
              <Link to={rutaDeObservar(expediente.id, noConformes.map((requisito) => requisito.clave))}>
                Observar con los requisitos no conformes
              </Link>
            </Boton>
          </div>
        </div>
      ) : null}

      <div>
        <Boton type="submit" cargando={derivar.isPending} disabled={noConformes.length > 0}>
          {derivar.isPending ? 'Derivando…' : 'Derivar el expediente'}
        </Boton>
      </div>
    </form>
  )
}

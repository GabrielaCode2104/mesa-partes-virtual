/*
 * Visto bueno y derivación de la oficina que tomó el expediente (T499, FR-313, FR-314): un solo botón principal, «Dar visto bueno y
 * derivar», con el siguiente paso de la ruta como destino por defecto. Elegir otro destino es un desvío y pide el motivo. Es la
 * acción de un paso «Revisar y dar visto bueno»; «Enviar a aprobación» queda para el paso «Aprobar y firmar».
 */
import { useRef, useState, type FormEvent } from 'react'
import { clienteDeApi } from '../../../api/cliente'
import { useAreasDeGestion, useDarVistoBuenoYDerivar, type ExpedienteDeGestion } from '../../../api/gestion'
import { Aviso, Boton, CampoDeTexto } from '../../../componentes'
import { LARGO_MINIMO_DEL_MOTIVO } from '../DialogoDeMotivo'
import { ErrorDeCarga } from '../../institucion/comunes'

type ClienteDeLaApi = typeof clienteDeApi

export interface PropiedadesDeDarVistoBueno {
  cliente: ClienteDeLaApi
  expediente: ExpedienteDeGestion
  /** Con la respuesta de la API el expediente queda al día; recibe el aviso y el expediente nuevo. */
  alTerminar: (mensaje: string, nuevo: ExpedienteDeGestion) => void
  alFallar: (error: unknown) => void
}

export function DarVistoBueno({ cliente, expediente, alTerminar, alFallar }: PropiedadesDeDarVistoBueno) {
  const areas = useAreasDeGestion(cliente)
  const dar = useDarVistoBuenoYDerivar(cliente)
  const siguiente = expediente.ruta.find((paso) => paso.estado === 'pendiente')
  const sugerida = siguiente?.areaId ?? ''
  const [elegida, setElegida] = useState<string | null>(null)
  const [motivo, setMotivo] = useState('')
  const [faltaMotivo, setFaltaMotivo] = useState(false)
  const campoDelMotivo = useRef<HTMLTextAreaElement>(null)
  const campoDelDestino = useRef<HTMLSelectElement>(null)

  if (areas.isError) {
    return <ErrorDeCarga error={areas.error} alReintentar={() => void areas.refetch()} />
  }
  if (areas.isPending) {
    return <p role="status" aria-busy="true" className="text-base">Cargando las áreas…</p>
  }

  const destino = elegida ?? sugerida
  const esDesvio = destino !== sugerida
  const areaDelDestino = areas.data.find((area) => area.id === destino)
  // FR-293: no se deriva a un área que nadie atiende.
  const destinoSinPersonal = areaDelDestino?.atendida === false
  const nombreDelDestino = areaDelDestino?.nombre ?? siguiente?.area ?? 'el área elegida'

  function enviar(evento: FormEvent) {
    evento.preventDefault()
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
    dar.mutate(
      {
        expedienteId: expediente.id,
        versionEsperada: expediente.version,
        ...(esDesvio ? { areaDestinoId: destino, motivo: motivoLimpio } : {}),
      },
      {
        onSuccess: (nuevo) =>
          alTerminar(
            `Dio el visto bueno al expediente ${expediente.numero} y lo derivó a ${nombreDelDestino}${esDesvio ? ' como desvío de la ruta sugerida' : ''}.`,
            nuevo,
          ),
        onError: alFallar,
      },
    )
  }

  return (
    <form onSubmit={enviar} noValidate className="flex flex-col gap-3" aria-label="Dar visto bueno y derivar">
      <div className="flex flex-col gap-1.5">
        <label htmlFor="destino-del-visto-bueno" className="font-texto text-base font-semibold">
          Derivar a
        </label>
        <select
          id="destino-del-visto-bueno"
          ref={campoDelDestino}
          value={destino}
          aria-describedby={destinoSinPersonal ? 'visto-bueno-sin-personal' : undefined}
          onChange={(evento) => {
            setElegida(evento.target.value)
            setFaltaMotivo(false)
          }}
          className="min-h-11 rounded-control border-2 border-borde-campo bg-papel-claro px-3 py-2 font-texto text-campo"
        >
          {destino === '' ? <option value="">Elija un área</option> : null}
          {areas.data.map((area) => (
            <option key={area.id} value={area.id}>
              {area.atendida === false ? `${area.nombre} (sin personal)` : area.nombre}
            </option>
          ))}
        </select>
        {destinoSinPersonal ? (
          <div id="visto-bueno-sin-personal">
            <Aviso>{`Nadie atiende ${nombreDelDestino} en este momento. Elija otra área o pida al administrador que asigne a alguien.`}</Aviso>
          </div>
        ) : (
          <p className="text-sm text-tinta-suave">
            {esDesvio ? 'Esta derivación se registrará como desvío de la ruta sugerida.' : 'Siguiente paso de la ruta sugerida.'}
          </p>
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
      <div>
        <Boton type="submit" cargando={dar.isPending} disabled={destino === ''}>
          {dar.isPending ? 'Derivando…' : 'Dar visto bueno y derivar'}
        </Boton>
      </div>
    </form>
  )
}

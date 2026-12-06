/*
 * Observar el expediente (pantalla 56, T292, FR-231, FR-232, FR-238, FR-263, FR-266). Mesa de partes elige los requisitos que el
 * administrado debe corregir y escribe el motivo. Los requisitos no conformes de la verificación llegan marcados en la dirección
 * (`?requisito=clave`, repetido). La pantalla dice cuántos días hábiles tendrá el administrado, según la institución, y que el plazo
 * de atención se suspende. Al observar la persona vuelve a su bandeja con el aviso del resultado.
 */
import { useRef, useState, type FormEvent } from 'react'
import { useNavigate, useSearchParams } from 'react-router'
import { clienteDeApi } from '../../../api/cliente'
import { useExpedienteDeGestion, useObservarExpediente, type ExpedienteDeGestion } from '../../../api/gestion'
import { Boton } from '../../../componentes'
import { RUTAS } from '../../../rutas/areas'
import type { EstadoConAvisoDeGestion } from '../avisoDeGestion'
import { CampoDeTexto } from '../CampoDeTexto'
import { LARGO_MINIMO_DEL_MOTIVO } from '../DialogoDeMotivo'
import { Cargando, ErrorDeLaAccion, ErrorDelExpediente, ResumenDelExpediente, YaNoEstaEnRevision } from './comunes'

type ClienteDeLaApi = typeof clienteDeApi

export interface PropiedadesDeObservar {
  cliente?: ClienteDeLaApi
  expedienteId: string
}

export function PantallaDeObservar({ cliente = clienteDeApi, expedienteId }: PropiedadesDeObservar) {
  const expediente = useExpedienteDeGestion(expedienteId, cliente)

  if (expediente.isPending) {
    return <Cargando />
  }
  if (expediente.isError) {
    return <ErrorDelExpediente error={expediente.error} alReintentar={() => void expediente.refetch()} />
  }
  if (!(expediente.data.accionesPermitidas ?? []).includes('observar')) {
    return <YaNoEstaEnRevision expedienteId={expedienteId} />
  }
  return <Formulario expediente={expediente.data} cliente={cliente} alActualizar={() => void expediente.refetch()} />
}

/** «3 días hábiles» o «1 día hábil», según la institución. */
function textoDelPlazo(dias: number | undefined): string {
  if (dias === undefined || dias <= 0) {
    return 'El administrado tendrá el plazo de la institución para subsanar. El plazo de atención queda suspendido hasta que subsane.'
  }
  return `El administrado tendrá ${dias === 1 ? '1 día hábil' : `${dias} días hábiles`} para subsanar. El plazo de atención queda suspendido hasta que subsane.`
}

function Formulario({
  expediente,
  cliente,
  alActualizar,
}: {
  expediente: ExpedienteDeGestion
  cliente: ClienteDeLaApi
  alActualizar: () => void
}) {
  const navegar = useNavigate()
  const [parametros] = useSearchParams()
  const observar = useObservarExpediente(cliente)
  const requisitos = (expediente.requisitosAVerificar ?? []).flatMap((requisito) =>
    requisito.clave === undefined ? [] : [{ clave: requisito.clave, texto: requisito.texto ?? requisito.clave }],
  )
  // Las claves de la dirección que no son de este expediente se ignoran.
  const preseleccion = parametros.getAll('requisito').filter((clave) => requisitos.some((requisito) => requisito.clave === clave))

  const [marcados, setMarcados] = useState<readonly string[] | null>(null)
  const [motivo, setMotivo] = useState('')
  const [faltaMotivo, setFaltaMotivo] = useState(false)
  const [sinRequisitos, setSinRequisitos] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const campoDelMotivo = useRef<HTMLTextAreaElement>(null)
  const primeraCasilla = useRef<HTMLInputElement>(null)

  const seleccion = marcados ?? preseleccion

  function alternar(clave: string) {
    setMarcados(seleccion.includes(clave) ? seleccion.filter((marcada) => marcada !== clave) : [...seleccion, clave])
    setSinRequisitos(false)
  }

  function enviar(evento: FormEvent) {
    evento.preventDefault()
    setError(null)
    const motivoLimpio = motivo.trim()
    if (motivoLimpio.length < LARGO_MINIMO_DEL_MOTIVO) {
      setFaltaMotivo(true)
      campoDelMotivo.current?.focus()
      return
    }
    if (seleccion.length === 0) {
      setSinRequisitos(true)
      primeraCasilla.current?.focus()
      return
    }
    observar.mutate(
      {
        expedienteId: expediente.id,
        versionEsperada: expediente.version,
        motivo: motivoLimpio,
        // En el orden en que el expediente los lista, no en el que se marcaron.
        requisitosObservados: requisitos.filter((requisito) => seleccion.includes(requisito.clave)).map((requisito) => requisito.clave),
      },
      {
        onSuccess: () => {
          const aviso = `Observó el expediente ${expediente.numero}. El administrado recibirá el aviso en su casilla.`
          void navegar(RUTAS.institucion.bandeja, { state: { avisoDeGestion: aviso } satisfies EstadoConAvisoDeGestion })
        },
        onError: setError,
      },
    )
  }

  return (
    <form onSubmit={enviar} noValidate className="flex flex-col gap-6">
      <h1 className="font-titulo text-2xl leading-snug">Observar el expediente</h1>
      <ResumenDelExpediente expediente={expediente} />

      {error === null ? null : (
        <ErrorDeLaAccion
          error={error}
          alActualizar={() => {
            setError(null)
            alActualizar()
          }}
        />
      )}

      <fieldset className="flex flex-col gap-1 rounded-tarjeta border border-filete p-4">
        <legend className="px-1 text-base font-semibold">Requisitos observados</legend>
        {requisitos.map((requisito, indice) => (
          <label key={requisito.clave} className="flex min-h-11 items-center gap-2 text-base">
            <input
              type="checkbox"
              checked={seleccion.includes(requisito.clave)}
              onChange={() => alternar(requisito.clave)}
              ref={indice === 0 ? primeraCasilla : undefined}
              className="size-5"
            />
            {requisito.texto}
          </label>
        ))}
        {sinRequisitos ? (
          <p role="alert" className="text-sm font-semibold text-lacre">
            Marque al menos un requisito observado.
          </p>
        ) : null}
      </fieldset>

      <p className="text-base">{textoDelPlazo(expediente.plazoSubsanacionDias)}</p>

      <CampoDeTexto
        etiqueta="Motivo de la observación"
        valor={motivo}
        alCambiar={(valor) => {
          setMotivo(valor)
          setFaltaMotivo(false)
        }}
        requerido
        error={faltaMotivo ? 'Escriba el motivo con al menos 3 letras.' : undefined}
        referencia={campoDelMotivo}
      />

      <div>
        <Boton type="submit" cargando={observar.isPending}>
          {observar.isPending ? 'Observando…' : 'Observar el expediente'}
        </Boton>
      </div>
    </form>
  )
}

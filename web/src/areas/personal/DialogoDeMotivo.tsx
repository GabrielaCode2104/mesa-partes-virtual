/*
 * Diálogo que pide un motivo antes de una acción sobre un expediente (T291): archivar como no presentado y, en T292, devolver al
 * área anterior (FR-231, FR-234, FR-263). El motivo lleva al menos 3 letras y como máximo 500 caracteres, como el contrato. Sin
 * motivo no envía nada y deja el foco en el campo con el mensaje (RNF-16).
 */
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Aviso, Boton, Dialogo } from '../../componentes'
import { CampoDeTexto } from './CampoDeTexto'

/** Largo mínimo del motivo que exige el contrato (`minLength: 3`), medido sobre el texto sin espacios de los bordes. */
export const LARGO_MINIMO_DEL_MOTIVO = 3

export interface PropiedadesDelDialogoDeMotivo {
  titulo: string
  /** Texto del botón que confirma («Archivar», «Devolver»). */
  accion: string
  enviando: boolean
  /** Mensaje de error que devolvió el servidor, si lo hubo. */
  error?: string | null
  alConfirmar: (motivo: string) => void
  alCerrar: () => void
}

export function DialogoDeMotivo({ titulo, accion, enviando, error = null, alConfirmar, alCerrar }: PropiedadesDelDialogoDeMotivo) {
  const [motivo, setMotivo] = useState('')
  const [falta, setFalta] = useState(false)
  const campo = useRef<HTMLTextAreaElement>(null)

  // Con el error del servidor el foco va al aviso (lo hace `Aviso`); el del campo solo cuando falta el motivo.
  useEffect(() => {
    if (falta) {
      campo.current?.focus()
    }
  }, [falta])

  function enviar(evento: FormEvent) {
    evento.preventDefault()
    const limpio = motivo.trim()
    if (limpio.length < LARGO_MINIMO_DEL_MOTIVO) {
      setFalta(true)
      // Si ya estaba marcado, el efecto no vuelve a correr: se enfoca aquí también.
      campo.current?.focus()
      return
    }
    setFalta(false)
    alConfirmar(limpio)
  }

  return (
    <Dialogo titulo={titulo} alCerrar={alCerrar}>
      <form onSubmit={enviar} noValidate className="flex flex-col gap-4">
        {error === null ? null : <Aviso tono="error">{error}</Aviso>}
        <CampoDeTexto
          etiqueta="Motivo"
          valor={motivo}
          alCambiar={(valor) => {
            setMotivo(valor)
            setFalta(false)
          }}
          error={falta ? 'Escriba el motivo con al menos 3 letras.' : undefined}
          referencia={campo}
        />
        <div className="flex flex-wrap justify-end gap-3">
          <Boton variante="secundario" onClick={alCerrar}>
            Cancelar
          </Boton>
          <Boton type="submit" cargando={enviando}>
            {accion}
          </Boton>
        </div>
      </form>
    </Dialogo>
  )
}

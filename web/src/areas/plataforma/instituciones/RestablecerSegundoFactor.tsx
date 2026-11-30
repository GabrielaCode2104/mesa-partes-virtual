/*
 * Pantalla 22: restablecer el segundo factor del administrador de una institución (T116, FR-040). Se abre desde la pantalla 14.
 * Exige la referencia de la solicitud formal y una confirmación explícita, y avisa de que la acción queda en la auditoría. La
 * plataforma no accede a ningún dato de la institución: la API solo quita el segundo factor y cierra las sesiones del administrador.
 * Si la API rechaza la acción, el mensaje se muestra dentro del diálogo, junto a la acción, para que no se pierda al cerrarlo.
 */
import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import type { components } from '../../../api/esquema'
import { Aviso, Boton, CampoDeFormulario, Dialogo } from '../../../componentes'

type InstitucionDePlataforma = components['schemas']['InstitucionPlataforma']

export interface PropiedadesDelRestablecimiento {
  institucion: InstitucionDePlataforma
  cliente: typeof clienteDeApi
  alTerminar: (mensaje: string) => Promise<void> | void
  alCerrar: () => void
}

const REFERENCIA_OBLIGATORIA = 'Indique la referencia de la solicitud formal de la institución.'
const SIN_ADMINISTRADOR =
  'No encontramos la institución o todavía no tiene administrador. Si la registró hace poco, reenvíe la invitación del primer administrador.'

export function DialogoDeRestablecimiento({ institucion, cliente, alTerminar, alCerrar }: PropiedadesDelRestablecimiento) {
  const [referencia, setReferencia] = useState('')
  const [confirmado, setConfirmado] = useState(false)
  const restablecer = useMutation({
    mutationFn: () =>
      resolver(
        cliente.POST('/plataforma/instituciones/{institucionId}/administrador/restablecer-segundo-factor', {
          params: { path: { institucionId: institucion.id } },
          body: { referenciaSolicitud: referencia.trim() },
        }),
      ),
    onSuccess: () =>
      alTerminar(
        'Segundo factor restablecido. El administrador deberá configurarlo de nuevo en su siguiente inicio de sesión. La acción quedó registrada en la auditoría.',
      ),
  })
  const puede = referencia.trim() !== '' && confirmado

  const error = restablecer.error
  const errorDeLaReferencia = error instanceof ErrorDeApi && error.codigo === 'validacion' ? REFERENCIA_OBLIGATORIA : undefined
  const mensajeGeneral =
    error === null || errorDeLaReferencia !== undefined
      ? null
      : error instanceof ErrorDeApi
        ? error.codigo === 'no_encontrado'
          ? SIN_ADMINISTRADOR
          : error.message
        : mensajeParaCodigo(undefined)

  return (
    <Dialogo titulo="Restablecer el segundo factor del administrador" alCerrar={alCerrar}>
      <div className="flex flex-col gap-4">
        <p className="font-titulo text-lg">{institucion.nombre}</p>
        <p className="text-base leading-relaxed text-tinta-suave">
          Use esta acción solo cuando la institución presentó una solicitud formal porque su administrador perdió su aplicación
          autenticadora y sus códigos de recuperación.
        </p>
        <ul className="list-disc space-y-1 pl-6 text-base">
          <li>Se quita el segundo factor actual del administrador y se cierran sus sesiones.</li>
          <li>Debe configurarlo de nuevo en su siguiente inicio de sesión.</li>
          <li>Usted no accede a datos de la institución ni a datos personales.</li>
        </ul>
        {mensajeGeneral !== null ? <Aviso tono="error">{mensajeGeneral}</Aviso> : null}
        <CampoDeFormulario
          etiqueta="Referencia de la solicitud formal"
          ayuda="Número del oficio o código del documento con el que la institución lo pidió. Es obligatoria."
          maxLength={200}
          value={referencia}
          onChange={(evento) => setReferencia(evento.target.value)}
          error={errorDeLaReferencia}
        />
        <label className="flex items-start gap-3 text-base leading-relaxed">
          <input
            type="checkbox"
            checked={confirmado}
            onChange={(evento) => setConfirmado(evento.target.checked)}
            className="mt-0.5 size-6 shrink-0 accent-lacre focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-tinta-sepia"
          />
          <span>Confirmo que la institución presentó una solicitud formal y que deseo restablecer el segundo factor de su administrador.</span>
        </label>
        <Aviso tono="nota">
          <p>
            <strong>Esta acción queda registrada en la auditoría</strong> con su usuario, la fecha, la hora y la referencia de la
            solicitud.
          </p>
        </Aviso>
        <div className="flex flex-wrap justify-end gap-3">
          <Boton variante="secundario" onClick={alCerrar}>
            Cancelar
          </Boton>
          <Boton disabled={!puede} cargando={restablecer.isPending} onClick={() => restablecer.mutate()}>
            Restablecer segundo factor
          </Boton>
        </div>
      </div>
    </Dialogo>
  )
}

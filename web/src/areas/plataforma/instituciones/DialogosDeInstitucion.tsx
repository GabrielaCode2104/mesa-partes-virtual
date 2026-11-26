/*
 * Diálogos de las acciones sobre una institución (T086, pantallas 14 y 22): confirmar (desactivar o reactivar),
 * restablecer el segundo factor de su administrador y editar su identidad. Un error de la API se muestra dentro del
 * diálogo, junto a la acción, para que no se pierda al cerrarlo.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import type { components } from '../../../api/esquema'
import { Aviso, Boton, CampoDeFormulario, Dialogo } from '../../../componentes'
import { CamposDeIdentidad, esquemaDeIdentidad, type DatosDeIdentidad } from './CamposDeIdentidad'
import { errorDelLogotipo, subirLogotipo } from './logotipo'

export type InstitucionDePlataforma = components['schemas']['InstitucionPlataforma']

function MensajeDeError({ error }: { error: unknown }) {
  if (error === null || error === undefined) {
    return null
  }
  return <Aviso tono="error">{error instanceof ErrorDeApi ? error.message : mensajeParaCodigo(undefined)}</Aviso>
}

interface PropiedadesDeConfirmacion {
  titulo: string
  descripcion: string
  etiquetaDeConfirmar: string
  alConfirmar: () => Promise<unknown>
  alTerminar: () => void
  alCerrar: () => void
}

/** Pide confirmación antes de una acción que cambia el estado de una institución. */
export function DialogoDeConfirmacion({ titulo, descripcion, etiquetaDeConfirmar, alConfirmar, alTerminar, alCerrar }: PropiedadesDeConfirmacion) {
  const accion = useMutation({ mutationFn: alConfirmar, onSuccess: alTerminar })

  return (
    <Dialogo titulo={titulo} alCerrar={alCerrar}>
      <div className="flex flex-col gap-4">
        <p className="text-base leading-relaxed">{descripcion}</p>
        <MensajeDeError error={accion.error} />
        <div className="flex flex-wrap justify-end gap-3">
          <Boton variante="secundario" onClick={alCerrar}>
            Cancelar
          </Boton>
          <Boton cargando={accion.isPending} onClick={() => accion.mutate()}>
            {etiquetaDeConfirmar}
          </Boton>
        </div>
      </div>
    </Dialogo>
  )
}

interface PropiedadesDeLaInstitucion {
  institucion: InstitucionDePlataforma
  cliente: typeof clienteDeApi
  alTerminar: (mensaje: string) => Promise<void> | void
  alCerrar: () => void
}

/** Restablece el segundo factor del administrador de la institución (FR-040): exige la referencia y una confirmación. */
export function DialogoDeRestablecimiento({ institucion, cliente, alTerminar, alCerrar }: PropiedadesDeLaInstitucion) {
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

  return (
    <Dialogo titulo="Restablecer el segundo factor del administrador" alCerrar={alCerrar}>
      <div className="flex flex-col gap-4">
        <p className="font-titulo text-lg">{institucion.nombre}</p>
        <p className="text-base leading-relaxed text-tinta-suave">
          Use esta acción solo cuando la institución presentó una solicitud formal porque su administrador perdió su aplicación
          autenticadora y sus códigos de recuperación.
        </p>
        <ul className="list-disc space-y-1 pl-6 text-base">
          <li>Se quita el segundo factor actual del administrador.</li>
          <li>Debe configurarlo de nuevo en su siguiente inicio de sesión.</li>
          <li>Usted no accede a datos de la institución ni a datos personales.</li>
        </ul>
        <MensajeDeError error={restablecer.error} />
        <CampoDeFormulario
          etiqueta="Referencia de la solicitud formal"
          ayuda="Número del oficio o código del documento con el que la institución lo pidió. Es obligatoria."
          maxLength={200}
          value={referencia}
          onChange={(evento) => setReferencia(evento.target.value)}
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

const esquemaDelReenvio = z.object({
  nombres: z.string().trim().min(1, 'Escriba los nombres y apellidos.'),
  correo: z.string().trim().pipe(z.email('Escriba un correo electrónico válido.')),
})
type DatosDelReenvio = z.infer<typeof esquemaDelReenvio>

/**
 * Reenvía la invitación del primer administrador (T147, T143, FR-001): sirve cuando la invitación no llegó, venció o se envió a
 * un correo equivocado. Pide solo nombres y correo, nunca el DNI ni el celular; si la institución ya tiene administrador o
 * está desactivada, la API responde con su código y el mensaje se muestra dentro del diálogo.
 */
export function DialogoDeReenvioDeInvitacion({ institucion, cliente, alTerminar, alCerrar }: PropiedadesDeLaInstitucion) {
  const { register, handleSubmit, formState } = useForm<DatosDelReenvio>({ resolver: zodResolver(esquemaDelReenvio) })
  const reenviar = useMutation({
    mutationFn: (datos: DatosDelReenvio) =>
      resolver(
        cliente.POST('/plataforma/instituciones/{institucionId}/administrador/reenviar-invitacion', {
          params: { path: { institucionId: institucion.id } },
          body: { nombres: datos.nombres, correo: datos.correo },
        }),
      ),
    onSuccess: () => alTerminar('Invitación enviada. La persona recibirá un correo para activar su cuenta de administrador.'),
  })

  return (
    <Dialogo titulo="Reenviar la invitación del primer administrador" alCerrar={alCerrar}>
      <form noValidate onSubmit={handleSubmit((datos) => reenviar.mutate(datos))} className="flex flex-col gap-4">
        <p className="font-titulo text-lg">{institucion.nombre}</p>
        <p className="text-base leading-relaxed text-tinta-suave">
          Use esta acción si la invitación no llegó, venció o se envió a un correo equivocado. Las invitaciones anteriores dejan de
          servir. Solo se piden nombres y correo: la persona completa su DNI y su celular al aceptar la invitación.
        </p>
        <MensajeDeError error={reenviar.error} />
        <CampoDeFormulario etiqueta="Nombres y apellidos" autoComplete="off" error={formState.errors.nombres?.message} {...register('nombres')} />
        <CampoDeFormulario
          etiqueta="Correo electrónico"
          type="email"
          autoComplete="off"
          error={formState.errors.correo?.message}
          {...register('correo')}
        />
        <div className="flex flex-wrap justify-end gap-3">
          <Boton variante="secundario" onClick={alCerrar}>
            Cancelar
          </Boton>
          <Boton type="submit" cargando={reenviar.isPending}>
            Enviar invitación
          </Boton>
        </div>
      </form>
    </Dialogo>
  )
}

/** Edita el nombre, el tipo, el color y el logotipo; el subdominio no se cambia (FR-042 diferido). */
export function DialogoDeEdicion({ institucion, cliente, alTerminar, alCerrar }: PropiedadesDeLaInstitucion) {
  const { register, handleSubmit, watch, formState } = useForm<DatosDeIdentidad>({
    resolver: zodResolver(esquemaDeIdentidad),
    defaultValues: {
      nombre: institucion.nombre,
      tipo: institucion.tipo,
      colorInstitucional: institucion.colorInstitucional.toLowerCase(),
    },
  })
  const [archivo, setArchivo] = useState<File | null>(null)
  const [errorDeLogotipo, setErrorDeLogotipo] = useState<string | undefined>()
  const guardar = useMutation({
    mutationFn: async (datos: DatosDeIdentidad) => {
      await resolver(
        cliente.PUT('/plataforma/instituciones/{institucionId}', {
          params: { path: { institucionId: institucion.id } },
          body: { nombre: datos.nombre, tipo: datos.tipo, colorInstitucional: datos.colorInstitucional },
        }),
      )
      if (archivo !== null) {
        await subirLogotipo(cliente, institucion.id, archivo)
      }
    },
    onSuccess: () => alTerminar('Cambios guardados.'),
  })

  function elegirLogotipo(elegido: File | null) {
    const error = elegido === null ? undefined : errorDelLogotipo(elegido)
    setErrorDeLogotipo(error)
    setArchivo(error === undefined ? elegido : null)
  }

  return (
    <Dialogo titulo={`Editar ${institucion.nombre}`} alCerrar={alCerrar}>
      <form noValidate onSubmit={handleSubmit((datos) => guardar.mutate(datos))} className="flex flex-col gap-4">
        <MensajeDeError error={guardar.error} />
        <CamposDeIdentidad
          registrar={(campo) => register(campo)}
          errores={{ nombre: formState.errors.nombre?.message, colorInstitucional: formState.errors.colorInstitucional?.message }}
          color={watch('colorInstitucional')}
          errorDeLogotipo={errorDeLogotipo}
          alElegirLogotipo={elegirLogotipo}
        />
        <div className="flex flex-wrap justify-end gap-3">
          <Boton variante="secundario" onClick={alCerrar}>
            Cancelar
          </Boton>
          <Boton type="submit" cargando={guardar.isPending}>
            Guardar cambios
          </Boton>
        </div>
      </form>
    </Dialogo>
  )
}

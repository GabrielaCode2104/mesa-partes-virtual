/*
 * Diálogos de las acciones sobre una institución (T086, pantalla 14): confirmar (desactivar o reactivar), reenviar la
 * invitación del primer administrador y editar su identidad. Restablecer el segundo factor de su administrador (pantalla 22) vive
 * en `RestablecerSegundoFactor.tsx` (T116). Un error de la API se muestra dentro del diálogo, junto a la acción, para que no se
 * pierda al cerrarlo.
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, mensajeParaCodigo } from '../../../api/errores'
import type { components } from '../../../api/esquema'
import { Aviso, Boton, CampoDeFormulario, Dialogo } from '../../../componentes'
import { CamposDeIdentidad, esquemaDeIdentidad, type DatosDeIdentidad } from './CamposDeIdentidad'
import { subirLogotipo } from './logotipo'
import { useLogotipoElegido } from './useLogotipoElegido'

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

const esquemaDelReenvio = z.object({
  nombres: z.string().trim().min(1, 'Escriba los nombres y apellidos.'),
  correo: z.string().trim().pipe(z.email('Escriba un correo electrónico válido.')),
})
type DatosDelReenvio = z.infer<typeof esquemaDelReenvio>

/**
 * Reenvía la invitación del primer administrador (T147, T143, FR-001): sirve cuando la invitación no llegó, venció o se envió a
 * un correo equivocado. Pide solo nombres y correo, nunca el DNI (el personal no informa celular, enmienda 30); si la institución ya tiene administrador o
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
          servir. Solo se piden nombres y correo. La persona completa su DNI al aceptar la invitación.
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
  // El navegador ajusta el logotipo (512 × 512 px) y lo que se sube es esa versión, la misma de la vista previa (T468, P162).
  const logotipo = useLogotipoElegido()
  const archivo = logotipo.archivo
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

  return (
    <Dialogo titulo={`Editar ${institucion.nombre}`} alCerrar={alCerrar}>
      <form noValidate onSubmit={handleSubmit((datos) => guardar.mutate(datos))} className="flex flex-col gap-4">
        <MensajeDeError error={guardar.error} />
        <CamposDeIdentidad
          registrar={(campo) => register(campo)}
          errores={{ nombre: formState.errors.nombre?.message, colorInstitucional: formState.errors.colorInstitucional?.message }}
          color={watch('colorInstitucional')}
          errorDeLogotipo={logotipo.error}
          alElegirLogotipo={logotipo.elegir}
          vistaDelLogotipo={logotipo.vista}
          ajustandoElLogotipo={logotipo.ajustando}
        />
        <div className="flex flex-wrap justify-end gap-3">
          <Boton variante="secundario" onClick={alCerrar}>
            Cancelar
          </Boton>
          <Boton type="submit" cargando={guardar.isPending} disabled={logotipo.ajustando}>
            Guardar cambios
          </Boton>
        </div>
      </form>
    </Dialogo>
  )
}

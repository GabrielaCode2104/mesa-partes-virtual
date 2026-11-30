/*
 * Pantalla 29: buscar a un administrado por DNI y restablecerle el segundo factor (T126, FR-023). El DNI viaja en el cuerpo de la
 * solicitud (nunca en la dirección), la búsqueda es por DNI exacto y tiene límite de solicitudes; el DNI de la persona encontrada
 * llega enmascarado. La referencia de la solicitud es obligatoria y la acción queda en la auditoría. No sirve para el
 * administrador de la institución: a este lo restablece la plataforma (FR-040).
 */
import { useMutation } from '@tanstack/react-query'
import { useState, type SyntheticEvent } from 'react'
import { Link } from 'react-router'
import { clienteDeApi, resolver } from '../../api/cliente'
import { ErrorDeApi } from '../../api/errores'
import type { components } from '../../api/esquema'
import { Aviso, Boton, CampoDeFormulario, Sello } from '../../componentes'
import { RUTAS } from '../../rutas/areas'
import { CasillaDeConfirmacion, mensajeDe } from './comunes'

type Encontrado = components['schemas']['AdministradoEncontrado']

const MENSAJE_DEL_LIMITE = 'Hizo demasiadas búsquedas seguidas. Espere unos minutos e intente de nuevo.'
const MENSAJE_DEL_FALLO = 'No se pudo completar la búsqueda. Revise su conexión e intente de nuevo.'

export interface PropiedadesDeLaBusqueda {
  cliente?: typeof clienteDeApi
}

export function PantallaDeBuscarAdministrado({ cliente = clienteDeApi }: PropiedadesDeLaBusqueda) {
  const [dni, setDni] = useState('')
  const [errorDelDni, setErrorDelDni] = useState<string | undefined>()
  const [terminado, setTerminado] = useState(false)

  const buscar = useMutation({
    mutationFn: (numero: string) => resolver(cliente.POST('/admin/administrados/buscar', { body: { dni: numero } })),
  })

  function enviar(evento: SyntheticEvent) {
    evento.preventDefault()
    if (!/^[0-9]{8}$/.test(dni)) {
      setErrorDelDni('El DNI debe tener 8 dígitos.')
      return
    }
    setErrorDelDni(undefined)
    buscar.mutate(dni)
  }

  function otraPersona() {
    buscar.reset()
    setDni('')
    setTerminado(false)
  }

  const error = buscar.error
  const sinResultados = error instanceof ErrorDeApi && error.codigo === 'no_encontrado'
  const mensajeDeError = error === null || sinResultados ? null : error instanceof ErrorDeApi && error.estado === 429 ? MENSAJE_DEL_LIMITE : MENSAJE_DEL_FALLO

  return (
    <div className="flex flex-wrap items-start gap-7">
      <div className="flex max-w-xl flex-[999_1_24rem] flex-col gap-4">
        <p className="text-base">
          <Link to={RUTAS.institucion.inicio} className="text-lacre underline">
            Personal
          </Link>{' '}
          / <span aria-current="page">Restablecer el segundo factor de un administrado</span>
        </p>
        <div>
          <h1 className="font-titulo text-2xl leading-snug">Restablecer el segundo factor de un administrado</h1>
          <p className="mt-2 text-base text-tinta-suave">
            Use esta acción solo cuando la persona lo pidió personalmente porque perdió su aplicación autenticadora y sus códigos de
            recuperación. Búsquela por su DNI.
          </p>
        </div>

        {terminado ? (
          <div className="flex flex-col gap-3.5">
            <Aviso tono="exito">
              <p>
                Segundo factor restablecido. La persona podrá configurarlo de nuevo si desea mantenerlo. La acción quedó registrada en la
                auditoría con la referencia indicada.
              </p>
            </Aviso>
            <div>
              <Boton variante="secundario" onClick={otraPersona}>
                Buscar a otra persona
              </Boton>
            </div>
          </div>
        ) : (
          <div className="flex flex-col gap-4">
            <form noValidate onSubmit={enviar} className="flex flex-col gap-1.5">
              <div className="flex flex-wrap items-start gap-3">
                <div className="min-w-0 flex-[1_1_12rem]">
                  <CampoDeFormulario
                    etiqueta="DNI del administrado"
                    inputMode="numeric"
                    autoComplete="off"
                    maxLength={8}
                    ayuda="8 dígitos. El DNI se envía de forma protegida y no queda en la dirección de la página. Cada búsqueda se registra en la auditoría."
                    value={dni}
                    onChange={(evento) => setDni(evento.target.value)}
                    error={errorDelDni}
                  />
                </div>
                <Boton type="submit" cargando={buscar.isPending} className="mt-7">
                  {buscar.isPending ? 'Buscando…' : 'Buscar'}
                </Boton>
              </div>
            </form>
            {sinResultados ? (
              <Informacion>No se encontró un administrado con ese DNI en esta institución. Revise el número e intente de nuevo.</Informacion>
            ) : null}
            {mensajeDeError !== null ? <Aviso tono="error">{mensajeDeError}</Aviso> : null}
            {buscar.data !== undefined ? (
              <PersonaEncontrada
                key={buscar.data.usuarioId}
                persona={buscar.data}
                cliente={cliente}
                alTerminar={() => setTerminado(true)}
                alCancelar={otraPersona}
              />
            ) : null}
          </div>
        )}
      </div>
      <aside aria-label="Qué ocurre al restablecer" className="flex flex-[1_1_16rem] flex-col gap-2.5">
        <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">QUÉ OCURRE AL RESTABLECER</p>
        <ul className="flex list-disc flex-col gap-2.5 rounded-tarjeta bg-papel-viejo py-4 pr-4 pl-9 text-base leading-relaxed">
          <li>Solo se busca por DNI exacto; no hay listas ni búsquedas parciales.</li>
          <li>Se quita el segundo factor actual de la persona.</li>
          <li>La persona decide si lo configura de nuevo.</li>
          <li>Esta función no sirve para el administrador de la institución: eso lo hace la plataforma.</li>
        </ul>
      </aside>
    </div>
  )
}

function PersonaEncontrada({
  persona,
  cliente,
  alTerminar,
  alCancelar,
}: {
  persona: Encontrado
  cliente: typeof clienteDeApi
  alTerminar: () => void
  alCancelar: () => void
}) {
  const [referencia, setReferencia] = useState('')
  const [confirmado, setConfirmado] = useState(false)
  const restablecer = useMutation({
    mutationFn: () =>
      resolver(
        cliente.POST('/admin/personal/{usuarioId}/restablecer-segundo-factor', {
          params: { path: { usuarioId: persona.usuarioId } },
          body: { referenciaSolicitud: referencia.trim() },
        }),
      ),
    onSuccess: alTerminar,
  })

  return (
    <div className="flex flex-col gap-4">
      <section aria-label="Persona encontrada" className="flex flex-wrap items-center justify-between gap-3 rounded-tarjeta border border-filete bg-papel-claro p-4">
        <div>
          <p className="font-titulo text-lg">{persona.nombres}</p>
          <p className="text-base text-tinta-suave">{`DNI ${persona.dniEnmascarado}`}</p>
        </div>
        <div className="flex items-center gap-3">
          <span className="text-xs font-semibold tracking-[0.1em] text-tinta-tenue">SEGUNDO FACTOR</span>
          <Sello tono={persona.segundoFactorActivo ? 'positivo' : 'aviso'}>{persona.segundoFactorActivo ? 'ACTIVO' : 'NO ACTIVADO'}</Sello>
        </div>
      </section>
      {persona.segundoFactorActivo ? (
        <div className="flex flex-col gap-4">
          {restablecer.isError ? <Aviso tono="error">{mensajeDe(restablecer.error)}</Aviso> : null}
          <CampoDeFormulario
            etiqueta="Referencia de la solicitud de la persona"
            ayuda="Es obligatoria: indique cómo la persona hizo su solicitud, por ejemplo el número de la hoja de atención. Máximo 200 caracteres."
            maxLength={200}
            value={referencia}
            onChange={(evento) => setReferencia(evento.target.value)}
          />
          <CasillaDeConfirmacion marcada={confirmado} alCambiar={setConfirmado}>
            Confirmo que la persona solicitó este restablecimiento y que deseo quitar su segundo factor.
          </CasillaDeConfirmacion>
          <Aviso tono="nota">
            <p>
              <strong>Esta acción queda registrada en la auditoría</strong> con su usuario, la fecha, la hora y la referencia de la solicitud.
            </p>
          </Aviso>
          <div className="flex flex-wrap gap-3">
            <Boton disabled={referencia.trim() === '' || !confirmado} cargando={restablecer.isPending} onClick={() => restablecer.mutate()}>
              {restablecer.isPending ? 'Restableciendo…' : 'Restablecer segundo factor'}
            </Boton>
            <Boton variante="secundario" onClick={alCancelar}>
              Cancelar
            </Boton>
          </div>
        </div>
      ) : (
        <Informacion>Esta persona no tiene el segundo factor activo, así que no hay nada que restablecer.</Informacion>
      )}
    </div>
  )
}

/** Información que aparece como resultado de una acción: se anuncia como estado, sin la urgencia de un error. */
function Informacion({ children }: { children: string }) {
  return (
    <p role="status" className="rounded-tarjeta border-2 border-tinta-tenue bg-papel-claro px-4 py-3 text-base leading-relaxed">
      {children}
    </p>
  )
}

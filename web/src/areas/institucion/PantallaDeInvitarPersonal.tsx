/*
 * Pantalla 24: invitar personal (T126, FR-028). La persona recibe un enlace de un solo uso; si ya tiene cuenta de administrado
 * en la institución, la activación agrega el perfil sin duplicarla. Invitar a un administrador de la institución exige una
 * confirmación adicional y avisa de que queda en la auditoría (decisión 2 de la revisión de T072).
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState, type SyntheticEvent } from 'react'
import { Link } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../api/cliente'
import type { components } from '../../api/esquema'
import { Aviso, Boton, CampoDeFormulario } from '../../componentes'
import { RUTAS } from '../../rutas/areas'
import { CasillaDeConfirmacion, CampoDeSeleccion, mensajeDe, ROLES } from './comunes'
import { CLAVE_DEL_PERSONAL } from './PantallaDePersonal'
import { CLAVE_DE_LAS_AREAS } from './PantallaDeAreas'

type RolDePersonal = components['schemas']['RolPersonal']

const ROLES_QUE_SE_INVITAN: readonly RolDePersonal[] = ['mesa_partes', 'responsable_area', 'director', 'administrador_institucion']

const correoValido = z.email()

interface Errores {
  nombres?: string
  correo?: string
}

export interface PropiedadesDeInvitar {
  cliente?: typeof clienteDeApi
}

export function PantallaDeInvitarPersonal({ cliente = clienteDeApi }: PropiedadesDeInvitar) {
  const consultas = useQueryClient()
  const [nombres, setNombres] = useState('')
  const [correo, setCorreo] = useState('')
  const [rol, setRol] = useState<RolDePersonal>('mesa_partes')
  const [areaId, setAreaId] = useState('')
  const [confirmaAdministrador, setConfirmaAdministrador] = useState(false)
  const [errores, setErrores] = useState<Errores>({})
  const [enviada, setEnviada] = useState(false)

  const areas = useQuery({ queryKey: CLAVE_DE_LAS_AREAS, queryFn: () => resolver(cliente.GET('/admin/areas')) })
  const areasActivas = (areas.data ?? []).filter((area) => area.activa)
  const areaElegida = areaId !== '' ? areaId : (areasActivas[0]?.id ?? '')
  const esAdministrador = rol === 'administrador_institucion'

  const invitar = useMutation({
    mutationFn: () =>
      resolver(
        cliente.POST('/admin/personal', {
          body: { nombres: nombres.trim(), correo: correo.trim(), rol, ...(areaElegida === '' ? {} : { areaId: areaElegida }) },
        }),
      ),
    onSuccess: async () => {
      await consultas.invalidateQueries({ queryKey: CLAVE_DEL_PERSONAL })
      setEnviada(true)
      setNombres('')
      setCorreo('')
      setRol('mesa_partes')
      setConfirmaAdministrador(false)
    },
  })

  function enviar(evento: SyntheticEvent) {
    evento.preventDefault()
    const encontrados: Errores = {}
    if (nombres.trim().length < 2) {
      encontrados.nombres = 'Escriba los nombres y apellidos de la persona.'
    }
    if (!correoValido.safeParse(correo.trim()).success) {
      encontrados.correo = 'Escriba un correo válido, por ejemplo nombre@institucion.edu.pe.'
    }
    setErrores(encontrados)
    if (Object.keys(encontrados).length > 0) {
      return
    }
    setEnviada(false)
    invitar.mutate()
  }

  const bloqueado = esAdministrador && !confirmaAdministrador

  return (
    <div className="flex flex-wrap items-start gap-7">
      <form noValidate onSubmit={enviar} className="flex max-w-xl flex-[999_1_24rem] flex-col gap-4">
        <div>
          <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">PERSONAL · NUEVA INVITACIÓN</p>
          <h1 className="mt-1.5 font-titulo text-2xl leading-snug">Invitar personal</h1>
          <p className="mt-2 text-base text-tinta-suave">
            La persona activa su cuenta con el enlace que recibe por correo y completa su DNI y su celular al aceptar.
          </p>
        </div>
        {enviada ? (
          <Aviso tono="exito">
            <p>Invitación enviada. Quedará como INVITADO en la lista de personal hasta que active su cuenta y configure su segundo factor.</p>
          </Aviso>
        ) : null}
        {invitar.isError ? <Aviso tono="error">{mensajeDe(invitar.error)}</Aviso> : null}
        <CampoDeFormulario
          etiqueta="Nombres y apellidos"
          autoComplete="off"
          maxLength={150}
          value={nombres}
          onChange={(evento) => setNombres(evento.target.value)}
          error={errores.nombres}
        />
        <CampoDeFormulario
          etiqueta="Correo electrónico"
          type="email"
          autoComplete="off"
          ayuda="Aquí se envía la invitación. Una persona con cuenta de administrado en esta institución debe usar el mismo correo verificado de su cuenta."
          value={correo}
          onChange={(evento) => setCorreo(evento.target.value)}
          error={errores.correo}
        />
        <div className="grid gap-4 sm:grid-cols-2">
          <CampoDeSeleccion
            etiqueta="Rol"
            value={rol}
            onChange={(evento) => {
              setRol(evento.target.value as RolDePersonal)
              setConfirmaAdministrador(false)
            }}
          >
            {ROLES_QUE_SE_INVITAN.map((codigo) => (
              <option key={codigo} value={codigo}>
                {ROLES[codigo]}
              </option>
            ))}
          </CampoDeSeleccion>
          {areasActivas.length > 0 ? (
            <CampoDeSeleccion etiqueta="Área" value={areaElegida} onChange={(evento) => setAreaId(evento.target.value)}>
              {areasActivas.map((area) => (
                <option key={area.id} value={area.id}>
                  {area.nombre}
                </option>
              ))}
            </CampoDeSeleccion>
          ) : (
            <p className="self-end text-base text-tinta-suave">
              {areas.isPending ? 'Cargando las áreas…' : 'Aún no hay áreas activas. Puede invitar sin área o crear una primero.'}
            </p>
          )}
        </div>
        {esAdministrador ? (
          <div className="flex flex-col gap-3.5">
            <Aviso tono="nota">
              <p>
                <strong>Va a invitar a un administrador de la institución.</strong> Tendrá acceso a las áreas, al personal, al horario, a
                los días inhábiles y a la auditoría, y podrá invitar o dar de baja a otras personas.{' '}
                <strong>La invitación queda registrada en la auditoría</strong> con su usuario, la fecha y la hora.
              </p>
            </Aviso>
            <CasillaDeConfirmacion marcada={confirmaAdministrador} alCambiar={setConfirmaAdministrador}>
              Confirmo que esta persona debe ser administradora de la institución.
            </CasillaDeConfirmacion>
          </div>
        ) : null}
        <div className="flex flex-wrap gap-3">
          <Boton type="submit" disabled={bloqueado} cargando={invitar.isPending}>
            {invitar.isPending ? 'Enviando invitación…' : 'Enviar invitación'}
          </Boton>
          <Boton asChild variante="secundario">
            <Link to={RUTAS.institucion.inicio}>Cancelar</Link>
          </Boton>
        </div>
      </form>
      <aside aria-label="Qué ocurre después" className="flex flex-[1_1_16rem] flex-col gap-2.5">
        <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">QUÉ OCURRE DESPUÉS</p>
        <ul className="flex list-disc flex-col gap-2.5 rounded-tarjeta bg-papel-viejo py-4 pr-4 pl-9 text-base leading-relaxed">
          <li>La persona recibe un correo con un enlace de un solo uso.</li>
          <li>Si aún no tiene cuenta, crea su contraseña y verifica su correo y su celular.</li>
          <li>Si ya tiene cuenta como administrado, se agrega el perfil de personal sin duplicar su cuenta.</li>
          <li>Debe configurar la verificación en dos pasos antes de usar cualquier función.</li>
        </ul>
      </aside>
    </div>
  )
}

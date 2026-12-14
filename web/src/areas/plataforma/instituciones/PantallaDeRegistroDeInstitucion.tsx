/*
 * Pantalla 8: registrar una institución con su primer administrador (T086, FR-001, FR-002, FR-006). Vista previa del
 * encabezado, comprobación de la disponibilidad del subdominio al salir del campo y subida del logotipo después de
 * registrar. El primer administrador se designa solo con nombres y correo: su DNI lo completa la persona al activar la
 * invitación, así que la plataforma nunca lo conoce (sin celular desde la enmienda 30). Al registrar se vuelve a la lista (pantalla 14) con el
 * mensaje de éxito y, si falló, el aviso del logotipo (RNF-27, enmienda 6 del módulo 2).
 */
import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { z } from 'zod'
import { clienteDeApi, resolver } from '../../../api/cliente'
import { ErrorDeApi, aplicarErroresDeCampo, mensajeParaCodigo } from '../../../api/errores'
import { Aviso, Boton, CampoDeFormulario, Filete } from '../../../componentes'
import { DOMINIO_BASE } from '../../../configuracion'
import { SUBDOMINIO_LONGITUD_MAXIMA, SUBDOMINIO_LONGITUD_MINIMA } from '../../../reglasDelServidor'
import { textoDeNombresReservados } from './nombresReservados'
import { RUTAS } from '../../../rutas/areas'
import { iniciales } from '../../comun/portada/PantallaDePortada'
import { CamposDeIdentidad, esquemaDeIdentidad } from './CamposDeIdentidad'
import { subirLogotipo } from './logotipo'
import { useLogotipoElegido } from './useLogotipoElegido'
import type { EstadoDeLaListaDeInstituciones } from './PantallaDeListaDeInstituciones'

// T476: el formato y su mensaje salen de las cifras del servidor (Subdominio.LongitudMinima y LongitudMaxima).
const FORMATO_DE_SUBDOMINIO = new RegExp(
  `^[a-z0-9]([a-z0-9-]{${SUBDOMINIO_LONGITUD_MINIMA - 2},${SUBDOMINIO_LONGITUD_MAXIMA - 2}}[a-z0-9])$`,
)
const MENSAJE_DE_FORMATO = `Use de ${SUBDOMINIO_LONGITUD_MINIMA} a ${SUBDOMINIO_LONGITUD_MAXIMA} caracteres. Pueden ser letras minúsculas, números y guiones, sin guion al inicio ni al final.`

const esquema = esquemaDeIdentidad.extend({
  subdominio: z.string().min(1, 'Escriba el subdominio.').regex(FORMATO_DE_SUBDOMINIO, MENSAJE_DE_FORMATO),
  nombres: z.string().trim().min(1, 'Escriba los nombres y apellidos.'),
  correo: z.string().trim().pipe(z.email('Escriba un correo electrónico válido.')),
})
type Datos = z.infer<typeof esquema>

type Disponibilidad = 'sin_comprobar' | 'comprobando' | 'disponible' | 'en_uso' | 'reservado' | 'formato' | 'error'

const MENSAJE_DE_DISPONIBILIDAD: Record<Exclude<Disponibilidad, 'sin_comprobar' | 'comprobando'>, string> = {
  disponible: 'Disponible.',
  en_uso: mensajeParaCodigo('subdominio_en_uso'),
  reservado: mensajeParaCodigo('subdominio_reservado'),
  formato: MENSAJE_DE_FORMATO,
  error: 'No pudimos comprobar la disponibilidad. Inténtelo de nuevo.',
}

/** Campos del formulario a los que puede apuntar un error por campo de la API. */
const CAMPOS_DEL_FORMULARIO = ['nombre', 'tipo', 'subdominio', 'colorInstitucional', 'nombres', 'correo'] as const

export interface PropiedadesDelRegistro {
  cliente?: typeof clienteDeApi
}

export function PantallaDeRegistroDeInstitucion({ cliente = clienteDeApi }: PropiedadesDelRegistro) {
  const { register, handleSubmit, watch, formState, setError } = useForm<Datos>({
    resolver: zodResolver(esquema),
    defaultValues: { tipo: 'publica', colorInstitucional: '#1f4e79' },
  })
  const navegar = useNavigate()
  // El navegador ajusta el logotipo (512 × 512 px) y lo que se sube es esa versión, la misma de la vista previa (T468, P162).
  const logotipo = useLogotipoElegido()
  const archivo = logotipo.archivo
  const vistaDelLogotipo = logotipo.vista
  const [disponibilidad, setDisponibilidad] = useState<Disponibilidad>('sin_comprobar')
  const [conCamposMarcados, setConCamposMarcados] = useState(false)
  const nombre = watch('nombre')
  const subdominio = watch('subdominio')
  const color = watch('colorInstitucional')
  // La dirección solo se muestra cuando el subdominio escrito es válido: con uno a medias o malo no se arma ninguna.
  const subdominioValido = FORMATO_DE_SUBDOMINIO.test(subdominio ?? '')

  async function comprobarSubdominio(valor: string) {
    if (valor === '') {
      setDisponibilidad('sin_comprobar')
      return
    }
    if (!FORMATO_DE_SUBDOMINIO.test(valor)) {
      setDisponibilidad('formato')
      return
    }
    setDisponibilidad('comprobando')
    try {
      const resultado = await resolver(cliente.GET('/plataforma/subdominios/disponibilidad', { params: { query: { valor } } }))
      if (resultado.disponible) {
        setDisponibilidad('disponible')
      } else if (resultado.motivo === 'reservado') {
        setDisponibilidad('reservado')
      } else if (resultado.motivo === 'formato_invalido') {
        setDisponibilidad('formato')
      } else {
        setDisponibilidad('en_uso')
      }
    } catch {
      setDisponibilidad('error')
    }
  }

  const registrar = useMutation({
    mutationFn: async (datos: Datos) => {
      const institucion = await resolver(
        cliente.POST('/plataforma/instituciones', {
          body: {
            nombre: datos.nombre,
            tipo: datos.tipo,
            subdominio: datos.subdominio,
            colorInstitucional: datos.colorInstitucional,
            primerAdministrador: { nombres: datos.nombres, correo: datos.correo },
          },
        }),
      )
      // La institución ya existe: si el logotipo falla no se repite el registro, solo se avisa.
      let fallaDelLogotipo: string | undefined
      if (archivo !== null) {
        try {
          await subirLogotipo(cliente, institucion.id, archivo)
        } catch (error) {
          fallaDelLogotipo = error instanceof ErrorDeApi ? error.message : mensajeParaCodigo(undefined)
        }
      }
      return { institucion, fallaDelLogotipo }
    },
    onSuccess: ({ fallaDelLogotipo }) => {
      // RNF-27 (enmienda 6): al crear se vuelve a la lista, que muestra el éxito y, si falló, el aviso del logotipo.
      const estado: EstadoDeLaListaDeInstituciones = {
        institucionRegistrada: true,
        ...(fallaDelLogotipo === undefined ? {} : { fallaDelLogotipo }),
      }
      void navegar(RUTAS.plataforma.inicio, { state: estado })
    },
    // T504: un 422 con errores por campo marca cada campo con su mensaje y lleva el foco al primero.
    onError: (error) => setConCamposMarcados(aplicarErroresDeCampo(error, setError, CAMPOS_DEL_FORMULARIO)),
  })

  const mensajeDeDisponibilidad =
    disponibilidad === 'sin_comprobar' ? undefined : disponibilidad === 'comprobando' ? 'Comprobando…' : MENSAJE_DE_DISPONIBILIDAD[disponibilidad]
  const campoDeSubdominio = register('subdominio')

  return (
    <div className="flex flex-wrap gap-8">
      <form
        noValidate
        onSubmit={handleSubmit((datos) => registrar.mutate(datos))}
        className="flex min-w-0 flex-[999_1_34rem] flex-col gap-5"
      >
        <div>
          <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">INSTITUCIONES · NUEVA</p>
          <h1 className="mt-1 font-titulo text-2xl">Registrar institución</h1>
        </div>
        {registrar.error instanceof ErrorDeApi && !conCamposMarcados ? <Aviso tono="error">{registrar.error.message}</Aviso> : null}

        <CamposDeIdentidad
          registrar={(campo) => register(campo)}
          errores={{ nombre: formState.errors.nombre?.message, colorInstitucional: formState.errors.colorInstitucional?.message }}
          color={color}
          errorDeLogotipo={logotipo.error}
          alElegirLogotipo={logotipo.elegir}
          vistaDelLogotipo={vistaDelLogotipo}
          ajustandoElLogotipo={logotipo.ajustando}
        />

        <div className="flex flex-col gap-1.5">
          <CampoDeFormulario
            etiqueta="Subdominio"
            autoComplete="off"
            autoCapitalize="none"
            spellCheck={false}
            error={formState.errors.subdominio?.message}
            ayuda={`${subdominioValido ? `Se usará como ${subdominio}.${DOMINIO_BASE}. ` : ''}${textoDeNombresReservados()}`}
            {...campoDeSubdominio}
            onBlur={(evento) => {
              void campoDeSubdominio.onBlur(evento)
              void comprobarSubdominio(evento.target.value.trim())
            }}
          />
          {mensajeDeDisponibilidad !== undefined ? (
            <p role="status" className={disponibilidad === 'disponible' ? 'text-sm font-semibold text-cuero-verde' : 'text-sm font-semibold text-lacre'}>
              {mensajeDeDisponibilidad}
            </p>
          ) : null}
        </div>

        <Filete />
        <div>
          <h2 className="font-titulo text-lg">Primer administrador de la institución</h2>
          <p className="mt-1 text-base text-tinta-suave">
            Solo nombre y correo. La persona completa su DNI al aceptar la invitación.
          </p>
        </div>
        <div className="grid items-end gap-4 sm:grid-cols-2">
          <CampoDeFormulario etiqueta="Nombres y apellidos" autoComplete="off" error={formState.errors.nombres?.message} {...register('nombres')} />
          <CampoDeFormulario etiqueta="Correo electrónico" type="email" autoComplete="off" error={formState.errors.correo?.message} {...register('correo')} />
        </div>

        <div className="flex flex-wrap gap-3">
          <Boton type="submit" cargando={registrar.isPending} disabled={logotipo.ajustando}>
            Registrar e invitar
          </Boton>
          <Boton asChild variante="secundario">
            <Link to={RUTAS.plataforma.inicio}>Cancelar</Link>
          </Boton>
        </div>
      </form>

      <aside aria-label="Vista previa del encabezado" className="flex min-w-0 flex-[1_1_18rem] flex-col gap-3">
        <p className="text-xs font-semibold tracking-[0.15em] text-tinta-tenue">VISTA PREVIA DEL ENCABEZADO</p>
        <div className="flex flex-col items-center gap-2 rounded-tarjeta border border-filete bg-papel-claro p-5 text-center">
          {vistaDelLogotipo !== null ? (
            <img src={vistaDelLogotipo} alt="Logotipo elegido" className="size-16 object-contain" />
          ) : (
            <div
              aria-hidden="true"
              className="flex size-16 items-center justify-center rounded-full border-2 font-titulo text-xl"
              style={{ borderColor: color, color }}
            >
              <span>{iniciales(nombre ?? '')}</span>
            </div>
          )}
          <p className="font-titulo text-lg">{nombre === undefined || nombre === '' ? 'Nombre de la institución' : nombre}</p>
          <p className="text-sm text-tinta-suave">
            {subdominioValido ? subdominio : 'subdominio'}.{DOMINIO_BASE}
          </p>
        </div>
        <p className="text-sm leading-relaxed text-tinta-suave">
          El superadministrador gestiona instituciones, pero no ve datos personales ni casillas.
        </p>
      </aside>
    </div>
  )
}

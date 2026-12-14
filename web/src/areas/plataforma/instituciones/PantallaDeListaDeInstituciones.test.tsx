import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { ajustarLogotipo } from './ajusteDeLogotipo'
import { PantallaDeListaDeInstituciones } from './PantallaDeListaDeInstituciones'

// jsdom no tiene `canvas`: el ajuste se prueba en ajusteDeLogotipo.test.ts; aquí se comprueba cómo lo usa el diálogo (T468).
vi.mock('./ajusteDeLogotipo', async (original) => ({
  ...(await original<typeof import('./ajusteDeLogotipo')>()),
  ajustarLogotipo: vi.fn(async () => ({
    archivo: new File([new Uint8Array([9, 9, 9])], 'logotipo.webp', { type: 'image/webp' }),
    tipo: 'image/webp',
    ancho: 512,
    alto: 512,
  })),
}))

beforeEach(() => {
  vi.mocked(ajustarLogotipo).mockClear()
  Object.defineProperty(URL, 'createObjectURL', { value: vi.fn(() => 'blob:vista-ajustada'), configurable: true, writable: true })
  Object.defineProperty(URL, 'revokeObjectURL', { value: vi.fn(), configurable: true, writable: true })
})

afterEach(() => {
  Reflect.deleteProperty(URL, 'createObjectURL')
  Reflect.deleteProperty(URL, 'revokeObjectURL')
})

const ID1 = '11111111-1111-4111-8111-111111111111'
const ID2 = '22222222-2222-4222-8222-222222222222'
const ID3 = '33333333-3333-4333-8333-333333333333'

const LISTAR = 'GET /plataforma/instituciones'
const BUSCAR = 'POST /plataforma/instituciones/buscar'

function institucion(id: string, nombre: string, tipo: string, subdominio: string, estado: string, tieneAdministrador = true) {
  return { id, nombre, tipo, subdominio, estado, tieneAdministrador, colorInstitucional: '#1F4E79' }
}

// Los Andes ya tiene administrador; Wari está activa y todavía no lo tiene; Huamanga está desactivada y tampoco lo tiene.
const LOS_ANDES = institucion(ID1, 'I.E. Demo Los Andes', 'publica', 'losandes', 'activa', true)
const WARI = institucion(ID2, 'Instituto Demo Wari', 'privada', 'wari', 'activa', false)
const HUAMANGA = institucion(ID3, 'Colegio Demo Huamanga', 'privada', 'huamanga', 'desactivada', false)
const LISTA = { superadministradoresActivos: 2, instituciones: [LOS_ANDES, WARI, HUAMANGA] }

function mostrar(respuestas: Parameters<typeof simularApi>[0] = {}) {
  const api = simularApi({ [LISTAR]: () => Response.json(LISTA), ...respuestas })
  renderizar(<PantallaDeListaDeInstituciones cliente={api.cliente} />)
  return api
}

/** Una lista que cambia en cada llamada, para ver que la pantalla se actualiza después de una acción. */
function listasSucesivas(...listas: unknown[]) {
  let llamada = 0
  return () => Response.json(listas[Math.min(llamada++, listas.length - 1)])
}

describe('PantallaDeListaDeInstituciones: la lista', () => {
  it('muestra el resumen y una fila por institución con su tipo, subdominio y estado', async () => {
    mostrar()

    expect(await screen.findByText('3 instituciones registradas · 2 superadministradores activos')).toBeInTheDocument()
    const fila = screen.getByRole('row', { name: /I\.E\. Demo Los Andes/ })
    expect(within(fila).getByText('Pública')).toBeInTheDocument()
    expect(within(fila).getByText('losandes')).toBeInTheDocument()
    expect(within(fila).getByText('ACTIVA')).toBeInTheDocument()
    expect(within(screen.getByRole('row', { name: /Colegio Demo Huamanga/ })).getByText('DESACTIVADA')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Registrar institución' })).toHaveAttribute('href', '/plataforma/instituciones/nueva')
  })

  it('usa el singular cuando hay una sola institución o un solo superadministrador', async () => {
    mostrar({ [LISTAR]: () => Response.json({ superadministradoresActivos: 1, instituciones: [LOS_ANDES] }) })

    expect(await screen.findByText('1 institución registrada · 1 superadministrador activo')).toBeInTheDocument()
  })

  it('mientras carga muestra un estado de espera', () => {
    mostrar({ [LISTAR]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveTextContent('Cargando instituciones…')
  })

  it('sin instituciones explica qué hacer', async () => {
    mostrar({ [LISTAR]: () => Response.json({ superadministradoresActivos: 2, instituciones: [] }) })

    expect(await screen.findByText('Aún no hay instituciones')).toBeInTheDocument()
  })

  it('si la carga falla informa el error y permite reintentar', async () => {
    const api = mostrar({ [LISTAR]: listasSucesivasConError() })

    expect(await screen.findByRole('alert')).toHaveTextContent('No pudimos completar la operación')
    await userEvent.click(screen.getByRole('button', { name: 'Reintentar' }))

    expect(await screen.findByText('3 instituciones registradas · 2 superadministradores activos')).toBeInTheDocument()
    expect(api.veces(LISTAR)).toBe(2)
  })

  it('sin sesión lleva al inicio de sesión de la plataforma', async () => {
    mostrar({ [LISTAR]: () => problema(401, 'no_autenticado') })

    expect(await screen.findByText('/ingresar')).toBeInTheDocument()
  })
})

function listasSucesivasConError() {
  let llamada = 0
  return () => (llamada++ === 0 ? problema(500, 'desconocido') : Response.json(LISTA))
}

describe('PantallaDeListaDeInstituciones: búsqueda', () => {
  it('busca por texto con el término en el cuerpo de la solicitud, nunca en la dirección', async () => {
    const api = mostrar({ [BUSCAR]: () => Response.json({ superadministradoresActivos: 2, instituciones: [LOS_ANDES] }) })
    const usuario = userEvent.setup()
    await screen.findByRole('table')

    await usuario.type(screen.getByLabelText('Buscar institución'), 'andes')
    await usuario.click(screen.getByRole('button', { name: 'Buscar' }))

    expect(await screen.findByText('1 institución registrada · 2 superadministradores activos')).toBeInTheDocument()
    expect(await api.cuerpoDe(BUSCAR)).toEqual({ termino: 'andes', pagina: 1 })
    expect(api.solicitudDe(BUSCAR).url).not.toContain('andes')
    expect(screen.queryByText('Instituto Demo Wari')).not.toBeInTheDocument()
  })

  it('exige al menos 2 caracteres y no llama a la API con menos', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()
    await screen.findByRole('table')

    await usuario.type(screen.getByLabelText('Buscar institución'), 'a')
    await usuario.click(screen.getByRole('button', { name: 'Buscar' }))

    expect(await screen.findByText('Escriba al menos 2 caracteres para buscar.')).toBeInTheDocument()
    expect(api.veces(BUSCAR)).toBe(0)
  })

  it('un resultado vacío se explica y se puede volver a toda la lista', async () => {
    mostrar({ [BUSCAR]: () => Response.json({ superadministradoresActivos: 2, instituciones: [] }) })
    const usuario = userEvent.setup()
    await screen.findByRole('table')

    await usuario.type(screen.getByLabelText('Buscar institución'), 'zzz')
    await usuario.click(screen.getByRole('button', { name: 'Buscar' }))
    expect(await screen.findByText('No hay instituciones que coincidan con la búsqueda.')).toBeInTheDocument()

    await usuario.click(screen.getByRole('button', { name: 'Mostrar todas' }))
    expect(await screen.findByRole('table')).toBeInTheDocument()
  })
})

describe('PantallaDeListaDeInstituciones: acciones por institución', () => {
  it('ofrece las acciones que corresponden al estado, con el nombre de la institución en su etiqueta', async () => {
    mostrar()
    await screen.findByRole('table')

    expect(screen.getByRole('button', { name: 'Editar I.E. Demo Los Andes' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Desactivar I.E. Demo Los Andes' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Reactivar I.E. Demo Los Andes' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Restablecer el segundo factor del administrador de I.E. Demo Los Andes' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reactivar Colegio Demo Huamanga' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Desactivar Colegio Demo Huamanga' })).not.toBeInTheDocument()
  })

  it('desactivar pide confirmación, la ejecuta y actualiza la lista', async () => {
    const api = mostrar({
      [LISTAR]: listasSucesivas(LISTA, { ...LISTA, instituciones: [{ ...LOS_ANDES, estado: 'desactivada' }, WARI, HUAMANGA] }),
      [`POST /plataforma/instituciones/${ID1}/desactivar`]: () => new Response(null, { status: 204 }),
    })
    const usuario = userEvent.setup()
    await screen.findByRole('table')

    await usuario.click(screen.getByRole('button', { name: 'Desactivar I.E. Demo Los Andes' }))
    const dialogo = screen.getByRole('dialog', { name: 'Desactivar I.E. Demo Los Andes' })
    expect(dialogo).toHaveTextContent('Se cerrarán las sesiones de la institución. Sus datos se conservan.')
    await usuario.click(within(dialogo).getByRole('button', { name: 'Desactivar' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Institución desactivada.')
    expect(api.veces(`POST /plataforma/instituciones/${ID1}/desactivar`)).toBe(1)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(within(screen.getByRole('row', { name: /I\.E\. Demo Los Andes/ })).getByText('DESACTIVADA')).toBeInTheDocument()
  })

  it('cancelar la confirmación no cambia nada', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()
    await screen.findByRole('table')

    await usuario.click(screen.getByRole('button', { name: 'Desactivar I.E. Demo Los Andes' }))
    await usuario.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Cancelar' }))

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(api.total()).toBe(1)
  })

  it('reactivar una institución desactivada', async () => {
    const api = mostrar({ [`POST /plataforma/instituciones/${ID3}/reactivar`]: () => new Response(null, { status: 204 }) })
    const usuario = userEvent.setup()
    await screen.findByRole('table')

    await usuario.click(screen.getByRole('button', { name: 'Reactivar Colegio Demo Huamanga' }))
    await usuario.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Reactivar' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Institución reactivada.')
    expect(api.veces(`POST /plataforma/instituciones/${ID3}/reactivar`)).toBe(1)
  })

  it('si la acción falla, el error aparece dentro del diálogo y no se pierde', async () => {
    mostrar({ [`POST /plataforma/instituciones/${ID1}/desactivar`]: () => problema(403, 'prohibido') })
    const usuario = userEvent.setup()
    await screen.findByRole('table')

    await usuario.click(screen.getByRole('button', { name: 'Desactivar I.E. Demo Los Andes' }))
    await usuario.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Desactivar' }))

    expect(await within(screen.getByRole('dialog')).findByRole('alert')).toHaveTextContent('Su cuenta no tiene permiso para hacer esto.')
  })
})

describe('PantallaDeListaDeInstituciones: restablecer el segundo factor del administrador (pantalla 22)', () => {
  const RESTABLECER = `POST /plataforma/instituciones/${ID1}/administrador/restablecer-segundo-factor`
  const abrir = async (usuario: ReturnType<typeof userEvent.setup>) => {
    await screen.findByRole('table')
    await usuario.click(screen.getByRole('button', { name: 'Restablecer el segundo factor del administrador de I.E. Demo Los Andes' }))
    return screen.getByRole('dialog', { name: 'Restablecer el segundo factor del administrador' })
  }

  it('explica qué ocurre y deja claro que queda en la auditoría', async () => {
    mostrar()
    const dialogo = await abrir(userEvent.setup())

    expect(dialogo).toHaveTextContent('I.E. Demo Los Andes')
    expect(dialogo).toHaveTextContent('solo cuando la institución presentó una solicitud formal')
    expect(within(dialogo).getByText(/Esta acción queda registrada en la auditoría/)).toBeInTheDocument()
    expect(within(dialogo).getByText(/no accede a datos de la institución ni a datos personales/)).toBeInTheDocument()
  })

  it('exige la referencia y una confirmación explícita antes de habilitar la acción', async () => {
    mostrar()
    const usuario = userEvent.setup()
    const dialogo = await abrir(usuario)
    const boton = within(dialogo).getByRole('button', { name: 'Restablecer segundo factor' })

    expect(boton).toBeDisabled()
    await usuario.type(within(dialogo).getByLabelText('Referencia de la solicitud formal'), '   ')
    await usuario.click(within(dialogo).getByLabelText(/Confirmo que la institución presentó una solicitud formal/))
    expect(boton).toBeDisabled()

    await usuario.type(within(dialogo).getByLabelText('Referencia de la solicitud formal'), 'Oficio 042-2026-DIR/IE.LA')
    expect(boton).toBeEnabled()
  })

  it('envía la referencia, informa el resultado y cierra el diálogo', async () => {
    const api = mostrar({ [RESTABLECER]: () => new Response(null, { status: 204 }) })
    const usuario = userEvent.setup()
    const dialogo = await abrir(usuario)

    await usuario.type(within(dialogo).getByLabelText('Referencia de la solicitud formal'), 'Oficio 042-2026-DIR/IE.LA')
    await usuario.click(within(dialogo).getByLabelText(/Confirmo que la institución presentó una solicitud formal/))
    await usuario.click(within(dialogo).getByRole('button', { name: 'Restablecer segundo factor' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Segundo factor restablecido. El administrador deberá configurarlo de nuevo')
    expect(await api.cuerpoDe(RESTABLECER)).toEqual({ referenciaSolicitud: 'Oficio 042-2026-DIR/IE.LA' })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('limita la referencia a 200 caracteres', async () => {
    mostrar()
    const dialogo = await abrir(userEvent.setup())

    expect(within(dialogo).getByLabelText('Referencia de la solicitud formal')).toHaveAttribute('maxlength', '200')
  })
})

describe('PantallaDeListaDeInstituciones: editar', () => {
  const EDITAR = `PUT /plataforma/instituciones/${ID1}`
  const LOGOTIPO = `PUT /plataforma/instituciones/${ID1}/logotipo`
  const abrir = async (usuario: ReturnType<typeof userEvent.setup>) => {
    await screen.findByRole('table')
    await usuario.click(screen.getByRole('button', { name: 'Editar I.E. Demo Los Andes' }))
    return screen.getByRole('dialog', { name: 'Editar I.E. Demo Los Andes' })
  }

  it('abre con los datos actuales y no permite cambiar el subdominio', async () => {
    mostrar()
    const dialogo = await abrir(userEvent.setup())

    expect(within(dialogo).getByLabelText('Nombre de la institución')).toHaveValue('I.E. Demo Los Andes')
    expect(within(dialogo).getByLabelText('Pública (usa TUPA)')).toBeChecked()
    expect(within(dialogo).getByLabelText('Color institucional')).toHaveValue('#1f4e79')
    expect(within(dialogo).queryByLabelText('Subdominio')).not.toBeInTheDocument()
  })

  it('guarda el nombre, el tipo y el color', async () => {
    const api = mostrar({ [EDITAR]: () => Response.json(LOS_ANDES) })
    const usuario = userEvent.setup()
    const dialogo = await abrir(usuario)

    const nombre = within(dialogo).getByLabelText('Nombre de la institución')
    await usuario.clear(nombre)
    await usuario.type(nombre, 'I.E. Los Andes de Huamanga')
    await usuario.click(within(dialogo).getByLabelText('Privada (usa tarifario)'))
    await usuario.click(within(dialogo).getByRole('button', { name: 'Guardar cambios' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Cambios guardados.')
    expect(await api.cuerpoDe(EDITAR)).toEqual({
      nombre: 'I.E. Los Andes de Huamanga',
      tipo: 'privada',
      colorInstitucional: '#1f4e79',
    })
    expect(api.veces(LOGOTIPO)).toBe(0)
  })

  it('reemplaza el logotipo con el archivo ya ajustado, solo si se elige uno, y muestra su vista previa antes de guardar', async () => {
    const api = mostrar({ [EDITAR]: () => Response.json(LOS_ANDES), [LOGOTIPO]: () => Response.json(LOS_ANDES) })
    const usuario = userEvent.setup()
    const dialogo = await abrir(usuario)
    const original = new File([new Uint8Array([1, 2, 3])], 'nuevo.webp', { type: 'image/webp' })
    // En jsdom el `File` no se puede releer dentro de una solicitud de Node: se observa el campo que se adjunta.
    const adjuntar = vi.spyOn(FormData.prototype, 'append')

    await usuario.upload(within(dialogo).getByLabelText('Logotipo'), original)
    expect(await within(dialogo).findByAltText('Vista previa del logotipo ajustado')).toHaveAttribute('src', 'blob:vista-ajustada')
    await usuario.click(within(dialogo).getByRole('button', { name: 'Guardar cambios' }))

    await screen.findByRole('status')
    expect(api.solicitudDe(LOGOTIPO).headers.get('content-type')).toMatch(/^multipart\/form-data; boundary=/)
    const ajustado = (await vi.mocked(ajustarLogotipo).mock.results[0]?.value) as { archivo: File }
    // Por identidad: en jsdom todos los `File` se parecen entre sí para la igualdad estructural.
    const subido = adjuntar.mock.calls.find(([campo]) => campo === 'archivo')?.[1]
    expect(subido).toBe(ajustado.archivo)
    expect(subido).not.toBe(original)
    adjuntar.mockRestore()
  })

  it('muestra el error de la API sin cerrar el diálogo', async () => {
    mostrar({ [EDITAR]: () => problema(422, 'contraste_insuficiente') })
    const usuario = userEvent.setup()
    const dialogo = await abrir(usuario)

    await usuario.click(within(dialogo).getByRole('button', { name: 'Guardar cambios' }))

    expect(await within(dialogo).findByRole('alert')).toHaveTextContent('El color elegido tiene poco contraste con el fondo.')
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })
})

describe('PantallaDeListaDeInstituciones: reenviar la invitación del primer administrador (T147)', () => {
  const REENVIAR = `POST /plataforma/instituciones/${ID2}/administrador/reenviar-invitacion`
  const ETIQUETA = 'Reenviar la invitación del primer administrador de Instituto Demo Wari'
  const abrir = async (usuario: ReturnType<typeof userEvent.setup>) => {
    await screen.findByRole('table')
    await usuario.click(screen.getByRole('button', { name: ETIQUETA }))
    return screen.getByRole('dialog', { name: 'Reenviar la invitación del primer administrador' })
  }
  const llenar = async (usuario: ReturnType<typeof userEvent.setup>, dialogo: HTMLElement) => {
    await usuario.type(within(dialogo).getByLabelText('Nombres y apellidos'), 'Rosa Quispe Mamani')
    await usuario.type(within(dialogo).getByLabelText('Correo electrónico'), 'rosa.quispe@ejemplo.pe')
  }

  it('solo se ofrece a una institución activa que todavía no tiene administrador (T149)', async () => {
    mostrar()
    await screen.findByRole('table')

    // Wari: activa y sin administrador.
    expect(screen.getByRole('button', { name: ETIQUETA })).toHaveTextContent('Reenviar invitación')
    // Los Andes ya tiene administrador: reenviar respondería 409, así que no se ofrece.
    expect(screen.queryByRole('button', { name: /Reenviar la invitación del primer administrador de I\.E\. Demo Los Andes/ })).toBeNull()
    // Huamanga está desactivada (aunque tampoco tenga administrador).
    expect(screen.queryByRole('button', { name: /Reenviar la invitación del primer administrador de Colegio Demo Huamanga/ })).toBeNull()
    expect(screen.getAllByRole('button', { name: /Reenviar la invitación del primer administrador/ })).toHaveLength(1)
  })

  it('la fila de una institución sin administrador lo dice, y la que ya lo tiene no', async () => {
    mostrar()
    await screen.findByRole('table')

    expect(within(screen.getByRole('row', { name: /Instituto Demo Wari/ })).getByText('Sin administrador aún')).toBeInTheDocument()
    expect(within(screen.getByRole('row', { name: /I\.E\. Demo Los Andes/ })).queryByText('Sin administrador aún')).toBeNull()
  })

  it('pide solo nombres y correo, nunca el DNI ni el celular', async () => {
    mostrar()
    const dialogo = await abrir(userEvent.setup())

    expect(within(dialogo).getByLabelText('Nombres y apellidos')).toBeInTheDocument()
    expect(within(dialogo).getByLabelText('Correo electrónico')).toBeInTheDocument()
    expect(within(dialogo).queryByLabelText(/DNI|Celular/)).toBeNull()
    expect(dialogo).toHaveTextContent('Instituto Demo Wari')
    // Enmienda 30: la persona completa solo su DNI al aceptar, sin celular.
    expect(dialogo).toHaveTextContent('La persona completa su DNI al aceptar la invitación.')
    expect(dialogo).not.toHaveTextContent(/celular/i)
  })

  it('valida los campos antes de enviar', async () => {
    const api = mostrar()
    const usuario = userEvent.setup()
    const dialogo = await abrir(usuario)

    await usuario.click(within(dialogo).getByRole('button', { name: 'Enviar invitación' }))
    expect(await within(dialogo).findByText('Escriba los nombres y apellidos.')).toBeInTheDocument()
    expect(within(dialogo).getByText('Escriba un correo electrónico válido.')).toBeInTheDocument()
    expect(api.veces(REENVIAR)).toBe(0)
  })

  it('envía nombres y correo, informa el éxito y cierra el diálogo', async () => {
    const api = mostrar({ [REENVIAR]: () => new Response(null, { status: 204 }) })
    const usuario = userEvent.setup()
    const dialogo = await abrir(usuario)

    await llenar(usuario, dialogo)
    await usuario.click(within(dialogo).getByRole('button', { name: 'Enviar invitación' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Invitación enviada')
    expect(await api.cuerpoDe(REENVIAR)).toEqual({ nombres: 'Rosa Quispe Mamani', correo: 'rosa.quispe@ejemplo.pe' })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it.each([
    [409, 'institucion_con_administrador', 'Esta institución ya tiene un administrador. No hace falta reenviar la invitación.'],
    [403, 'institucion_no_disponible', 'Esta institución no está disponible por ahora.'],
    [404, 'no_encontrado', 'No encontramos lo que busca.'],
  ])('un error %i (%s) se muestra en el diálogo, que sigue abierto', async (estado, codigo, mensaje) => {
    mostrar({ [REENVIAR]: () => problema(estado, codigo) })
    const usuario = userEvent.setup()
    const dialogo = await abrir(usuario)

    await llenar(usuario, dialogo)
    await usuario.click(within(dialogo).getByRole('button', { name: 'Enviar invitación' }))

    expect(await within(dialogo).findByRole('alert')).toHaveTextContent(mensaje)
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })
})

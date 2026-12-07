import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { components } from '../../../api/esquema'
import { problema, renderizar, simularApi } from '../../../pruebas/ayudas'
import { agruparCodigo } from './codigos'
import { PantallaDeConfiguracionDelSegundoFactor } from './PantallaDeConfiguracionDelSegundoFactor'

type SesionActual = components['schemas']['SesionActual']

const INICIAR = 'POST /cuenta/segundo-factor'
const CONFIRMAR = 'POST /cuenta/segundo-factor/confirmar'
const SESION = 'GET /auth/sesion'

const CODIGOS = [
  'K7QM2XPAH5TD3WVN',
  'B6RJ4ZCX2FAQL57N',
  'M2SD4YGC3VEHPKT5',
  'ZW6BJARLQ2NXD4FG',
  'UK3SMQ7EHYP5CTZW',
  'R7LQ2NXDF4GUK5SM',
  'Y3PC5TEHN6MSD4YG',
  'C3VE6HPKT5ZW6BJA',
  'X2FAQL57W3RJ4ZCK',
  'G4NV7KQM3XPB6RNE',
]

const CONFIGURACION = { claveManual: 'JBSWY3DPEHPK3PXP', uriOtpauth: 'otpauth://totp/Mesa:45879123?secret=JBSWY3DPEHPK3PXP' }

function mostrar(respuestas: Parameters<typeof simularApi>[0], estricto = false) {
  const api = simularApi({ [INICIAR]: () => Response.json(CONFIGURACION), ...respuestas })
  renderizar(<PantallaDeConfiguracionDelSegundoFactor cliente={api.cliente} />, { estricto })
  return api
}

async function confirmarCodigo(codigo: string) {
  const usuario = userEvent.setup()
  await usuario.type(await screen.findByLabelText('Código de 6 dígitos de la aplicación'), codigo)
  await usuario.click(screen.getByRole('button', { name: 'Confirmar y activar' }))
  return usuario
}

afterEach(() => {
  Reflect.deleteProperty(navigator, 'clipboard')
})

describe('agruparCodigo', () => {
  it.each([
    ['K7QM2XPAH5TD3WVN', 'K7QM-2XPA-H5TD-3WVN'],
    ['k7qm2xpah5td3wvn', 'K7QM-2XPA-H5TD-3WVN'],
    ['K7QM-2XPA-H5TD-3WVN', 'K7QM-2XPA-H5TD-3WVN'],
    ['ABCDEF', 'ABCDEF'],
  ])('%s se muestra como %s', (codigo, esperado) => {
    expect(agruparCodigo(codigo)).toBe(esperado)
  })
})

describe('PantallaDeConfiguracionDelSegundoFactor: escanear y confirmar', () => {
  it('muestra el código QR, la clave manual en grupos de 4 y el campo del código', async () => {
    mostrar({})

    expect(await screen.findByRole('img', { name: 'Código QR para la aplicación autenticadora' })).toBeInTheDocument()
    expect(screen.getByRole('group', { name: 'Clave manual' })).toHaveTextContent('JBSW Y3DP EHPK 3PXP')
    expect(screen.getByLabelText('Código de 6 dígitos de la aplicación')).toBeInTheDocument()
    expect(screen.getByText(/obligatorio para el personal/)).toBeInTheDocument()
  })

  // La API entrega la clave YA agrupada con espacios (contrato, P061); la interfaz no debe volver a agruparla tal cual: así salía
  // «VNGO RML P C4 QX R LMN…». Se prueban las dos formas.
  it.each([
    ['tal como la entrega la API, con espacios', 'VNGO RMLP C4QX RLMN CDB7 GQGP SA5Z O6Y6', ['VNGO', 'RMLP', 'C4QX', 'RLMN', 'CDB7', 'GQGP', 'SA5Z', 'O6Y6']],
    ['sin espacios', 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567', ['ABCD', 'EFGH', 'IJKL', 'MNOP', 'QRST', 'UVWX', 'YZ23', '4567']],
    ['con espacios irregulares y minúsculas', ' vngo  rmlpc4qx rlmn CDB7gqgp SA5ZO6Y6 ', ['VNGO', 'RMLP', 'C4QX', 'RLMN', 'CDB7', 'GQGP', 'SA5Z', 'O6Y6']],
  ])('la clave manual %s se muestra en una cuadrícula de grupos de 4', async (_caso, claveDeLaApi, esperados) => {
    mostrar({ [INICIAR]: () => Response.json({ claveManual: claveDeLaApi, uriOtpauth: 'otpauth://totp/Mesa:x?secret=X' }) })

    const clave = await screen.findByRole('group', { name: 'Clave manual' })
    const grupos = within(clave).getAllByText(/^[A-Z2-7]{4}$/)

    expect(grupos.map((grupo) => grupo.textContent)).toEqual(esperados)
    // T419 (RNF-31, regla 9): una sola caja; en celular los grupos bajan de línea enteros, nunca partidos.
    expect(clave).toHaveClass('flex', 'flex-wrap', 'font-mono')
    expect(clave).not.toHaveClass('grid')
    for (const grupo of grupos) {
      expect(grupo).toHaveClass('whitespace-nowrap')
    }
    expect(clave).toHaveTextContent(esperados.join(' '))
    expect(clave).not.toHaveClass('break-words')
  })

  describe('escritorio (T419, RNF-31 reglas 1, 2 y 9)', () => {
    it('es una tarjeta angosta y centrada de 35 rem', async () => {
      mostrar({})

      await screen.findByRole('group', { name: 'Clave manual' })
      expect(document.querySelector('[data-ancho="formulario"]')).toHaveClass('lg:max-w-[35rem]', 'lg:bg-pergamino')
    })

    it('lleva tres pasos numerados: abrir la aplicación, escanear el código QR y escribir el código', async () => {
      mostrar({})

      await screen.findByRole('img', { name: 'Código QR para la aplicación autenticadora' })
      const lista = screen.getByRole('list', { name: 'Pasos para configurar la verificación en dos pasos' })
      const pasos = within(lista).getAllByRole('listitem')
      expect(pasos).toHaveLength(3)
      expect(pasos.map((paso) => paso.querySelector('[data-numero]')?.textContent)).toEqual(['1', '2', '3'])
      expect(within(lista).getAllByRole('heading', { level: 2 }).map((titulo) => titulo.textContent)).toEqual([
        'Abra una aplicación autenticadora',
        'Escanee el código QR',
        'Escriba el código de 6 dígitos',
      ])
      expect(within(pasos[1] as HTMLElement).getByRole('img', { name: 'Código QR para la aplicación autenticadora' })).toBeInTheDocument()
      expect(within(pasos[2] as HTMLElement).getByLabelText('Código de 6 dígitos de la aplicación')).toBeInTheDocument()
    })

    it('el QR va centrado y la clave en una sola caja con «Copiar la clave» debajo, al ancho de su texto', async () => {
      mostrar({})

      const qr = await screen.findByRole('img', { name: 'Código QR para la aplicación autenticadora' })
      expect(qr.parentElement).toHaveClass('flex', 'justify-center')
      const clave = screen.getByRole('group', { name: 'Clave manual' })
      expect(clave).toHaveClass('w-full', 'border')
      const copiar = screen.getByRole('button', { name: 'Copiar la clave' })
      expect(clave.compareDocumentPosition(copiar) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
      expect(copiar.parentElement).toBe(clave.parentElement)
      expect(copiar.className).not.toContain('w-full')
    })

    it('«Confirmar y activar» mide su texto en escritorio y va a la derecha', async () => {
      mostrar({})

      const boton = await screen.findByRole('button', { name: 'Confirmar y activar' })
      expect(boton).toHaveClass('lg:w-auto')
      expect(boton.parentElement).toHaveClass('lg:justify-end')
    })
  })

  it('informa cómo se identificará la cuenta en la aplicación: emisor de la institución y correo, sin DNI (T148, FR-023)', async () => {
    const emisor = 'Mesa%20de%20Partes%20Virtual%20%C2%B7%20losandes'
    mostrar({
      [INICIAR]: () =>
        Response.json({
          claveManual: 'VNGO RMLP C4QX RLMN',
          uriOtpauth: `otpauth://totp/${emisor}:maria.quispe%40gmail.com?secret=VNGORMLPC4QXRLMN&issuer=${emisor}&algorithm=SHA1&digits=6&period=30`,
        }),
    })

    const aviso = await screen.findByText(/En su aplicación la cuenta aparecerá como/)

    expect(aviso).toHaveTextContent('«Mesa de Partes Virtual · losandes»')
    expect(aviso).toHaveTextContent('maria.quispe@gmail.com')
    expect(aviso).toHaveTextContent('El DNI no se registra en la aplicación.')
  })

  it('para el superadministrador la cuenta aparece como «Mesa de Partes Virtual · Plataforma»', async () => {
    const emisor = 'Mesa%20de%20Partes%20Virtual%20%C2%B7%20Plataforma'
    mostrar({
      [INICIAR]: () =>
        Response.json({
          claveManual: 'VNGO RMLP C4QX RLMN',
          uriOtpauth: `otpauth://totp/${emisor}:ana.torres%40plataforma.pe?secret=VNGORMLPC4QXRLMN&issuer=${emisor}`,
        }),
    })

    expect(await screen.findByText(/En su aplicación la cuenta aparecerá como/)).toHaveTextContent('«Mesa de Partes Virtual · Plataforma»')
  })

  it('si el URI no se puede leer no inventa la identificación de la cuenta', async () => {
    mostrar({ [INICIAR]: () => Response.json({ claveManual: 'VNGO RMLP C4QX RLMN', uriOtpauth: 'esto no es un URI' }) })

    await screen.findByRole('group', { name: 'Clave manual' })

    expect(screen.queryByText(/En su aplicación la cuenta aparecerá como/)).toBeNull()
  })

  it('copiar la clave copia la clave completa sin espacios', async () => {
    mostrar({ [INICIAR]: () => Response.json({ claveManual: 'VNGO RMLP C4QX RLMN', uriOtpauth: 'otpauth://totp/Mesa:x?secret=X' }) })
    const usuario = userEvent.setup()
    const escribir = vi.fn(async () => undefined)
    Object.defineProperty(navigator, 'clipboard', { value: { writeText: escribir }, configurable: true })

    await usuario.click(await screen.findByRole('button', { name: 'Copiar la clave' }))

    expect(escribir).toHaveBeenCalledWith('VNGORMLPC4QXRLMN')
  })

  it('mientras genera la clave muestra el estado de espera', () => {
    mostrar({ [INICIAR]: () => new Promise<Response>(() => undefined) })

    expect(screen.getByRole('status')).toHaveTextContent('Generando su clave…')
    expect(screen.getByRole('button', { name: 'Confirmar y activar' })).toBeDisabled()
  })

  it('pide la clave una sola vez aunque React monte la pantalla dos veces', async () => {
    const api = mostrar({}, true)

    await screen.findByRole('group', { name: 'Clave manual' })
    expect(api.veces(INICIAR)).toBe(1)
  })

  it('si no se puede generar la clave, informa el error y permite reintentar', async () => {
    const api = mostrar({ [INICIAR]: () => problema(500, 'desconocido') })

    expect(await screen.findByRole('alert')).toHaveTextContent('No pudimos completar la operación')
    expect(screen.getByRole('button', { name: 'Reintentar' })).toBeInTheDocument()
    expect(api.veces(INICIAR)).toBe(1)
  })

  it('un código que no tiene 6 dígitos no se envía', async () => {
    const api = mostrar({})

    await confirmarCodigo('12')

    expect(await screen.findByText('El código debe tener 6 dígitos.')).toBeInTheDocument()
    expect(api.veces(CONFIRMAR)).toBe(0)
  })

  it('con un código incorrecto muestra el error y sigue en el mismo paso', async () => {
    mostrar({ [CONFIRMAR]: () => problema(422, 'codigo_invalido') })

    await confirmarCodigo('000000')

    expect(await screen.findByRole('alert')).toHaveTextContent('El código no es correcto. Revíselo e inténtelo de nuevo.')
    expect(screen.queryByText('Guarde sus códigos de recuperación')).not.toBeInTheDocument()
  })
})

describe('PantallaDeConfiguracionDelSegundoFactor: códigos de recuperación', () => {
  async function llegarALosCodigos(extra: Parameters<typeof simularApi>[0] = {}) {
    const api = mostrar({ [CONFIRMAR]: () => Response.json({ codigosRecuperacion: CODIGOS }), ...extra })
    const usuario = await confirmarCodigo('731204')
    await screen.findByRole('heading', { name: 'Guarde sus códigos de recuperación' })
    return { api, usuario }
  }

  it('confirma el código y muestra los 10 códigos agrupados con el aviso de una sola vez', async () => {
    const { api } = await llegarALosCodigos()

    expect(await api.cuerpoDe(CONFIRMAR)).toEqual({ codigo: '731204' })
    const lista = screen.getByRole('list', { name: 'Sus 10 códigos de recuperación' })
    const codigos = within(lista).getAllByRole('listitem')
    expect(codigos).toHaveLength(10)
    expect(codigos[0]).toHaveTextContent('K7QM-2XPA-H5TD-3WVN')
    expect(codigos[9]).toHaveTextContent('G4NV-7KQM-3XPB-6RNE')
    expect(screen.getByText(/Se muestran una sola vez/)).toBeInTheDocument()
  })

  it('Continuar solo se habilita cuando la persona confirma que guardó los códigos', async () => {
    const { usuario } = await llegarALosCodigos({
      [SESION]: () => Response.json({ estado: 'activa', roles: ['administrado'] } satisfies SesionActual),
    })

    const continuar = screen.getByRole('button', { name: 'Continuar' })
    expect(continuar).toBeDisabled()

    await usuario.click(screen.getByLabelText('Guardé mis códigos en un lugar seguro.'))
    expect(continuar).toBeEnabled()
    await usuario.click(continuar)

    expect(await screen.findByText('/casilla')).toBeInTheDocument()
  })

  it('el personal continúa hacia el panel de su institución', async () => {
    const { usuario } = await llegarALosCodigos({
      [SESION]: () => Response.json({ estado: 'activa', roles: ['director'] } satisfies SesionActual),
    })

    await usuario.click(screen.getByLabelText('Guardé mis códigos en un lugar seguro.'))
    await usuario.click(screen.getByRole('button', { name: 'Continuar' }))

    expect(await screen.findByText('/institucion/bandeja')).toBeInTheDocument()
  })

  it('copia los códigos al portapapeles y lo informa', async () => {
    const { usuario } = await llegarALosCodigos()
    // `userEvent.setup()` instala su propio portapapeles; se reemplaza después para observar la llamada.
    const escribir = vi.fn(async () => undefined)
    Object.defineProperty(navigator, 'clipboard', { value: { writeText: escribir }, configurable: true })

    await usuario.click(screen.getByRole('button', { name: 'Copiar los 10 códigos' }))

    expect(escribir).toHaveBeenCalledWith(CODIGOS.map(agruparCodigo).join('\n'))
    expect(await screen.findByRole('status')).toHaveTextContent('Códigos copiados. Guárdelos en un lugar seguro.')
  })

  it('si el navegador no deja copiar, pide copiarlos a mano', async () => {
    const { usuario } = await llegarALosCodigos()
    Object.defineProperty(navigator, 'clipboard', {
      value: { writeText: vi.fn(async () => Promise.reject(new Error('negado'))) },
      configurable: true,
    })

    await usuario.click(screen.getByRole('button', { name: 'Copiar los 10 códigos' }))

    expect(await screen.findByRole('status')).toHaveTextContent('No se pudo copiar. Selecciónelos y cópielos a mano.')
  })
})

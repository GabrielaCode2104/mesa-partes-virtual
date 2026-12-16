/*
 * T285 (SC-205, principio V): hoja de ruta de extremo a extremo con axe, contra el stack de Aspire. Derivación completa a
 * Secretaría, observación y subsanación, desvío con motivo y expediente propio bloqueado (FR-240). Cada prueba presenta su propio
 * expediente gratuito; las cuentas y la dirección llegan por variables de entorno (ver apoyo.ts) y sin ellas se omiten.
 */
import { expect, test } from '@playwright/test'
import {
  abrirLaVerificacion,
  cuentaDe,
  faltantes,
  iniciarSesion,
  PDF,
  presentarPorLaApi,
  sinInfraccionesDeAccesibilidad,
} from './apoyo'

test.describe('hoja de ruta (T285)', () => {
  test('E2E-04 derivación completa a Secretaría, que el responsable toma', async ({ browser }) => {
    const falta = faltantes('ADMINISTRADO', 'MESA', 'RESPONSABLE')
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    const administrado = await iniciarSesion(browser, cuentaDe('ADMINISTRADO')!)
    const expediente = await presentarPorLaApi(administrado)

    const mesa = await iniciarSesion(browser, cuentaDe('MESA')!)
    await mesa.goto('/institucion/bandeja')
    await expect(mesa.getByRole('heading', { level: 1, name: 'Bandeja de mesa de partes' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(mesa)
    await abrirLaVerificacion(mesa, expediente)
    await expect(mesa.getByText('Siguiente paso de la ruta sugerida.')).toBeVisible()
    await sinInfraccionesDeAccesibilidad(mesa)
    await mesa.getByRole('button', { name: 'Derivar el expediente' }).click()
    await expect(mesa.getByText(`El expediente ${expediente.numero} se derivó a Secretaría.`)).toBeVisible()

    const responsable = await iniciarSesion(browser, cuentaDe('RESPONSABLE')!)
    await responsable.goto('/institucion/bandeja')
    await responsable.getByRole('link', { name: expediente.numero, exact: true }).click()
    await sinInfraccionesDeAccesibilidad(responsable)
    await responsable.getByRole('button', { name: 'Tomar el expediente' }).click()
    await expect(responsable.getByText('En atención').first()).toBeVisible()
  })

  test('E2E-06 observación y subsanación con el documento corregido del requisito', async ({ browser }) => {
    const falta = faltantes('ADMINISTRADO', 'MESA')
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    const administrado = await iniciarSesion(browser, cuentaDe('ADMINISTRADO')!)
    const expediente = await presentarPorLaApi(administrado)

    const mesa = await iniciarSesion(browser, cuentaDe('MESA')!)
    await abrirLaVerificacion(mesa, expediente)
    await mesa.getByRole('radio', { name: 'No conforme', exact: true }).first().check()
    await mesa.getByRole('link', { name: 'Observar con los requisitos no conformes' }).click()
    await mesa.getByLabel('Motivo de la observación').fill('La solicitud no tiene firma.')
    await sinInfraccionesDeAccesibilidad(mesa)
    await mesa.getByRole('button', { name: 'Observar el expediente' }).click()
    await mesa.waitForURL((url) => url.pathname === '/institucion/bandeja')

    await administrado.goto(`/expedientes/${expediente.id}/subsanar`)
    await expect(administrado.getByRole('heading', { level: 1, name: 'Subsanar la observación' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(administrado)
    for (const campo of await administrado.getByLabel('Adjuntar documento corregido').all()) {
      await campo.setInputFiles({ name: 'solicitud-firmada.pdf', mimeType: 'application/pdf', buffer: PDF })
      await expect(administrado.getByText('solicitud-firmada.pdf').last()).toBeVisible()
    }
    await administrado.getByRole('button', { name: 'Enviar subsanación' }).click()
    await expect(administrado.getByRole('heading', { level: 1, name: 'Recibimos su subsanación' })).toBeVisible()

    // Enmienda 19 (FR-292): el personal ve el documento corregido y el original como reemplazado, y la hoja de ruta lo registra.
    await mesa.goto(`/institucion/expedientes/${expediente.id}`)
    await expect(mesa.getByText('Reemplazado').first()).toBeVisible()
    await expect(mesa.getByRole('list', { name: 'Documentos de la subsanación' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(mesa)
  })

  test('E2E-07 derivar a otra área exige el motivo y queda como desvío', async ({ browser }) => {
    const falta = faltantes('ADMINISTRADO', 'MESA')
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    const administrado = await iniciarSesion(browser, cuentaDe('ADMINISTRADO')!)
    const expediente = await presentarPorLaApi(administrado)

    const mesa = await iniciarSesion(browser, cuentaDe('MESA')!)
    await abrirLaVerificacion(mesa, expediente)
    const destino = mesa.getByLabel('Derivar a')
    const sugerida = await destino.inputValue()
    const otra = await destino.locator('option').evaluateAll(
      (opciones, actual) =>
        (opciones as HTMLOptionElement[]).find((opcion) => opcion.value !== '' && opcion.value !== actual && !opcion.text.includes('sin personal'))?.value,
      sugerida,
    )
    test.skip(otra === undefined, 'La institución no tiene otra área atendida a la que desviar.')
    await destino.selectOption(otra!)
    await mesa.getByRole('button', { name: 'Derivar el expediente' }).click()
    await expect(mesa.getByLabel('Motivo del desvío')).toBeFocused()
    await mesa.getByLabel('Motivo del desvío').fill('Requiere revisión previa de otra área.')
    await sinInfraccionesDeAccesibilidad(mesa)
    await mesa.getByRole('button', { name: 'Derivar el expediente' }).click()
    await expect(mesa.getByText(/como desvío de la ruta sugerida\.$/)).toBeVisible()

    await mesa.goto(`/institucion/expedientes/${expediente.id}`)
    await expect(mesa.getByText('Desvío de la ruta sugerida')).toBeVisible()
    await expect(mesa.getByText('Requiere revisión previa de otra área.')).toBeVisible()
  })

  test('E2E-08 el personal no gestiona un expediente propio (FR-240)', async ({ browser }) => {
    const falta = faltantes('PROPIO')
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    const propio = await iniciarSesion(browser, cuentaDe('PROPIO')!)
    const expediente = await presentarPorLaApi(propio)

    await propio.goto(`/institucion/expedientes/${expediente.id}`)

    await expect(propio.getByRole('heading', { level: 1, name: 'No puede gestionar este expediente' })).toBeVisible()
    await expect(propio.getByText('No puede gestionar un expediente propio ni uno presentado para usted.')).toBeVisible()
    await expect(propio.getByRole('button', { name: 'Derivar el expediente' })).toHaveCount(0)
    await sinInfraccionesDeAccesibilidad(propio)
  })
})

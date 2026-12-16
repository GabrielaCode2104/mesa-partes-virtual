/*
 * T300 (FR-330, SC-205, SC-208, R-236): E2E-05, flujo crítico «notificar en la casilla». Presenta el administrado, deriva mesa de
 * partes, el responsable de Secretaría toma y adjunta el documento resultado, Dirección aprueba y firma, Secretaría notifica y el
 * administrado abre la respuesta en su casilla y ve su constancia, con axe en las pantallas nuevas.
 *
 * Supone la ruta del trámite gratuito de MPV_E2E_TRAMITE con Secretaría y Dirección como pasos, sin visto bueno intermedio (como la
 * semilla del paso 5 de quickstart.md). Si la institución de la prueba tiene otra ruta, la prueba falla en el paso que no existe.
 * Las cuentas llegan por variables de entorno (ver apoyo.ts) y sin ellas se omite con el motivo.
 */
import { expect, test } from '@playwright/test'
import { abrirLaVerificacion, cuentaDe, faltantes, iniciarSesion, pdfValido, presentarPorLaApi, sinInfraccionesDeAccesibilidad } from './apoyo'

test.describe('notificar en la casilla (T300)', () => {
  test('E2E-05 resolver, firmar, notificar y abrir la respuesta en la casilla con su constancia', async ({ browser }) => {
    const falta = faltantes('ADMINISTRADO', 'MESA', 'RESPONSABLE', 'DIRECCION')
    test.skip(falta.length > 0, `Faltan las variables ${falta.join(', ')}.`)

    const administrado = await iniciarSesion(browser, cuentaDe('ADMINISTRADO')!)
    const expediente = await presentarPorLaApi(administrado)

    // Mesa de partes deriva a Secretaría.
    const mesa = await iniciarSesion(browser, cuentaDe('MESA')!)
    await abrirLaVerificacion(mesa, expediente)
    await mesa.getByRole('button', { name: 'Derivar el expediente' }).click()
    await expect(mesa.getByText(`El expediente ${expediente.numero} se derivó a Secretaría.`)).toBeVisible()

    // El responsable de Secretaría toma el expediente, adjunta el documento resultado y lo envía a Dirección.
    const responsable = await iniciarSesion(browser, cuentaDe('RESPONSABLE')!)
    await responsable.goto('/institucion/bandeja')
    await responsable.getByRole('link', { name: expediente.numero, exact: true }).click()
    await responsable.getByRole('button', { name: 'Tomar el expediente' }).click()
    await responsable
      .getByLabel('Adjuntar el documento resultado (PDF)')
      .setInputFiles({ name: 'resolucion.pdf', mimeType: 'application/pdf', buffer: pdfValido() })
    await expect(responsable.getByText('Adjunte primero el documento resultado en PDF.')).toHaveCount(0)
    await responsable.getByRole('button', { name: 'Enviar a aprobación' }).click()
    await expect(responsable.getByRole('button', { name: 'Enviar a aprobación' })).toHaveCount(0)

    // Dirección aprueba y firma.
    const direccion = await iniciarSesion(browser, cuentaDe('DIRECCION')!)
    await direccion.goto('/institucion/bandeja')
    await direccion.getByRole('link', { name: expediente.numero, exact: true }).click()
    await direccion.getByRole('link', { name: 'Revisar y firmar' }).click()
    await expect(direccion.getByRole('heading', { level: 1, name: 'Aprobar o denegar y firmar' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(direccion)
    await direccion.getByRole('radio', { name: 'Aprobar' }).check()
    await direccion.getByRole('button', { name: 'Firmar y resolver' }).click()
    await expect(direccion.getByRole('button', { name: 'Firmar y resolver' })).toHaveCount(0)

    // Secretaría notifica al administrado.
    await responsable.goto('/institucion/bandeja')
    await responsable.getByRole('link', { name: expediente.numero, exact: true }).click()
    await responsable.getByRole('link', { name: 'Notificar al administrado' }).click()
    await expect(responsable.getByRole('heading', { level: 1, name: 'Notificar la respuesta' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(responsable)
    await responsable.getByRole('button', { name: 'Notificar al administrado' }).click()
    await expect(responsable.getByRole('heading', { name: 'Constancia de notificación' })).toBeVisible()

    // El administrado abre la respuesta desde su casilla y ve la constancia.
    await administrado.goto('/casilla')
    await sinInfraccionesDeAccesibilidad(administrado)
    await administrado.getByRole('button', { name: new RegExp(`expediente ${expediente.numero}`) }).first().click()
    await expect(administrado.getByRole('link', { name: 'Ver la constancia de notificación' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(administrado)

    for (const pagina of [administrado, mesa, responsable, direccion]) {
      await pagina.context().close()
    }
  })
})

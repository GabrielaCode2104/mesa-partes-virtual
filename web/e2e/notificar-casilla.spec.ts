/*
 * T300 (FR-330, SC-205, SC-208, R-236, R-241): E2E-05, flujo crítico «notificar en la casilla», con el flujo real de la ruta sembrada
 * (mesa de partes, Secretaría con visto bueno, Dirección que aprueba y firma). Presenta el administrado, mesa de partes verifica y
 * deriva, el responsable de Secretaría toma el expediente y da el visto bueno, Dirección lo toma en el paso «Aprobar y firmar»,
 * adjunta el documento resultado y firma, mesa de partes notifica y el administrado abre la notificación en su casilla y ve su
 * constancia, con axe en las pantallas nuevas.
 *
 * Supone la ruta del trámite gratuito de MPV_E2E_TRAMITE con ese orden de pasos (la semilla del paso 5 de quickstart.md). Las
 * cuentas llegan por variables de entorno (ver apoyo.ts) y sin ellas se omite con el motivo.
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

    // El responsable de Secretaría toma el expediente y da el visto bueno, que lo deriva a Dirección.
    const responsable = await iniciarSesion(browser, cuentaDe('RESPONSABLE')!)
    await responsable.goto(`/institucion/expedientes/${expediente.id}`)
    await responsable.getByRole('button', { name: 'Tomar el expediente' }).click()
    await expect(responsable.getByRole('button', { name: 'Dar visto bueno y derivar' })).toBeVisible()
    await responsable.getByRole('button', { name: 'Dar visto bueno y derivar' }).click()
    await expect(responsable.getByText(`Dio el visto bueno al expediente ${expediente.numero}`)).toBeVisible()

    // Dirección toma el expediente en el paso «Aprobar y firmar», adjunta el documento resultado y lo envía a su firma.
    const direccion = await iniciarSesion(browser, cuentaDe('DIRECCION')!)
    await direccion.goto(`/institucion/expedientes/${expediente.id}`)
    await direccion.getByRole('button', { name: 'Tomar el expediente' }).click()
    await direccion
      .getByLabel('Adjuntar el documento resultado (PDF)')
      .setInputFiles({ name: 'resolucion.pdf', mimeType: 'application/pdf', buffer: pdfValido() })
    await expect(direccion.getByText('Adjunte primero el documento resultado en PDF.')).toHaveCount(0)
    await direccion.getByRole('button', { name: 'Enviar a aprobación' }).click()
    await expect(direccion.getByRole('button', { name: 'Enviar a aprobación' })).toHaveCount(0)

    // Dirección aprueba y firma.
    await direccion.getByRole('link', { name: 'Revisar y firmar' }).click()
    await expect(direccion.getByRole('heading', { level: 1, name: 'Aprobar o denegar y firmar' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(direccion)
    await direccion.getByRole('radio', { name: 'Aprobar' }).check()
    await direccion.getByRole('button', { name: 'Firmar y resolver' }).click()
    await expect(direccion.getByRole('button', { name: 'Firmar y resolver' })).toHaveCount(0)

    // Mesa de partes notifica al administrado.
    await mesa.goto(`/institucion/expedientes/${expediente.id}`)
    await mesa.getByRole('link', { name: 'Notificar al administrado' }).click()
    await expect(mesa.getByRole('heading', { level: 1, name: 'Notificar la respuesta' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(mesa)
    await mesa.getByRole('button', { name: 'Notificar al administrado' }).click()
    await expect(mesa.getByRole('heading', { name: 'Constancia de notificación' })).toBeVisible()

    // El administrado abre la respuesta desde su casilla y ve la constancia.
    await administrado.goto('/casilla')
    await sinInfraccionesDeAccesibilidad(administrado)
    // Las notificaciones están en la pestaña Avisos de la casilla (enmienda 20, FR-294).
    await administrado.getByRole('tab', { name: /Avisos/ }).click()
    await administrado.getByRole('button', { name: new RegExp(`expediente ${expediente.numero}`) }).first().click()
    await expect(administrado.getByRole('link', { name: 'Ver la constancia de notificación' })).toBeVisible()
    await sinInfraccionesDeAccesibilidad(administrado)

    for (const pagina of [administrado, mesa, responsable, direccion]) {
      await pagina.context().close()
    }
  })
})

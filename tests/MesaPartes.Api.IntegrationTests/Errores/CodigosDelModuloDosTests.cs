using System.Text.RegularExpressions;
using MesaPartes.Api.Contratos;
using MesaPartes.Application.Tramites;
using Microsoft.AspNetCore.Mvc;

namespace MesaPartes.Api.IntegrationTests.Errores;

/// <summary>
/// T210 (RNF-16, FR-252): cada <c>codigo</c> de error nuevo del contrato del módulo 2 tiene un mensaje en español, claro, sin datos
/// personales ni términos técnicos, y se traduce al estado HTTP que documenta el contrato (RFC 9457). Fallan hasta que T211 cree
/// <see cref="ErroresDelModuloDos"/>.
/// </summary>
public sealed partial class CodigosDelModuloDosTests
{
    /// <summary>Códigos nuevos del módulo 2 con el estado HTTP del contrato (<c>specs/002-.../contracts/openapi.yaml</c>).</summary>
    private static readonly Dictionary<string, int> EstadosDelContrato = new()
    {
        ["tramite_no_disponible"] = 409,
        ["horario_requerido"] = 409,
        ["horario_con_tramites_activos"] = 409,
        ["archivo_no_permitido"] = 415,
        ["archivo_demasiado_grande"] = 413,
        ["limite_de_archivos"] = 413,
        ["requisito_faltante"] = 422,
        ["beneficiario_invalido"] = 422,
        ["dni_igual_al_solicitante"] = 422,
        ["declaracion_requerida"] = 422,
        ["pagos_no_habilitados"] = 422,
        ["pago_no_pendiente"] = 409,
        ["credenciales_pago_invalidas"] = 422,
        ["firma_invalida"] = 401,
        ["transicion_no_permitida"] = 409,
        ["conflicto_de_estado"] = 409,
        ["area_sin_personal"] = 409, // enmienda 19 (FR-293)
        ["expediente_propio"] = 403,
        ["documento_de_respuesta_requerido"] = 422,
        ["reembolso_no_permitido"] = 409,
        ["tramite_duplicado"] = 409, // P112: crear y editar trámite con un nombre que ya existe en la institución
        ["pasarela_no_disponible"] = 503, // P120: Mercado Pago no respondió al iniciar un pago o al verificar las credenciales
        ["borrador_ya_enviado"] = 409, // T371 (enmienda 9, FR-285): volver atrás a un borrador que la misma persona ya envió
        ["pago_no_disponible"] = 503, // T508 (enmienda 32, FR-321): «Actualizar estado» no pudo consultar a Mercado Pago
        ["documento_alterado"] = 409, // T445 (enmienda 23, FR-304): el documento firmado cambió y no se notifica
    };

    private static readonly string[] TerminosTecnicos =
        ["null", "exception", "excepción", "stack", "sql", "postgres", "webhook", "http", "json", "token", "jwt", "rls", "x-signature", "api"];

    private static readonly string[] PalabrasEnEspanol = [" el ", " la ", " los ", " de ", " no ", " su ", " un ", " una ", " para ", " con ", " que ", " se ", " en "];

    [Fact]
    public void El_catalogo_tiene_exactamente_los_25_codigos_del_contrato()
    {
        Assert.Equal(25, EstadosDelContrato.Count);
        Assert.Equal(EstadosDelContrato.Keys.Order(StringComparer.Ordinal), ErroresDelModuloDos.Todos.Select(e => e.Codigo).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Cada_codigo_se_traduce_al_estado_HTTP_del_contrato_con_su_mensaje_como_titulo()
    {
        foreach (var error in ErroresDelModuloDos.Todos)
        {
            var respuesta = RespuestasDeError.De(error);

            Assert.Equal(EstadosDelContrato[error.Codigo], respuesta.StatusCode);
            var cuerpo = Assert.IsType<Dictionary<string, object>>(respuesta.Value);
            Assert.Equal(error.Codigo, cuerpo["codigo"]);
            Assert.Equal(error.Mensaje, cuerpo["title"]);
            Assert.Contains("application/problem+json", respuesta.ContentTypes);
        }
    }

    [Fact]
    public void Cada_mensaje_esta_en_espanol_es_una_oracion_completa_y_sin_terminos_tecnicos()
    {
        foreach (var error in ErroresDelModuloDos.Todos)
        {
            var mensaje = error.Mensaje;
            var contexto = $"{error.Codigo}: «{mensaje}»";

            Assert.True(mensaje.Length is >= 20 and <= 300, $"Largo fuera de rango. {contexto}");
            Assert.True(char.IsUpper(mensaje[0]) && mensaje.EndsWith('.'), $"Debe empezar con mayúscula y terminar en punto. {contexto}");
            Assert.True(PalabrasEnEspanol.Any(p => $" {mensaje.ToLowerInvariant()} ".Contains(p, StringComparison.Ordinal)), $"No parece español. {contexto}");
            Assert.DoesNotContain(TerminosTecnicos, t => $" {mensaje.ToLowerInvariant()} ".Replace(".", " ").Replace(",", " ").Contains($" {t} ", StringComparison.Ordinal));
            Assert.DoesNotMatch(NumeroLargo(), mensaje); // ni DNI, ni celulares, ni importes con muchos dígitos
            Assert.DoesNotContain('@', mensaje);
            Assert.DoesNotContain('{', mensaje);
        }
    }

    [Fact]
    public void Los_mensajes_indican_que_hacer_cuando_la_persona_puede_corregirlo()
    {
        // Los errores de validación y de configuración (422 y 409 de horario) dicen cómo corregir, no solo qué falló.
        var corregibles = new[] { "horario_requerido", "horario_con_tramites_activos", "dni_igual_al_solicitante", "declaracion_requerida", "requisito_faltante", "tramite_duplicado" };

        foreach (var codigo in corregibles)
        {
            var mensaje = ErroresDelModuloDos.Obtener(codigo).Mensaje;
            Assert.Matches(IndicaQueHacer(), mensaje);
        }
    }

    [Fact]
    public void Un_codigo_desconocido_lanza_una_excepcion_clara()
    {
        Assert.Throws<ArgumentException>(() => ErroresDelModuloDos.Obtener("codigo_inventado"));
    }

    [GeneratedRegex(@"\d{5,}")]
    private static partial Regex NumeroLargo();

    [GeneratedRegex("(?i)(elija|desactive|configure|agregue|marque|escriba|adjunte|revise|vuelva|intente|use|seleccione|corrija)")]
    private static partial Regex IndicaQueHacer();
}

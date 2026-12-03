using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Registro;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Registros;

/// <summary>
/// T358 (RNF-28, enmienda 8, hallazgo de T265): con <c>Trace</c> activado en todas las categorías, también por reglas de la
/// configuración que intentan bajar MVC a <c>Trace</c> (general y propia del proveedor), los registros del inicio de sesión con
/// segundo factor, del registro con sus dos códigos y de la presentación de un trámite en representación no contienen ningún
/// DNI, contraseña, código de verificación ni la cookie de sesión. MVC registraba los argumentos de las acciones con su
/// <c>ToString()</c> en <c>Trace</c>; su nivel mínimo queda fijado por código en <c>Information</c>. Los controles demuestran
/// que la captura ve entradas <c>Trace</c> de otras categorías y entradas <c>Information</c> de MVC.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RegistrosSinDatosPersonalesTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Sub = ApoyoDeAcceso.SubdominioA;
    private const string DniDelAdministrador = "60000458";
    private const string DniDelRegistrado = "45000817";
    private const string DniDelBeneficiario = "71234599";
    private const string ContrasenaDelRegistrado = "otra-frase-larga-de-registro-2026";
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 documento de prueba");

    private readonly RegistrosCapturados _registros = new();
    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";

            // Intentos de bajar MVC a Trace desde la configuración: deben quedar sin efecto.
            c["Logging:LogLevel:Default"] = "Trace";
            c["Logging:LogLevel:Microsoft.AspNetCore.Mvc"] = "Trace";
            c["Logging:LogLevel:Microsoft.AspNetCore.Mvc.Infrastructure.ControllerActionInvoker"] = "Trace";
            c[$"Logging:{typeof(RegistrosCapturados).FullName}:LogLevel:Microsoft.AspNetCore.Mvc.Infrastructure"] = "Trace";
        }, registros: _registros);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Iniciar_sesion_registrarse_y_presentar_no_dejan_dni_contrasenas_codigos_ni_tokens_en_los_registros()
    {
        var prohibidos = new List<(string Nombre, string Valor)>
        {
            ("DNI del administrador", DniDelAdministrador), ("DNI del registrado", DniDelRegistrado),
            ("DNI del beneficiario", DniDelBeneficiario),
            ("contraseña", EscenarioDeInvitaciones.Contrasena), ("contraseña del registrado", ContrasenaDelRegistrado),
        };

        // Inicio de sesión con segundo factor (el administrador de la institución).
        var administrador = await _escenario.CrearCuentaAsync(
            DniDelAdministrador, "admin.registros358@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var inicio = await _escenario.IniciarSesionAsync(Sub, DniDelAdministrador);
        Assert.Equal(HttpStatusCode.OK, inicio.StatusCode);
        var cookieDelAdministrador = EscenarioDeInvitaciones.CookieDe(inicio);
        _escenario.Reloj.Avanzar(TimeSpan.FromSeconds(31));
        var codigoDeSegundoFactor = _escenario.CodigoActual(administrador);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(
            HttpMethod.Post, "/auth/segundo-factor", Sub, new { codigo = codigoDeSegundoFactor }, cookieDelAdministrador)).StatusCode);
        prohibidos.Add(("código del segundo factor", codigoDeSegundoFactor));
        prohibidos.Add(("cookie de sesión del administrador", cookieDelAdministrador));

        // Registro con sus dos códigos y su primer inicio de sesión.
        var registro = await ApoyoDeRegistro.RegistroIdAsync(await _escenario.IniciarAsync(new ApoyoDeRegistro.Datos(
            Dni: DniDelRegistrado, Nombres: "Carmen Rosa Huamán Torres", Correo: "carmen.registros358@ejemplo.pe",
            Celular: "912345678", Contrasena: ContrasenaDelRegistrado)));
        var (codigoDeCorreo, codigoDeCelular) = await _escenario.CodigosAsync();
        Assert.Equal(HttpStatusCode.Created, (await _escenario.VerificarAsync(registro, codigoDeCorreo, codigoDeCelular)).StatusCode);
        prohibidos.Add(("código del correo", codigoDeCorreo));
        prohibidos.Add(("código del celular", codigoDeCelular));
        var inicioDelRegistrado = await _escenario.IniciarSesionAsync(Sub, DniDelRegistrado, ContrasenaDelRegistrado);
        Assert.Equal(HttpStatusCode.OK, inicioDelRegistrado.StatusCode);
        var cookie = EscenarioDeInvitaciones.CookieDe(inicioDelRegistrado);
        prohibidos.Add(("cookie de sesión del registrado", cookie));

        // Presentación de un trámite en representación, con el DNI del beneficiario.
        var tramite = await CrearTramiteAsync(cookieDelAdministrador);
        await PresentarEnRepresentacionAsync(tramite, cookie);

        var registros = _registros.Texto();

        // Controles: la captura ve Trace de otras categorías y la información de MVC, pero nada por debajo en MVC.
        Assert.True(_registros.Cantidad > 200, $"La captura de registros parece ciega: solo {_registros.Cantidad} registros.");
        Assert.Matches(@"(?m)^Microsoft\.EntityFrameworkCore\.[\w.]+ \[(Trace|Debug)\]", registros);
        Assert.Matches(@"(?m)^Microsoft\.AspNetCore\.Mvc\.[\w.]+ \[Information\]", registros);
        Assert.Contains("/presentaciones/borradores", registros, StringComparison.Ordinal);

        foreach (var (nombre, valor) in prohibidos)
        {
            Assert.False(string.IsNullOrEmpty(valor), $"Falta el valor de {nombre}.");

            // Límites alfanuméricos: un código de 6 dígitos no se confunde con un tramo de un identificador.
            Assert.False(
                Regex.IsMatch(registros, $"(?<![0-9A-Za-z]){Regex.Escape(valor)}(?![0-9A-Za-z])"),
                $"Los registros contienen {nombre}.");
        }

        Assert.DoesNotMatch(@"(?m)^Microsoft\.AspNetCore\.Mvc[\w.]* \[(Trace|Debug)\]", registros);
    }

    private async Task<Guid> CrearTramiteAsync(string cookie)
    {
        var area = await _escenario.PedirAsync(HttpMethod.Post, "/admin/areas", Sub, new { nombre = "Secretaría", descripcion = "Atención" }, cookie);
        Assert.Equal(HttpStatusCode.Created, area.StatusCode);
        var areaId = (await EscenarioDeInvitaciones.JsonAsync(area)).GetProperty("id").GetGuid();
        var tramos = Enumerable.Range(1, 5).Select(d => new { diaSemana = d, horaApertura = "08:00", horaCierre = "17:00" }).ToArray();
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Put, "/admin/horario", Sub, new { tramos }, cookie)).StatusCode);
        var tramite = await _escenario.PedirAsync(HttpMethod.Post, "/admin/tramites", Sub, new
        {
            nombre = "Constancia de estudios",
            descripcion = "Documento de prueba.",
            costo = "0.00",
            plazoDiasHabiles = 3,
            areaId,
            activo = true,
            requisitos = new[]
            {
                new { texto = "Solicitud firmada", obligatorio = true, modalidad = "adjuntar", nombreDocumento = "Solicitud", condicion = "siempre" },
                new { texto = "Carta poder simple", obligatorio = true, modalidad = "adjuntar", nombreDocumento = "Carta poder", condicion = "representante_no_padre_madre" },
            },
            ruta = new[] { new { areaId, accion = "revisar_requisitos" } },
        }, cookie);
        Assert.Equal(HttpStatusCode.Created, tramite.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(tramite)).GetProperty("tramite").GetProperty("id").GetGuid();
    }

    private async Task PresentarEnRepresentacionAsync(Guid tramite, string cookie)
    {
        var creado = await _escenario.PedirAsync(HttpMethod.Post, "/presentaciones/borradores", Sub, new
        {
            tramiteId = tramite,
            paraQuien = "representacion",
            beneficiario = new { nombres = "Luis Alberto Torres Ramos", dni = DniDelBeneficiario, situacion = "estudiante", grado = "3.º de secundaria" },
            relacion = "apoderado",
        }, cookie);
        Assert.Equal(HttpStatusCode.Created, creado.StatusCode);
        var borrador = await EscenarioDeInvitaciones.JsonAsync(creado);
        var id = borrador.GetProperty("id").GetGuid();
        foreach (var requisito in borrador.GetProperty("requisitos").EnumerateArray())
        {
            var subida = await SiembraDePresentacion.SubirAsync(_escenario, Sub, cookie, id, requisito.GetProperty("id").GetGuid(), Pdf);
            Assert.Equal(HttpStatusCode.Created, subida.StatusCode);
        }

        var enviado = await SiembraDePresentacion.EnviarAsync(_escenario, Sub, cookie, id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, enviado.StatusCode);
    }
}

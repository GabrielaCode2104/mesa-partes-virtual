using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Registro;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Seguridad;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static MesaPartes.Api.IntegrationTests.Registro.ApoyoDeRegistro;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T104 (FR-033, RNF-13; escenarios 1, 3 y 4 de la historia 3) con la API real y PostgreSQL real: una matriz que recorre
/// <b>todas las operaciones de <c>contracts/openapi.yaml</c></b> que la API ya expone, con tres actores de la institución A
/// (anónimo, administrado y administrador) y con identificadores de la institución B. Para cada operación exige que la
/// respuesta con un identificador de B sea idéntica a la de un identificador que no existe (misma situación y mismo código:
/// no se revela si el dato existe), que ninguna respuesta contenga datos de B y que los listados y búsquedas no los devuelvan.
/// La matriz se genera desde el contrato: una operación nueva con un parámetro de ruta que esta prueba no sabe llenar la
/// hace fallar, de modo que quien agregue el endpoint debe sembrar sus datos de B aquí.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class MatrizEntreInstitucionesTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string DniDeB = "70123456";
    private const string NombresDeB = "Rosa Mamani Condori";
    private const string CorreoDeB = "rosa.mamani@gmail.com";
    private const string CelularDeB = "999111222";
    private const string NombreInstitucionB = "Colegio del Sol";

    private EscenarioDeInvitaciones _escenario = null!;
    private string _cookieDelAdministradoDeA = null!;
    private string _cookieDelAdministradorDeA = null!;
    private Guid _registroPendienteDeB;
    private Guid _usuarioDeB;
    private Guid _diaInhabilDeB;
    private Guid _areaDeB;
    private string[] _marcasDeB = [];

    public async ValueTask InitializeAsync()
    {
        // La matriz hace muchas solicitudes desde la misma IP: se sube el cupo para que el limitador no distorsione la comparación.
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

        _cookieDelAdministradoDeA = await RegistrarAsync(new Datos(), Subdominio);
        await RegistrarAsync(new Datos(DniDeB, NombresDeB, CorreoDeB, CelularDeB), OtroSubdominio);
        _usuarioDeB = await UsuarioDeAsync(_escenario.InstitucionB);

        // Un registro pendiente de B: hay códigos enviados pero nadie los verificó.
        _registroPendienteDeB = await RegistroIdAsync(await _escenario.IniciarAsync(
            new Datos("41234567", "Luis Paredes Rojas", "luis.paredes@gmail.com", "933444555"), OtroSubdominio));

        // T120: un día inhábil de B con una fecha futura (el reloj simulado está en diciembre de 2026).
        _diaInhabilDeB = Guid.CreateVersion7();
        await using (var conexion = await _escenario.AbrirComoPropietarioAsync())
        await using (var comando = new NpgsqlCommand(
            "INSERT INTO dias_inhabiles (id, institucion_id, fecha, motivo) VALUES (@id, @i, '2026-12-25', 'Feriado de B')", conexion))
        {
            comando.Parameters.AddWithValue("id", _diaInhabilDeB);
            comando.Parameters.AddWithValue("i", _escenario.InstitucionB);
            await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        // T125: un área de B (los listados y las ediciones de A no deben verla ni modificarla).
        _areaDeB = Guid.CreateVersion7();
        await using (var conexion = await _escenario.AbrirComoPropietarioAsync())
        await using (var comando = new NpgsqlCommand(
            "INSERT INTO areas (id, institucion_id, nombre, activa) VALUES (@id, @i, 'Oficina Secreta de B', true)", conexion))
        {
            comando.Parameters.AddWithValue("id", _areaDeB);
            comando.Parameters.AddWithValue("i", _escenario.InstitucionB);
            await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        _cookieDelAdministradorDeA = await SesionDeAdministradorDeAAsync();
        _marcasDeB =
        [
            DniDeB, NombresDeB, CorreoDeB, CelularDeB, NombreInstitucionB, "Luis Paredes", "luis.paredes@gmail.com",
            _escenario.InstitucionB.ToString("D"), _escenario.InstitucionB.ToString("N"), _usuarioDeB.ToString("D"),
            _registroPendienteDeB.ToString("D"), _diaInhabilDeB.ToString("D"), "Feriado de B", _areaDeB.ToString("D"), "Oficina Secreta de B",
        ];
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- escenario 1: identificadores de otra institución ----------

    [Fact]
    public async Task Cada_operacion_del_contrato_responde_igual_con_un_identificador_de_otra_institucion_que_con_uno_inexistente()
    {
        var problemas = new List<string>();
        var recorridas = 0;
        foreach (var (metodo, ruta) in OperacionesExpuestas().Where(o => ParametrosDeRuta(o.Ruta).Count > 0))
        {
            var identificadoresDeB = IdentificadoresDeB(ruta, problemas);
            if (identificadoresDeB is null)
            {
                continue;
            }

            foreach (var (actor, cookie) in Actores())
            {
                var control = await EnviarAsync(metodo, Sustituir(ruta, p => Guid.NewGuid()), cookie);
                var cruzada = await EnviarAsync(metodo, Sustituir(ruta, p => identificadoresDeB[p]), cookie);
                recorridas++;

                if (control.Estado != cruzada.Estado || control.Codigo != cruzada.Codigo)
                {
                    problemas.Add($"{metodo} {ruta} como {actor}: con un identificador ajeno responde {cruzada.Estado}/{cruzada.Codigo} y con uno inexistente {control.Estado}/{control.Codigo} (revela si el dato existe)");
                }

                problemas.AddRange(MarcasDeB(cruzada.Cuerpo).Select(m => $"{metodo} {ruta} como {actor}: la respuesta contiene un dato de otra institución ({m})"));
                if (cruzada.Estado >= 500)
                {
                    problemas.Add($"{metodo} {ruta} como {actor}: error {cruzada.Estado}");
                }
            }
        }

        Assert.True(recorridas >= 10, $"La matriz recorrió solo {recorridas} combinaciones: debe cubrir las operaciones con identificador del contrato.");
        Assert.True(problemas.Count == 0, string.Join(Environment.NewLine, problemas));
    }

    // ---------- escenarios 3 y 4: listados, búsquedas y datos de otra institución ----------

    [Fact]
    public async Task Ningun_listado_ni_busqueda_ni_lectura_de_la_institucion_A_devuelve_datos_de_la_institucion_B()
    {
        var problemas = new List<string>();
        var recorridas = 0;
        foreach (var (metodo, ruta) in OperacionesExpuestas().Where(o => ParametrosDeRuta(o.Ruta).Count == 0))
        {
            foreach (var (actor, cookie) in Actores())
            {
                // La búsqueda se hace con los datos de B: debe responder cero resultados o rechazarse.
                object cuerpo = new Dictionary<string, object?> { ["termino"] = DniDeB, ["dni"] = DniDeB, ["correo"] = CorreoDeB };
                var respuesta = await EnviarAsync(metodo, ruta + "?termino=" + DniDeB, cookie, cuerpo);
                recorridas++;

                problemas.AddRange(MarcasDeB(respuesta.Cuerpo).Select(m => $"{metodo} {ruta} como {actor}: la respuesta contiene un dato de otra institución ({m})"));
                if (respuesta.Estado >= 500)
                {
                    problemas.Add($"{metodo} {ruta} como {actor}: error {respuesta.Estado}");
                }
            }
        }

        Assert.True(recorridas >= 10, $"La matriz recorrió solo {recorridas} combinaciones.");
        Assert.True(problemas.Count == 0, string.Join(Environment.NewLine, problemas));
    }

    [Fact]
    public async Task La_casilla_y_la_sesion_de_una_institucion_no_se_leen_desde_el_subdominio_de_la_otra()
    {
        var propia = await _escenario.PedirAsync(HttpMethod.Get, "/casilla", Subdominio, cookie: _cookieDelAdministradoDeA);
        var ajena = await _escenario.PedirAsync(HttpMethod.Get, "/casilla", OtroSubdominio, cookie: _cookieDelAdministradoDeA);
        var sesionAjena = await _escenario.PedirAsync(HttpMethod.Get, "/auth/sesion", OtroSubdominio, cookie: _cookieDelAdministradoDeA);

        Assert.Equal(HttpStatusCode.OK, propia.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, ajena.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, sesionAjena.StatusCode);
        Assert.Empty(MarcasDeB(await ajena.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task Los_datos_de_B_no_aparecen_ni_al_registrar_el_mismo_DNI_o_correo_en_A()
    {
        // El DNI de B es libre en A: el registro en A es otra cuenta y no revela a la de B (FR-038).
        var respuesta = await _escenario.IniciarAsync(new Datos(DniDeB, "Otra Persona Distinta", "otra.persona@gmail.com", "955000111"), Subdominio);
        Assert.Equal(HttpStatusCode.Accepted, respuesta.StatusCode);

        // Pero un correo de B se rechaza sin decir a quién pertenece ni en qué institución.
        var correoRepetido = await _escenario.IniciarAsync(new Datos("45000000", "Tercera Persona", CorreoDeB, "955000222"), Subdominio);
        var cuerpo = await correoRepetido.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(NombresDeB, cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain(NombreInstitucionB, cuerpo, StringComparison.Ordinal);
    }

    // ---------- apoyo ----------

    private async Task<string> RegistrarAsync(Datos datos, string subdominio)
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync(datos, subdominio));
        var (correo, celular) = await _escenario.CodigosAsync();
        var respuesta = await _escenario.VerificarAsync(registro, correo, celular, subdominio);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return EscenarioDeInvitaciones.CookieDe(respuesta);
    }

    private async Task<Guid> UsuarioDeAsync(Guid institucion)
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT id FROM usuarios WHERE institucion_id = @i LIMIT 1", conexion);
        comando.Parameters.AddWithValue("i", institucion);
        return (Guid)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Sesión activa de una cuenta real de la institución A con el rol de administrador de la institución.</summary>
    private async Task<string> SesionDeAdministradorDeAAsync()
    {
        var administrador = await _escenario.CrearUsuarioAsync(_escenario.InstitucionA, "46000000", "administrador@colegio.pe");
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var creada = await ambito.ServiceProvider.GetRequiredService<ISesiones>().CrearAsync(
            administrador, _escenario.InstitucionA, Roles.AdministradorDeInstitucion,
            EstadosDeSesion.Activa, TestContext.Current.CancellationToken);
        return creada.Cookie;
    }

    private IEnumerable<(string Actor, string? Cookie)> Actores()
    {
        yield return ("anónimo", null);
        yield return ("administrado de A", _cookieDelAdministradoDeA);
        yield return ("administrador de A", _cookieDelAdministradorDeA);
    }

    private IEnumerable<string> MarcasDeB(string cuerpo)
        => _marcasDeB.Where(m => cuerpo.Contains(m, StringComparison.OrdinalIgnoreCase));

    /// <summary>Identificadores reales de B para cada parámetro de ruta; si no sabe llenar alguno, lo anota como problema.</summary>
    private Dictionary<string, Guid>? IdentificadoresDeB(string ruta, List<string> problemas)
    {
        var resultado = new Dictionary<string, Guid>();
        foreach (var parametro in ParametrosDeRuta(ruta))
        {
            switch (parametro)
            {
                case "registroId":
                    resultado[parametro] = _registroPendienteDeB;
                    break;
                case "usuarioId":
                    resultado[parametro] = _usuarioDeB;
                    break;
                case "institucionId":
                    resultado[parametro] = _escenario.InstitucionB;
                    break;
                case "diaId":
                    resultado[parametro] = _diaInhabilDeB;
                    break;
                case "areaId":
                    resultado[parametro] = _areaDeB;
                    break;
                default:
                    problemas.Add($"{ruta}: el parámetro '{parametro}' no tiene un identificador de la institución B en la matriz; agregue su siembra en MatrizEntreInstitucionesTests");
                    return null;
            }
        }

        return resultado;
    }

    private async Task<(int Estado, string? Codigo, string Cuerpo)> EnviarAsync(string metodo, string ruta, string? cookie, object? cuerpo = null)
    {
        var verbo = new HttpMethod(metodo);
        var lleva = verbo != HttpMethod.Get && verbo != HttpMethod.Delete;
        using var respuesta = await _escenario.PedirAsync(verbo, ruta, Subdominio, lleva ? cuerpo ?? new Dictionary<string, object?>() : null, cookie);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return ((int)respuesta.StatusCode, CodigoDe(texto), texto);
    }

    private static string? CodigoDe(string texto)
    {
        try
        {
            using var documento = JsonDocument.Parse(texto);
            return documento.RootElement.ValueKind == JsonValueKind.Object && documento.RootElement.TryGetProperty("codigo", out var codigo)
                ? codigo.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<string> ParametrosDeRuta(string ruta)
        => Regex.Matches(ruta, @"\{([^}]+)\}").Select(m => m.Groups[1].Value).ToList();

    private static string Sustituir(string ruta, Func<string, Guid> valor)
        => Regex.Replace(ruta, @"\{([^}]+)\}", m => valor(m.Groups[1].Value).ToString("D"));

    /// <summary>Operaciones del contrato que la API expone hoy (las del contrato que aún no tienen controlador se incorporan solas al implementarse).</summary>
    private List<(string Metodo, string Ruta)> OperacionesExpuestas()
    {
        var expuestas = _escenario.Servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>() is not null)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => (Metodo: m.ToUpperInvariant(), Ruta: Normalizar(e.RoutePattern.RawText ?? string.Empty))))
            .ToHashSet();

        // Cerrar sesión va al final: revoca la sesión del actor y las operaciones siguientes dejarían de ejercitarla.
        var operaciones = LeerOperacionesDelContrato().Where(o => expuestas.Contains((o.Metodo, Normalizar(o.Ruta))))
            .OrderBy(o => o.Ruta == "/auth/cerrar-sesion").ToList();
        Assert.NotEmpty(operaciones);
        return operaciones;
    }

    private static string Normalizar(string ruta)
        => Regex.Replace(ruta.StartsWith('/') ? ruta : "/" + ruta, @"\{[^}]*\}", "{}");

    private static List<(string Metodo, string Ruta)> LeerOperacionesDelContrato()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "MesaPartes.slnx")))
        {
            raiz = raiz.Parent;
        }

        var lineas = File.ReadAllLines(Path.Combine(raiz!.FullName, "specs", "001-instituciones-auth-casilla", "contracts", "openapi.yaml"));
        var operaciones = new List<(string, string)>();
        string? rutaActual = null;
        foreach (var linea in lineas)
        {
            var ruta = Regex.Match(linea, @"^  (/\S*):\s*$");
            if (ruta.Success)
            {
                rutaActual = ruta.Groups[1].Value;
                continue;
            }

            var metodo = Regex.Match(linea, @"^    (get|post|put|patch|delete):\s*$");
            if (metodo.Success && rutaActual is not null)
            {
                operaciones.Add((metodo.Groups[1].Value.ToUpperInvariant(), rutaActual));
            }
        }

        return operaciones;
    }
}

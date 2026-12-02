using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MesaPartes.Api.IntegrationTests.Soporte;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Api;

/// <summary>
/// T067 (RNF-12, FR-035): compara las rutas, los métodos y los cuerpos de solicitud que expone la API con
/// los contratos de los módulos (<c>specs/001-instituciones-auth-casilla/contracts/openapi.yaml</c> y
/// <c>specs/002-tramites-pagos-derivacion/contracts/openapi.yaml</c>) y falla si una ruta incluye datos personales o tokens
/// (en la ruta o en la consulta). La entrega implementa solo una parte del contrato, así que la comparación va de la API al
/// contrato: todo lo que se expone debe estar en él y con la forma que declara. No necesita base de datos (el arranque no
/// abre conexiones).
/// </summary>
public sealed partial class ConformidadConContratoTests
{
    private static readonly string[] RutasQueNoSonDelContrato = ["/dev/", "/health", "/alive"];

    /// <summary>Nombres de parámetros que nunca pueden viajar en la ruta ni en la consulta.</summary>
    private static readonly string[] ParametrosProhibidos =
        ["token", "dni", "correo", "email", "celular", "telefono", "contrasena", "password", "codigo", "nombres", "clave"];

    private static readonly Lazy<Contrato> ContratoLeido = new(LeerContrato);

    [Fact]
    public void Toda_ruta_y_metodo_que_expone_la_API_esta_en_el_contrato()
    {
        var expuestas = Expuestas();

        Assert.NotEmpty(expuestas);
        var faltantes = expuestas.Where(e => !ContratoLeido.Value.Operaciones.Contains((e.Metodo, e.Ruta))).ToList();
        Assert.True(faltantes.Count == 0, "Expuestas pero ausentes del contrato: " + string.Join("; ", faltantes.Select(f => $"{f.Metodo} {f.Ruta}")));
    }

    [Fact]
    public void La_API_expone_las_rutas_de_autenticacion_cuenta_e_invitaciones_ya_implementadas()
    {
        var rutas = Expuestas().Select(e => $"{e.Metodo} {e.Ruta}").ToList();

        foreach (var esperada in new[]
                 {
                     "POST /auth/iniciar-sesion", "POST /auth/segundo-factor", "POST /auth/segundo-factor/recuperacion",
                     "POST /auth/cerrar-sesion", "GET /auth/sesion", "POST /cuenta/segundo-factor",
                     "POST /cuenta/segundo-factor/confirmar", "POST /invitaciones/consultar", "POST /invitaciones/codigos",
                     "POST /invitaciones/activar",
                 })
        {
            Assert.Contains(esperada, rutas);
        }
    }

    [Fact]
    public void Ninguna_ruta_ni_parametro_de_consulta_de_la_API_lleva_datos_personales_ni_tokens()
    {
        var problemas = new List<string>();
        foreach (var accion in Acciones())
        {
            foreach (var parametro in accion.Parametros.Where(p => p.Fuente != BindingSource.Body))
            {
                if (EsProhibido(parametro.Nombre))
                {
                    problemas.Add($"{accion.Metodo} {accion.Ruta}: parámetro '{parametro.Nombre}' ({parametro.Fuente?.Id})");
                }
            }

            problemas.AddRange(Regex.Matches(accion.Ruta, @"\{([^}]+)\}").Select(m => m.Groups[1].Value).Where(EsProhibido)
                .Select(p => $"{accion.Metodo} {accion.Ruta}: segmento de ruta '{p}'"));
        }

        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    [Fact]
    public void Ninguna_ruta_ni_parametro_de_consulta_del_contrato_lleva_datos_personales_ni_tokens()
    {
        var problemas = ContratoLeido.Value.ParametrosDeRutaYConsulta.Where(EsProhibido).ToList();

        Assert.True(problemas.Count == 0, "Parámetros prohibidos en el contrato: " + string.Join(", ", problemas));
    }

    [Fact]
    public void Los_cuerpos_de_solicitud_de_la_API_solo_usan_propiedades_del_esquema_del_contrato()
    {
        var comparados = 0;
        var problemas = new List<string>();
        foreach (var accion in Acciones())
        {
            var cuerpo = accion.Parametros.FirstOrDefault(p => p.Fuente == BindingSource.Body);
            if (cuerpo is null || !ContratoLeido.Value.EsquemaDelCuerpo.TryGetValue((accion.Metodo, accion.Ruta), out var esquema)
                || !ContratoLeido.Value.PropiedadesDeEsquemas.TryGetValue(esquema, out var propiedades))
            {
                continue;
            }

            comparados++;
            // Solo propiedades de instancia: las estáticas (como ConfiguracionDeTramites.PorDefecto) no viajan en el cuerpo.
            var propias = cuerpo.Tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name);
            problemas.AddRange(propias
                .Where(p => !propiedades.Contains(p, StringComparer.OrdinalIgnoreCase))
                .Select(p => $"{accion.Metodo} {accion.Ruta}: '{p}' no está en el esquema {esquema}"));
        }

        Assert.True(comparados >= 3, $"Se compararon solo {comparados} cuerpos con esquema.");
        Assert.True(problemas.Count == 0, string.Join("; ", problemas));
    }

    [Fact]
    public void Los_errores_de_validacion_del_contrato_son_siempre_422_y_nunca_400()
    {
        // P043: la API responde 422 con codigo `validacion` a todo cuerpo o parámetro inválido (incluida la búsqueda sin término).
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "MesaPartes.slnx")))
        {
            raiz = raiz.Parent;
        }

        var lineas = File.ReadAllLines(Path.Combine(
            raiz!.FullName, "specs", "001-instituciones-auth-casilla", "contracts", "openapi.yaml"));

        Assert.DoesNotContain(lineas, linea => Regex.IsMatch(linea, @"^\s+'400':"));
        Assert.Contains(lineas, linea => Regex.IsMatch(linea, @"^\s+'422':"));
    }

    [Theory]
    [InlineData("POST", "/registro/{}/verificar", "201,409,422,429")]
    [InlineData("POST", "/registro/{}/reenviar", "202,422,429")]
    public void El_contrato_declara_las_respuestas_que_la_API_da_en_el_registro(string metodo, string ruta, string esperadas)
    {
        // P068: un registro desconocido o ya verificado responde 422 (codigo_invalido) y nunca 404, para no revelar qué registros existen;
        // la carrera por el mismo DNI al crear la cuenta responde 409; un canal inválido al reenviar responde 422.
        var declaradas = ContratoLeido.Value.Respuestas[(metodo, ruta)];

        Assert.Equal(esperadas.Split(','), declaradas.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Las_rutas_de_apoyo_de_desarrollo_no_se_documentan_en_el_contrato()
    {
        // Regla del contrato del módulo 1 (T067). El del módulo 2 documenta a propósito /dev/mercadopago/* (plan.md, punto 5).
        var contratoDelModuloUno = LeerContrato(File.ReadAllLines(Path.Combine(
            RaizDelRepositorio(), "specs", "001-instituciones-auth-casilla", "contracts", "openapi.yaml")));

        Assert.DoesNotContain(contratoDelModuloUno.Operaciones, o => o.Ruta.StartsWith("/dev", StringComparison.Ordinal));
    }

    // ---------- Apoyo ----------

    private sealed record Contrato(
        HashSet<(string Metodo, string Ruta)> Operaciones,
        Dictionary<(string Metodo, string Ruta), string> EsquemaDelCuerpo,
        Dictionary<string, HashSet<string>> PropiedadesDeEsquemas,
        List<string> ParametrosDeRutaYConsulta,
        Dictionary<(string Metodo, string Ruta), List<string>> Respuestas);

    private sealed record Parametro(string Nombre, BindingSource? Fuente, Type Tipo);

    private sealed record Accion(string Metodo, string Ruta, IReadOnlyList<Parametro> Parametros);

    private static bool EsProhibido(string nombre)
        => ParametrosProhibidos.Any(p => nombre.Equals(p, StringComparison.OrdinalIgnoreCase));

    private static string Normalizar(string ruta)
    {
        var conBarra = ruta.StartsWith('/') ? ruta : "/" + ruta;
        return Regex.Replace(conBarra, @"\{[^}]*\}", "{}");
    }

    private static List<(string Metodo, string Ruta)> Expuestas() => Acciones().Select(a => (a.Metodo, a.Ruta)).Distinct().ToList();

    private static List<Accion> Acciones()
    {
        var clave = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        const string Conexion = "Host=localhost;Port=1;Database=x;Username=u;Password=p";
        using var fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(constructor =>
        {
            constructor.UseEnvironment("Development");
            constructor.Aislar();
            foreach (var (k, v) in new Dictionary<string, string>
                     {
                         ["ConnectionStrings:Aplicacion"] = Conexion,
                         ["ConnectionStrings:Cifrado"] = Conexion,
                         ["Cifrado:ClaveMaestraLocal"] = clave,
                         ["Auditoria:ClaveHuella"] = clave,
                         ["Worker:SecretoOrigen"] = "secreto-de-prueba-que-no-es-real",
                         ["Plataforma:DominioBase"] = "mesadepartesvirtual.win",
                     })
            {
                constructor.UseSetting(k, v);
            }
        });

        var origen = fabrica.Services.GetRequiredService<EndpointDataSource>();
        var acciones = new List<Accion>();
        foreach (var punto in origen.Endpoints.OfType<RouteEndpoint>())
        {
            var ruta = Normalizar(punto.RoutePattern.RawText ?? string.Empty);
            if (RutasQueNoSonDelContrato.Any(r => ruta.StartsWith(r, StringComparison.Ordinal)))
            {
                continue;
            }

            var descriptor = punto.Metadata.GetMetadata<ControllerActionDescriptor>();
            var parametros = descriptor?.Parameters
                .Select(p => new Parametro(p.Name, p.BindingInfo?.BindingSource, p.ParameterType))
                .Where(p => p.Tipo != typeof(CancellationToken))
                .ToList() ?? [];
            foreach (var metodo in punto.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
            {
                acciones.Add(new Accion(metodo.ToUpperInvariant(), ruta, parametros));
            }
        }

        return acciones;
    }

    /// <summary>
    /// Une los contratos de todos los módulos (<c>specs/*/contracts/openapi.yaml</c>): la API expone las rutas del módulo 1 y,
    /// desde T229, también las del módulo 2. Los esquemas se califican con la carpeta del módulo porque ambos contratos
    /// definen esquemas con el mismo nombre (<c>Problema</c>, <c>Dni</c>, …) y cada cuerpo se compara con el de su contrato.
    /// </summary>
    private static string RaizDelRepositorio()
    {
        var carpeta = new DirectoryInfo(AppContext.BaseDirectory);
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "MesaPartes.slnx")))
        {
            carpeta = carpeta.Parent;
        }

        return carpeta!.FullName;
    }

    private static Contrato LeerContrato()
    {
        var archivos = Directory.GetDirectories(Path.Combine(RaizDelRepositorio(), "specs"))
            .Select(modulo => Path.Combine(modulo, "contracts", "openapi.yaml"))
            .Where(File.Exists)
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.True(archivos.Count >= 2, "No se encontraron los contratos de los dos módulos.");

        var union = new Contrato([], [], [], [], []);
        foreach (var archivo in archivos)
        {
            var modulo = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(archivo)))!;
            var contrato = LeerContrato(File.ReadAllLines(archivo));
            union.Operaciones.UnionWith(contrato.Operaciones);
            union.ParametrosDeRutaYConsulta.AddRange(contrato.ParametrosDeRutaYConsulta);
            foreach (var (operacion, esquema) in contrato.EsquemaDelCuerpo)
            {
                union.EsquemaDelCuerpo.TryAdd(operacion, $"{modulo}#{esquema}");
            }

            foreach (var (esquema, propiedades) in contrato.PropiedadesDeEsquemas)
            {
                union.PropiedadesDeEsquemas[$"{modulo}#{esquema}"] = propiedades;
            }

            foreach (var (operacion, codigos) in contrato.Respuestas)
            {
                union.Respuestas.TryAdd(operacion, codigos);
            }
        }

        return union;
    }

    private static Contrato LeerContrato(string[] yaml)
    {
        var operaciones = new HashSet<(string, string)>();
        var cuerpos = new Dictionary<(string, string), string>();
        var esquemas = new Dictionary<string, HashSet<string>>();
        var parametros = new List<string>();
        var respuestas = new Dictionary<(string, string), List<string>>();

        var enPaths = false;
        var enSchemas = false;
        string? ruta = null;
        string? metodo = null;
        var enRequestBody = false;
        string? esquema = null;
        var enProperties = false;

        foreach (var linea in yaml)
        {
            if (linea.Length == 0 || linea.TrimStart().StartsWith('#'))
            {
                continue;
            }

            if (!linea.StartsWith(' '))
            {
                enPaths = linea.StartsWith("paths:", StringComparison.Ordinal);
                enSchemas = false;
                continue;
            }

            if (enPaths)
            {
                var r = RutaDelContrato().Match(linea);
                if (r.Success)
                {
                    ruta = Normalizar(r.Groups[1].Value);
                    metodo = null;
                    enRequestBody = false;
                    parametros.AddRange(Regex.Matches(r.Groups[1].Value, @"\{([^}]+)\}").Select(m => m.Groups[1].Value));
                    continue;
                }

                var m = MetodoDelContrato().Match(linea);
                if (m.Success && ruta is not null)
                {
                    metodo = m.Groups[1].Value.ToUpperInvariant();
                    operaciones.Add((metodo, ruta));
                    enRequestBody = false;
                    continue;
                }

                var codigoDeRespuesta = Regex.Match(linea, @"^        '(\d{3})':");
                if (codigoDeRespuesta.Success && metodo is not null && ruta is not null)
                {
                    if (!respuestas.TryGetValue((metodo, ruta), out var codigos))
                    {
                        respuestas[(metodo, ruta)] = codigos = [];
                    }

                    codigos.Add(codigoDeRespuesta.Groups[1].Value);
                }

                if (linea.StartsWith("      requestBody:", StringComparison.Ordinal))
                {
                    enRequestBody = true;
                }
                else if (linea.StartsWith("      responses:", StringComparison.Ordinal))
                {
                    enRequestBody = false;
                }
                else if (enRequestBody && metodo is not null && ruta is not null && !cuerpos.ContainsKey((metodo, ruta)))
                {
                    // Solo cuenta la referencia directa del cuerpo (bajo `schema:`, 14 espacios): un cuerpo con esquema en línea,
                    // como el de reenviar, referencia esquemas de sus propiedades que no son el cuerpo.
                    var referencia = ReferenciaAEsquema().Match(linea);
                    if (referencia.Success && linea.StartsWith("              $ref", StringComparison.Ordinal))
                    {
                        cuerpos[(metodo, ruta)] = referencia.Groups[1].Value;
                    }
                }

                // Parámetros de consulta o de ruta declarados con `name:` dentro de un `in: query|path`.
                var nombre = Regex.Match(linea, @"^\s+- name:\s*(\w+)\s*$");
                if (nombre.Success)
                {
                    parametros.Add(nombre.Groups[1].Value);
                }

                continue;
            }

            if (linea.StartsWith("  schemas:", StringComparison.Ordinal))
            {
                enSchemas = true;
                continue;
            }

            if (!enSchemas)
            {
                continue;
            }

            var definicion = Regex.Match(linea, @"^    (\w+):\s*$");
            if (definicion.Success)
            {
                esquema = definicion.Groups[1].Value;
                esquemas[esquema] = [];
                enProperties = false;
                continue;
            }

            if (esquema is null)
            {
                continue;
            }

            if (linea.StartsWith("      properties:", StringComparison.Ordinal))
            {
                enProperties = true;
            }
            else if (enProperties && Regex.IsMatch(linea, @"^        (\w+):"))
            {
                esquemas[esquema].Add(Regex.Match(linea, @"^        (\w+):").Groups[1].Value);
            }
            else if (enProperties && Regex.IsMatch(linea, @"^      \S"))
            {
                enProperties = false;
            }
        }

        return new Contrato(operaciones, cuerpos, esquemas, parametros, respuestas);
    }

    [GeneratedRegex(@"^  (/\S*):\s*$")]
    private static partial Regex RutaDelContrato();

    [GeneratedRegex(@"^    (get|post|put|patch|delete):\s*$")]
    private static partial Regex MetodoDelContrato();

    [GeneratedRegex(@"\$ref:\s*'#/components/schemas/(\w+)'")]
    private static partial Regex ReferenciaAEsquema();
}

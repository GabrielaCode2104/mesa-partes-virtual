using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Gestion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Aislamiento;

/// <summary>
/// T283 (RNF-18, SC-207): aislamiento de <c>verificaciones_requisito</c> y <c>observaciones</c> con datos de dos instituciones, y
/// bandejas que no cruzan instituciones ni áreas. En cada institución se presentan por la API tres expedientes; uno se verifica y
/// deriva y otro se observa con el dominio y EF, así las pruebas de las tablas no dependen del controlador. Las de las tablas
/// fallan hasta T289 y las de las bandejas hasta T290.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class GestionAislamientoTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly string[] Tablas = ["verificaciones_requisito", "observaciones"];

    private EscenarioDeInvitaciones _escenario = null!;
    private SiembraDeGestion _a = null!;
    private SiembraDeGestion _b = null!;
    private (Guid EnRevision, Guid Derivado, Guid Observado) _deA;
    private (Guid EnRevision, Guid Derivado, Guid Observado) _deB;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
        });
        _a = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionA, "70");
        _b = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionB, "80");
        _deA = (await _a.PresentarAsync(), await _a.PresentarAsync(), await _a.PresentarAsync());
        _deB = (await _b.PresentarAsync(), await _b.PresentarAsync(), await _b.PresentarAsync());
        await GestionarAsync(_a, _deA.Derivado, _deA.Observado);
        await GestionarAsync(_b, _deB.Derivado, _deB.Observado);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- tablas ----------

    [Fact]
    public async Task Con_la_variable_de_una_institucion_el_SQL_directo_solo_ve_sus_filas()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        foreach (var tabla in Tablas)
        {
            Assert.True(await EscalarAsync(comoB, $"SELECT count(*) FROM {tabla}") == 1, $"{tabla} debería mostrar solo la fila de B");
            Assert.Equal(0, await EscalarAsync(comoB, $"SELECT count(*) FROM {tabla} WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        }
    }

    [Fact]
    public async Task Sin_variable_o_con_contexto_de_plataforma_la_aplicacion_no_ve_ninguna_fila()
    {
        await using var sinContexto = await _escenario.AbrirComoAplicacionSinContextoAsync();
        await using var plataforma = await _escenario.AbrirComoAplicacionAsync("plataforma", null);

        foreach (var tabla in Tablas)
        {
            Assert.Equal(0, await EscalarAsync(sinContexto, $"SELECT count(*) FROM {tabla}"));
            Assert.Equal(0, await EscalarAsync(plataforma, $"SELECT count(*) FROM {tabla}"));
        }
    }

    [Fact]
    public async Task Modificar_o_borrar_filas_de_otra_institucion_no_afecta_a_ninguna()
    {
        await using var comoB = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionB);

        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE observaciones SET estado = 'subsanada' WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM observaciones WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "UPDATE verificaciones_requisito SET conforme = false WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(0, await EjecutarAsync(comoB, "DELETE FROM verificaciones_requisito WHERE institucion_id = @a", ("a", _escenario.InstitucionA)));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM observaciones WHERE institucion_id = '{_escenario.InstitucionA}' AND estado = 'pendiente'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM verificaciones_requisito WHERE institucion_id = '{_escenario.InstitucionA}' AND conforme"));
    }

    [Fact]
    public async Task IgnoreQueryFilters_no_trae_filas_de_otra_institucion_porque_RLS_las_oculta()
    {
        await using var ambito = _escenario.Ambito(_escenario.InstitucionB);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var cancelacion = TestContext.Current.CancellationToken;

        var observaciones = await db.Set<Observacion>().IgnoreQueryFilters().ToListAsync(cancelacion);
        var verificaciones = await db.Set<VerificacionDeRequisito>().IgnoreQueryFilters().ToListAsync(cancelacion);

        Assert.Equal(_escenario.InstitucionB, Assert.Single(observaciones).InstitucionId);
        Assert.Equal(_escenario.InstitucionB, Assert.Single(verificaciones).InstitucionId);
    }

    [Fact]
    public async Task Una_observacion_no_puede_apuntar_a_un_expediente_de_otra_institucion()
    {
        // Copia la observación de A cambiando solo su id y su institución: las claves foráneas compuestas lo impiden.
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(
            propietario,
            "INSERT INTO observaciones SELECT * FROM jsonb_populate_record(NULL::observaciones, " +
            "(SELECT to_jsonb(o) || jsonb_build_object('id', gen_random_uuid(), 'institucion_id', @b) FROM observaciones o WHERE o.institucion_id = @a))",
            ("a", _escenario.InstitucionA), ("b", _escenario.InstitucionB)));

        Assert.Equal("23503", error.SqlState); // violación de clave foránea
    }

    [Fact]
    public async Task El_motivo_de_la_observacion_se_guarda_cifrado_y_se_lee_en_claro_con_la_aplicacion()
    {
        await using var propietario = await _escenario.AbrirComoPropietarioAsync();

        Assert.Equal(0, await EscalarAsync(propietario, "SELECT count(*) FROM observaciones WHERE position(convert_to('firma', 'UTF8') in motivo) > 0"));

        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var observacion = await db.Set<Observacion>().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("La solicitud no tiene firma.", observacion.Motivo);
    }

    // ---------- bandejas por la API ----------

    [Fact]
    public async Task La_bandeja_de_mesa_de_partes_solo_lista_expedientes_de_su_institucion()
    {
        var enRevisionDeA = await _a.BandejaAsync("en_revision");
        var observadosDeA = await _a.BandejaAsync("observados");
        var enRevisionDeB = await _b.BandejaAsync("en_revision");

        Assert.Equal([_deA.EnRevision], enRevisionDeA);
        Assert.Equal([_deA.Observado], observadosDeA);
        Assert.Equal([_deB.EnRevision], enRevisionDeB);
    }

    [Fact]
    public async Task La_bandeja_del_responsable_solo_lista_su_area_y_su_institucion()
    {
        var otra = await _escenario.CrearCuentaAsync("70000009", "otra70@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.ResponsableDeArea);
        var cookieDeOtra = await _escenario.SesionActivaAsync(otra);

        Assert.Equal([_deA.Derivado], await _a.BandejaAsync("derivados", _a.CookieDeResponsable));
        Assert.Equal([_deB.Derivado], await _b.BandejaAsync("derivados", _b.CookieDeResponsable));
        Assert.Empty(await _a.BandejaAsync("derivados", cookieDeOtra));
    }

    [Fact]
    public async Task Un_expediente_de_otra_institucion_es_404_para_el_personal()
    {
        var ver = await _escenario.PedirAsync(HttpMethod.Get, $"/gestion/expedientes/{_deB.EnRevision}", _a.Subdominio, cookie: _a.CookieDeMesa);
        var observar = await _a.AccionAsync(_deB.EnRevision, "observar", new { versionEsperada = 1, motivo = "Falta la firma.", requisitosObservados = Tablas });

        Assert.Equal(HttpStatusCode.NotFound, ver.StatusCode);
        Assert.Equal("El expediente no existe.", await ver.TituloDelProblemaAsync());
        Assert.Equal(HttpStatusCode.NotFound, observar.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM observaciones WHERE expediente_id = '{_deB.EnRevision}'"));
    }

    [Fact]
    public async Task Las_areas_de_destino_de_una_institucion_no_traen_las_de_la_otra()
    {
        // T392 (enmienda 14): cada siembra tiene «Mesa de partes» y el área de su responsable.
        var deA = await AreasAsync(_a);
        var deB = await AreasAsync(_b);

        Assert.Equal(["Área de 70000002", "Mesa de partes"], deA.Select(a => a.Nombre));
        Assert.Equal(["Área de 80000002", "Mesa de partes"], deB.Select(a => a.Nombre));
        Assert.Contains(_a.AreaDeLaResponsable, deA.Select(a => a.Id));
        Assert.DoesNotContain(_b.AreaDeLaResponsable, deA.Select(a => a.Id));
        Assert.Empty(deA.Select(a => a.Id).Intersect(deB.Select(a => a.Id)));
    }

    // ---------- ayudantes ----------

    private async Task<List<(Guid Id, string? Nombre)>> AreasAsync(SiembraDeGestion siembra)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/gestion/areas", siembra.Subdominio, cookie: siembra.CookieDeMesa);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return [.. (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("areas").EnumerateArray()
            .Select(a => (a.GetProperty("id").GetGuid(), a.GetProperty("nombre").GetString()))];
    }

    /// <summary>
    /// Mesa de partes verifica y deriva un expediente y observa otro con el dominio, y guarda la hoja de ruta, las filas y la
    /// observación con EF en la institución de la siembra.
    /// </summary>
    private async Task GestionarAsync(SiembraDeGestion siembra, Guid derivadoId, Guid observadoId)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await using var ambito = _escenario.Ambito(siembra.Institucion);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var calendario = await ambito.ServiceProvider.GetRequiredService<ICalendarioInstitucional>().ObtenerAsync(cancelacion);
        var actor = new ActorDeGestion(siembra.Mesa.Id, Roles.MesaDePartes, null, null);
        var ahora = _escenario.Reloj.AhoraUtc;

        var derivado = await db.Set<Expediente>().SingleAsync(e => e.Id == derivadoId, cancelacion);
        var filas = VerificacionDeRequisitos.ClavesQueCorresponden(derivado.TramiteCongelado, RelacionConElBeneficiario.Propio)
            .Select(clave => new FilaDeVerificacion(clave, true)).ToList();
        var verificacion = VerificacionDeRequisitos.Crear(derivado.TramiteCongelado, RelacionConElBeneficiario.Propio, filas).Valor;
        Agregar(db, derivado.VerificarYDerivar(actor, verificacion, null, null, "Atender con prioridad.", null, 2, ahora).Valor);

        var observado = await db.Set<Expediente>().SingleAsync(e => e.Id == observadoId, cancelacion);
        var clave = VerificacionDeRequisitos.ClavesQueCorresponden(observado.TramiteCongelado, RelacionConElBeneficiario.Propio)[0];
        Agregar(db, observado.Observar(actor, "La solicitud no tiene firma.", [clave], RelacionConElBeneficiario.Propio, 2,
            calendario.Horario, calendario.DiasInhabiles, 2, ahora).Valor);

        await db.SaveChangesAsync(cancelacion);
    }

    private static void Agregar(MesaPartesDbContext db, CambioDeGestion cambio)
    {
        db.AddRange(cambio.Movimientos);
        db.AddRange(cambio.Verificaciones);
        if (cambio.Observacion is { } observacion)
        {
            db.Add(observacion);
        }
    }

    private static async Task<long> EscalarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<int> EjecutarAsync(NpgsqlConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = Crear(conexion, sql, parametros);
        return await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static NpgsqlCommand Crear(NpgsqlConnection conexion, string sql, (string Nombre, object Valor)[] parametros)
    {
        var comando = new NpgsqlCommand(sql, conexion);
        foreach (var (nombre, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nombre, valor);
        }

        return comando;
    }
}

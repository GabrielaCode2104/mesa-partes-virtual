using System.Security.Cryptography;
using System.Text;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Domain.Invitaciones;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Identidad;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Cifrado;

/// <summary>
/// T043 de punta a punta con PostgreSQL real, la migración inicial, el rol de la API (<c>mpv_app</c>) con RLS y las claves
/// de <c>claves_institucion</c> leídas con <c>mpv_cifrado</c>: los datos personales no son legibles en la base, los índices
/// ciegos se calculan por institución, solo se vuelve a cifrar lo que cambió y un valor copiado a otra fila no se descifra
/// (R-05, FR-034).
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ColumnasCifradasTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private readonly string _nombreBase = "t043_" + Guid.NewGuid().ToString("N")[..16];
    private readonly Guid _institucionA = Guid.CreateVersion7();
    private readonly Guid _institucionB = Guid.CreateVersion7();
    private readonly RelojSimulado _reloj = new();
    // Como en producción, los interceptores son singletons: xunit crea una instancia de la clase por prueba y EF Core crea
    // un proveedor interno por cada conjunto distinto de interceptores (más de 20 en el proceso es un error).
    private static readonly InterceptorDeConexion InterceptorDeConexionCompartido = new();
    private static readonly InterceptorDeCifradoDeColumnas InterceptorDeCifrado = new();
    private static readonly InterceptorDeIndicesCiegos InterceptorDeIndices = new();

    private ProveedorDeClavesDeInstitucion _proveedor = null!;

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{_institucionA}', 'Institución A', 'publica', 'cifrado-a', 'activa', '#1F3A5F', now(), now()),
                   ('{_institucionB}', 'Institución B', 'publica', 'cifrado-b', 'activa', '#1F3A5F', now(), now());
            """,
            cancelacion);

        var opcionesDeClaves = new DbContextOptionsBuilder<ClavesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Cifrado))
            .Options;
        _proveedor = new ProveedorDeClavesDeInstitucion(
            new RepositorioDeClaves(new PooledDbContextFactory<ClavesDbContext>(opcionesDeClaves)),
            new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32)),
            _reloj);
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    // ---------- usuarios ----------

    [Fact]
    public async Task Los_datos_personales_de_un_usuario_no_son_legibles_en_la_base_y_se_leen_de_vuelta_descifrados()
    {
        var usuario = NuevoUsuario(_institucionA, "45678912", "rosa@ejemplo.pe", "987654321", "Rosa Quispe Mamani");
        using (var escritura = Abrir(_institucionA))
        {
            escritura.Add(usuario);
            await escritura.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var fila = await LeerFilaAsync("usuarios", usuario.Id, "dni", "nombres", "correo", "celular");
        NoContiene(fila["dni"], "45678912");
        NoContiene(fila["nombres"], "Rosa Quispe Mamani");
        NoContiene(fila["correo"], "rosa@ejemplo.pe");
        NoContiene(fila["celular"], "987654321");

        using var lectura = Abrir(_institucionA);
        var leido = await lectura.Set<Usuario>().SingleAsync(u => u.Id == usuario.Id, TestContext.Current.CancellationToken);
        Assert.Equal("45678912", leido.Dni);
        Assert.Equal("rosa@ejemplo.pe", leido.Correo);
        Assert.Equal("987654321", leido.Celular);
        Assert.Equal("Rosa Quispe Mamani", leido.Nombres);
    }

    [Fact]
    public async Task Los_indices_ciegos_se_calculan_con_la_clave_de_la_institucion_y_no_revelan_el_dato()
    {
        var deA = NuevoUsuario(_institucionA, "11112222", "uno@ejemplo.pe", "911111111", "Uno");
        var deB = NuevoUsuario(_institucionB, "11112222", "uno@ejemplo.pe", "911111111", "Uno");
        await GuardarAsync(_institucionA, deA);
        await GuardarAsync(_institucionB, deB);

        var indiceA = (string)(await LeerValorAsync("usuarios", deA.Id, "dni_idx"))!;
        var indiceB = (string)(await LeerValorAsync("usuarios", deB.Id, "dni_idx"))!;

        var calculadorDeA = new CalculadorDeIndiceCiego(_proveedor, Fijar(_institucionA));
        Assert.Equal(calculadorDeA.DeDni("11112222"), indiceA);
        Assert.Equal(calculadorDeA.DeCorreo("uno@ejemplo.pe"), (string)(await LeerValorAsync("usuarios", deA.Id, "correo_idx"))!);
        Assert.NotEqual(indiceA, indiceB); // el mismo DNI produce índices distintos en instituciones distintas
        Assert.DoesNotContain("11112222", indiceA, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_mismo_dni_se_guarda_en_dos_instituciones_pero_no_dos_veces_en_la_misma()
    {
        await GuardarAsync(_institucionA, NuevoUsuario(_institucionA, "33334444", "a@ejemplo.pe", "922222222", "A"));
        await GuardarAsync(_institucionB, NuevoUsuario(_institucionB, "33334444", "a@ejemplo.pe", "922222222", "B"));

        using var duplicado = Abrir(_institucionA);
        duplicado.Add(NuevoUsuario(_institucionA, "33334444", "otro@ejemplo.pe", "933333333", "A2"));
        var error = await Assert.ThrowsAsync<DbUpdateException>(
            () => duplicado.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Equal("ux_usuarios_institucion_dni", Assert.IsType<PostgresException>(error.InnerException).ConstraintName);
    }

    [Fact]
    public async Task Solo_se_vuelve_a_cifrar_la_columna_que_cambio_y_el_indice_se_recalcula()
    {
        var usuario = NuevoUsuario(_institucionA, "55556666", "antes@ejemplo.pe", "944444444", "Nombre Antes");
        await GuardarAsync(_institucionA, usuario);
        var antes = await LeerFilaAsync("usuarios", usuario.Id, "dni", "nombres", "correo", "celular");
        var indiceAntes = (string)(await LeerValorAsync("usuarios", usuario.Id, "correo_idx"))!;

        using (var edicion = Abrir(_institucionA))
        {
            var cargado = await edicion.Set<Usuario>().SingleAsync(u => u.Id == usuario.Id, TestContext.Current.CancellationToken);
            cargado.Nombres = "Nombre Después";
            cargado.Correo = "despues@ejemplo.pe";
            await edicion.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var despues = await LeerFilaAsync("usuarios", usuario.Id, "dni", "nombres", "correo", "celular");
        Assert.NotEqual(antes["nombres"], despues["nombres"]);
        Assert.NotEqual(antes["correo"], despues["correo"]);
        Assert.Equal(antes["dni"], despues["dni"]); // sin cambios: conserva su sobre cifrado
        Assert.Equal(antes["celular"], despues["celular"]);
        Assert.NotEqual(indiceAntes, (string)(await LeerValorAsync("usuarios", usuario.Id, "correo_idx"))!);

        using var lectura = Abrir(_institucionA);
        var leido = await lectura.Set<Usuario>().SingleAsync(u => u.Id == usuario.Id, TestContext.Current.CancellationToken);
        Assert.Equal("Nombre Después", leido.Nombres);
        Assert.Equal("despues@ejemplo.pe", leido.Correo);
    }

    [Fact]
    public async Task Guardar_sin_cambios_no_vuelve_a_cifrar_nada()
    {
        var usuario = NuevoUsuario(_institucionA, "77778888", "igual@ejemplo.pe", "955555555", "Igual");
        await GuardarAsync(_institucionA, usuario);
        var antes = await LeerFilaAsync("usuarios", usuario.Id, "dni", "nombres", "correo", "celular");

        using (var edicion = Abrir(_institucionA))
        {
            var cargado = await edicion.Set<Usuario>().SingleAsync(u => u.Id == usuario.Id, TestContext.Current.CancellationToken);
            cargado.AccessFailedCount = 1; // otro campo
            await edicion.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var despues = await LeerFilaAsync("usuarios", usuario.Id, "dni", "nombres", "correo", "celular");
        Assert.Equal(antes["dni"], despues["dni"]);
        Assert.Equal(antes["nombres"], despues["nombres"]);
        Assert.Equal(antes["correo"], despues["correo"]);
        Assert.Equal(antes["celular"], despues["celular"]);
    }

    [Fact]
    public async Task Un_valor_cifrado_copiado_a_otra_fila_no_se_descifra()
    {
        var primero = NuevoUsuario(_institucionA, "99990000", "p@ejemplo.pe", "966666666", "Primero");
        var segundo = NuevoUsuario(_institucionA, "99991111", "s@ejemplo.pe", "977777777", "Segundo");
        await GuardarAsync(_institucionA, primero);
        await GuardarAsync(_institucionA, segundo);

        // Un atacante con acceso a la base copia el nombre cifrado del primero sobre el del segundo.
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"UPDATE usuarios SET nombres = (SELECT nombres FROM usuarios WHERE id = '{primero.Id}') WHERE id = '{segundo.Id}';",
            TestContext.Current.CancellationToken);

        using var lectura = Abrir(_institucionA);
        await Assert.ThrowsAnyAsync<CryptographicException>(
            () => lectura.Set<Usuario>().SingleAsync(u => u.Id == segundo.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Una_institucion_no_lee_a_los_usuarios_de_otra()
    {
        var deB = NuevoUsuario(_institucionB, "12123434", "b@ejemplo.pe", "988888888", "De B");
        await GuardarAsync(_institucionB, deB);

        using var comoA = Abrir(_institucionA);
        Assert.Empty(await comoA.Set<Usuario>().Where(u => u.Id == deB.Id).ToListAsync(TestContext.Current.CancellationToken));
    }

    // ---------- invitaciones y mensajes ----------

    [Fact]
    public async Task Los_nombres_y_el_correo_de_una_invitacion_se_cifran_y_su_indice_se_calcula()
    {
        var creador = NuevoUsuario(_institucionA, "20202020", "creador@ejemplo.pe", "900000001", "Creador");
        await GuardarAsync(_institucionA, creador);
        var invitacion = new Invitacion
        {
            InstitucionId = _institucionA,
            NombresEnClaro = "Marta Huamán",
            CorreoEnClaro = "marta@ejemplo.pe",
            Rol = Invitacion.RolDirector,
            TokenHash = Guid.NewGuid().ToString("N"),
            ExpiraEn = _reloj.AhoraUtc.AddHours(72),
            CreadaPor = creador.Id,
        };
        await GuardarAsync(_institucionA, invitacion);

        var fila = await LeerFilaAsync("invitaciones", invitacion.Id, "nombres", "correo");
        NoContiene(fila["nombres"], "Marta Huamán");
        NoContiene(fila["correo"], "marta@ejemplo.pe");
        Assert.Equal(
            new CalculadorDeIndiceCiego(_proveedor, Fijar(_institucionA)).DeCorreo("marta@ejemplo.pe"),
            (string)(await LeerValorAsync("invitaciones", invitacion.Id, "correo_idx"))!);

        using var lectura = Abrir(_institucionA);
        var leida = await lectura.Set<Invitacion>().SingleAsync(i => i.Id == invitacion.Id, TestContext.Current.CancellationToken);
        Assert.Equal("Marta Huamán", leida.NombresEnClaro);
        Assert.Equal("marta@ejemplo.pe", leida.CorreoEnClaro);
    }

    [Fact]
    public async Task El_destinatario_y_los_parametros_de_un_mensaje_se_cifran()
    {
        var mensaje = new MensajeSaliente
        {
            InstitucionId = _institucionA,
            Canal = MensajeSaliente.CanalCorreo,
            Plantilla = "codigo_verificacion",
            DestinatarioEnClaro = "destino@ejemplo.pe",
            ParametrosEnClaro = "{\"codigo\":\"123456\"}",
            CreadoEn = _reloj.AhoraUtc,
        };
        await GuardarAsync(_institucionA, mensaje);

        var fila = await LeerFilaAsync("mensajes_salientes", mensaje.Id, "destinatario", "parametros");
        NoContiene(fila["destinatario"], "destino@ejemplo.pe");
        NoContiene(fila["parametros"], "123456");

        using var lectura = Abrir(_institucionA);
        var leido = await lectura.Set<MensajeSaliente>().SingleAsync(m => m.Id == mensaje.Id, TestContext.Current.CancellationToken);
        Assert.Equal("destino@ejemplo.pe", leido.DestinatarioEnClaro);
        Assert.Equal("{\"codigo\":\"123456\"}", leido.ParametrosEnClaro);
    }

    // ---------- Falla cerrado ----------

    [Fact]
    public async Task Con_texto_en_claro_y_sin_protector_en_el_contexto_se_falla_cerrado_y_no_se_guarda_nada()
    {
        var usuario = NuevoUsuario(_institucionA, "30303030", "x@ejemplo.pe", "900000002", "Sin Protector");
        using var sinProtector = Abrir(_institucionA, conProtector: false);
        sinProtector.Add(usuario);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sinProtector.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(0, await ContarAsync($"SELECT count(*) FROM usuarios WHERE id = '{usuario.Id}'"));
    }

    [Fact]
    public void El_catalogo_cubre_las_columnas_de_datos_personales_de_usuarios_invitaciones_y_mensajes()
    {
        var columnas = ColumnasCifradas.Todas.Select(c => $"{c.Tabla}.{c.Columna}").Order(StringComparer.Ordinal).ToList();

        Assert.Equal(
            [
                "adjuntos.nombre_original",
                "beneficiarios.dni", "beneficiarios.nombres",
                "borradores_presentacion.beneficiario_dni", "borradores_presentacion.beneficiario_nombres",
                // T272 (R-203): el token de acceso y la firma secreta de Mercado Pago se guardan cifrados con el sobre de la institución.
                "credenciales_pago.access_token", "credenciales_pago.webhook_secret",
                // T303 (data-model.md firmas.motivo [C]): el motivo de la denegación puede nombrar a personas.
                "firmas.motivo_cifrado",
                "invitaciones.correo", "invitaciones.nombres",
                "invitaciones_plataforma.correo", "invitaciones_plataforma.nombres",
                "mensajes_salientes.destinatario", "mensajes_salientes.parametros",
                "movimientos.comentario",
                // T289 (data-model.md observaciones.motivo [C]): el motivo de la observación puede nombrar a personas.
                "observaciones.motivo",
                "registros_pendientes.datos",
                "usuarios.celular", "usuarios.correo", "usuarios.dni", "usuarios.nombres",
            ],
            columnas);
    }

    // ---------- Apoyo ----------

    private Usuario NuevoUsuario(Guid institucion, string dni, string correo, string celular, string nombres) => new()
    {
        Id = Guid.CreateVersion7(),
        InstitucionId = institucion,
        Dni = dni,
        Correo = correo,
        Celular = celular,
        Nombres = nombres,
        CreadoEn = _reloj.AhoraUtc,
        SecurityStamp = Guid.NewGuid().ToString("N"),
    };

    private static ContextoDeInstitucion Fijar(Guid institucion)
    {
        var contexto = new ContextoDeInstitucion();
        contexto.FijarInstitucion(institucion);
        return contexto;
    }

    private MesaPartesDbContext Abrir(Guid institucion, bool conProtector = true)
    {
        var contexto = Fijar(institucion);
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
            .AddInterceptors(InterceptorDeConexionCompartido, InterceptorDeCifrado, InterceptorDeIndices)
            .Options;
        return conProtector
            ? new MesaPartesDbContext(
                opciones, contexto, _reloj, new ProtectorDeDatos(_proveedor, contexto), new CalculadorDeIndiceCiego(_proveedor, contexto))
            : new MesaPartesDbContext(opciones, contexto, _reloj);
    }

    private async Task GuardarAsync(Guid institucion, object entidad)
    {
        using var contexto = Abrir(institucion);
        contexto.Add(entidad);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<Dictionary<string, byte[]>> LeerFilaAsync(string tabla, Guid id, params string[] columnas)
    {
        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand($"SELECT {string.Join(", ", columnas)} FROM {tabla} WHERE id = @id", conexion);
        comando.Parameters.AddWithValue("id", id);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));
        return columnas.ToDictionary(c => c, c => (byte[])lector[c]);
    }

    private async Task<object?> LeerValorAsync(string tabla, Guid id, string columna)
    {
        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand($"SELECT {columna} FROM {tabla} WHERE id = @id", conexion);
        comando.Parameters.AddWithValue("id", id);
        return await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    private async Task<long> ContarAsync(string sql)
    {
        await using var conexion = await AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(sql, conexion);
        return (long)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    private async Task<NpgsqlConnection> AbrirComoPropietarioAsync()
    {
        var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }

    private static void NoContiene(byte[] sobre, string textoEnClaro)
        => Assert.False(
            sobre.AsSpan().IndexOf(Encoding.UTF8.GetBytes(textoEnClaro)) >= 0,
            $"La base contiene «{textoEnClaro}» en claro.");
}

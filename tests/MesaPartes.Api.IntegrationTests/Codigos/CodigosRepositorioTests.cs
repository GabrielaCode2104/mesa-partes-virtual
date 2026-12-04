using System.Security.Cryptography;
using MesaPartes.Api.IntegrationTests.Aislamiento;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Api.Middleware;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Codigos;

/// <summary>
/// T055 con PostgreSQL real: el servicio de códigos con su almacén, el hash con la clave de la institución y los conteos
/// por destino en la base de datos, aislados por institución (RLS y filtro de EF Core).
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class CodigosRepositorioTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Correo = "rosa.quispe@ejemplo.pe";

    private static readonly InterceptorDeConexion InterceptorDeConexionCompartido = new();

    private readonly string _nombreBase = "t055_" + Guid.NewGuid().ToString("N")[..16];
    private readonly Guid _institucionA = Guid.CreateVersion7();
    private readonly Guid _institucionB = Guid.CreateVersion7();
    private readonly RelojSimulado _reloj = new();
    private ProveedorDeClavesDeInstitucion _claves = null!;

    public async ValueTask InitializeAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await EsquemaInicial.PrepararAsync(postgres, _nombreBase, cancelacion);
        await postgres.EjecutarEnBaseAsync(
            _nombreBase,
            $"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{_institucionA}', 'Institución A', 'publica', 'codigos-a', 'activa', '#1F3A5F', now(), now()),
                   ('{_institucionB}', 'Institución B', 'publica', 'codigos-b', 'activa', '#1F3A5F', now(), now());
            """,
            cancelacion);

        var opcionesDeClaves = new DbContextOptionsBuilder<ClavesDbContext>()
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Cifrado))
            .Options;
        _claves = new ProveedorDeClavesDeInstitucion(
            new RepositorioDeClaves(new PooledDbContextFactory<ClavesDbContext>(opcionesDeClaves)),
            new EnvolturaLocalDeClaveMaestra(RandomNumberGenerator.GetBytes(32)),
            _reloj);
    }

    public async ValueTask DisposeAsync() => await postgres.EliminarBaseAsync(_nombreBase);

    /// <summary>
    /// Un registro pendiente real de la institución (T094): <c>codigos_verificacion.registro_pendiente_id</c> ya tiene clave foránea
    /// hacia <c>registros_pendientes</c>, así que un código de registro necesita su registro. Usa los textos legales sembrados.
    /// </summary>
    private PropietarioDeCodigo RegistroDe(Guid institucion)
    {
        var id = Guid.CreateVersion7();
        const string texto = "0197b000-0000-7000-8000-000000000001";
        postgres.EjecutarEnBaseAsync(
            _nombreBase,
            "INSERT INTO registros_pendientes (id, institucion_id, dni_idx, correo_idx, datos, contrasena_hash, terminos_notificacion_id, datos_personales_id, declaracion_jurada_id, creado_en, expira_en) " +
            $"VALUES ('{id}', '{institucion}', 'dni-{id:N}', 'correo-{id:N}', '\\x01', 'hash', '{texto}', '{texto}', '{texto}', now(), now() + interval '1 hour');",
            TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        return new PropietarioDeCodigo(null, id, null);
    }

    [Fact]
    public async Task Emitir_y_verificar_un_codigo_de_punta_a_punta_lo_consume_y_solo_guarda_el_hash()
    {
        var propietario = RegistroDe(_institucionA);
        string codigo;
        await using (var ambito = Abrir(_institucionA))
        {
            var servicio = ambito.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>();
            codigo = (await servicio.EmitirAsync(new SolicitudDeCodigo(propietario, "correo", "registro", Correo), TestContext.Current.CancellationToken)).Valor.Codigo;
        }

        await using (var conexion = await AbrirComoPropietarioAsync())
        {
            await using var comando = new NpgsqlCommand("SELECT codigo_hash || '|' || coalesce(destino_idx, '') FROM codigos_verificacion", conexion);
            var fila = (string)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
            Assert.DoesNotContain(codigo, fila, StringComparison.Ordinal);
            Assert.DoesNotContain(Correo, fila, StringComparison.OrdinalIgnoreCase);
        }

        await using (var ambito = Abrir(_institucionA))
        {
            var servicio = ambito.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>();
            Assert.True((await servicio.VerificarAsync(propietario, "correo", "registro", codigo, TestContext.Current.CancellationToken)).EsExito);
            Assert.Equal(
                "codigo_invalido",
                (await servicio.VerificarAsync(propietario, "correo", "registro", codigo, TestContext.Current.CancellationToken)).Error!.Codigo);
        }
    }

    [Fact]
    public async Task Cinco_intentos_fallidos_agotan_el_codigo_en_la_base_de_datos()
    {
        var propietario = RegistroDe(_institucionA);
        await using var ambito = Abrir(_institucionA);
        var servicio = ambito.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>();
        var emitido = (await servicio.EmitirAsync(new SolicitudDeCodigo(propietario, "correo", "registro", Correo), TestContext.Current.CancellationToken)).Valor;
        var incorrecto = emitido.Codigo == "123456" ? "654321" : "123456";

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal("codigo_invalido", (await servicio.VerificarAsync(propietario, "correo", "registro", incorrecto, TestContext.Current.CancellationToken)).Error!.Codigo);
        }

        Assert.Equal("intentos_agotados", (await servicio.VerificarAsync(propietario, "correo", "registro", incorrecto, TestContext.Current.CancellationToken)).Error!.Codigo);
        Assert.Equal("intentos_agotados", (await servicio.VerificarAsync(propietario, "correo", "registro", emitido.Codigo, TestContext.Current.CancellationToken)).Error!.Codigo);
    }

    [Fact]
    public async Task El_maximo_por_hora_se_cuenta_en_la_base_entre_ambitos_distintos_y_vale_por_institucion()
    {
        // Cada envío usa un ámbito (solicitud) distinto: el conteo no depende de la memoria de un proceso.
        for (var envio = 0; envio < 5; envio++)
        {
            await using var ambito = Abrir(_institucionA);
            var servicio = ambito.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>();
            var propietario = RegistroDe(_institucionA);
            Assert.True((await servicio.EmitirAsync(new SolicitudDeCodigo(propietario, "correo", "registro", Correo), TestContext.Current.CancellationToken)).EsExito);
            _reloj.Avanzar(TimeSpan.FromSeconds(45));
        }

        await using (var ambito = Abrir(_institucionA))
        {
            var servicio = ambito.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>();
            var sexto = await servicio.EmitirAsync(
                new SolicitudDeCodigo(RegistroDe(_institucionA), "correo", "registro", Correo),
                TestContext.Current.CancellationToken);
            Assert.Equal("demasiadas_solicitudes", sexto.Error!.Codigo);
        }

        // Otra institución tiene sus propios conteos y su propia clave: el mismo correo no se ve afectado.
        await using (var ambito = Abrir(_institucionB))
        {
            var servicio = ambito.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>();
            var deB = await servicio.EmitirAsync(
                new SolicitudDeCodigo(RegistroDe(_institucionB), "correo", "registro", Correo),
                TestContext.Current.CancellationToken);
            Assert.True(deB.EsExito);
        }
    }

    [Fact]
    public async Task La_espera_de_45_segundos_se_aplica_entre_solicitudes()
    {
        await using (var ambito = Abrir(_institucionA))
        {
            var servicio = ambito.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>();
            var propietario = RegistroDe(_institucionA);
            Assert.True((await servicio.EmitirAsync(new SolicitudDeCodigo(propietario, "correo", "registro", Correo), TestContext.Current.CancellationToken)).EsExito);
        }

        _reloj.Avanzar(TimeSpan.FromSeconds(30));
        await using (var ambito = Abrir(_institucionA))
        {
            var servicio = ambito.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>();
            var otro = RegistroDe(_institucionA);
            var resultado = await servicio.EmitirAsync(new SolicitudDeCodigo(otro, "correo", "registro", Correo), TestContext.Current.CancellationToken);
            Assert.Equal("demasiadas_solicitudes", resultado.Error!.Codigo);
        }
    }

    [Fact]
    public async Task Una_institucion_no_verifica_los_codigos_de_otra()
    {
        var propietario = RegistroDe(_institucionA);
        string codigo;
        await using (var ambito = Abrir(_institucionA))
        {
            var servicio = ambito.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>();
            codigo = (await servicio.EmitirAsync(new SolicitudDeCodigo(propietario, "correo", "registro", Correo), TestContext.Current.CancellationToken)).Valor.Codigo;
        }

        await using var comoB = Abrir(_institucionB);
        var resultado = await comoB.ServiceProvider.GetRequiredService<ICodigosDeVerificacion>()
            .VerificarAsync(propietario, "correo", "registro", codigo, TestContext.Current.CancellationToken);

        Assert.Equal("codigo_invalido", resultado.Error!.Codigo);
    }

    // ---------- Apoyo ----------

    private AsyncServiceScope Abrir(Guid institucion)
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AddSingleton<IReloj>(_reloj);
        servicios.AddSingleton<IProveedorDeClaves>(_claves);
        servicios.AddScoped<ContextoDeInstitucion>();
        servicios.AddScoped<IContextoDeInstitucion>(p => p.GetRequiredService<ContextoDeInstitucion>());
        servicios.AddScoped<ProtectorDeDatos>();
        servicios.AddScoped<CalculadorDeIndiceCiego>();
        servicios.AddDbContext<MesaPartesDbContext>(opciones => opciones
            .UseNpgsql(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Aplicacion))
            .AddInterceptors(InterceptorDeConexionCompartido));
        servicios.AgregarCodigosDeVerificacion(new SeguridadOptions());

        var ambito = servicios.BuildServiceProvider().CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<ContextoDeInstitucion>().FijarInstitucion(institucion);
        return ambito;
    }

    private async Task<NpgsqlConnection> AbrirComoPropietarioAsync()
    {
        var conexion = new NpgsqlConnection(postgres.CadenaDeConexionPara(_nombreBase, RolDeBaseDeDatos.Propietario));
        await conexion.OpenAsync(TestContext.Current.CancellationToken);
        return conexion;
    }
}

using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Codigos;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Tests.Codigos;

/// <summary>
/// T054 (FR-009, FR-013, R-06): el código de verificación es de 6 dígitos con aleatoriedad criptográfica, se guarda solo
/// como hash, vale 10 minutos, admite 5 intentos, es de un solo uso, el nuevo invalida el anterior, hay 45 segundos entre
/// envíos y un máximo por hora y por destino contado en la base de datos. Fallan hasta que T055 cree el servicio.
/// </summary>
public sealed class CodigosDeVerificacionTests
{
    private const string Correo = "correo";
    private const string Sms = "sms";
    private const string Registro = "registro";
    private const string DestinoDeCorreo = "rosa@ejemplo.pe";

    private readonly RelojDePrueba _reloj = new();
    private readonly RepositorioEnMemoria _repositorio = new();
    private readonly PropietarioDeCodigo _propietario = new(null, Guid.CreateVersion7(), null);

    private CodigosDeVerificacion Crear(SeguridadOptions? opciones = null, IGeneradorDeCodigos? generador = null)
        => new(_repositorio, new HasherDePrueba(), generador ?? new GeneradorDeCodigosCriptografico(), _reloj, opciones ?? new SeguridadOptions());

    private static SolicitudDeCodigo Solicitud(PropietarioDeCodigo propietario, string canal = Correo, string destino = DestinoDeCorreo)
        => new(propietario, canal, Registro, destino);

    // ---------- generación ----------

    [Fact]
    public async Task El_codigo_tiene_6_digitos_y_conserva_los_ceros_a_la_izquierda()
    {
        var servicio = Crear(generador: new GeneradorFijo(7));

        var emitido = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;

        Assert.Equal("000007", emitido.Codigo);
    }

    [Fact]
    public void El_generador_criptografico_produce_6_digitos_distintos_y_sin_sesgo_evidente()
    {
        var generador = new GeneradorDeCodigosCriptografico();

        var codigos = Enumerable.Range(0, 3000).Select(_ => generador.Generar()).ToList();

        Assert.All(codigos, c => Assert.Matches("^[0-9]{6}$", c));
        Assert.True(codigos.Distinct().Count() > 2900, "Hay demasiados códigos repetidos para 6 dígitos aleatorios.");
        for (var posicion = 0; posicion < 6; posicion++)
        {
            Assert.Equal(10, codigos.Select(c => c[posicion]).Distinct().Count()); // aparecen los 10 dígitos en cada posición
        }
    }

    // ---------- solo el hash ----------

    [Fact]
    public async Task Solo_se_guarda_el_hash_nunca_el_codigo()
    {
        var servicio = Crear();

        var emitido = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;

        var guardado = Assert.Single(_repositorio.Codigos);
        Assert.NotEqual(emitido.Codigo, guardado.CodigoHash);
        Assert.DoesNotContain(emitido.Codigo, guardado.CodigoHash, StringComparison.Ordinal);
        Assert.Equal(emitido.CodigoId, guardado.Id);
    }

    // ---------- vigencia ----------

    [Fact]
    public async Task El_codigo_vale_10_minutos()
    {
        var servicio = Crear();
        var emitido = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;

        Assert.Equal(_reloj.AhoraUtc.AddMinutes(10), emitido.ExpiraEn);

        _reloj.Avanzar(TimeSpan.FromMinutes(10).Subtract(TimeSpan.FromSeconds(1)));
        Assert.True((await servicio.VerificarAsync(_propietario, Correo, Registro, emitido.Codigo, TestContext.Current.CancellationToken)).EsExito);
    }

    [Fact]
    public async Task Pasados_los_10_minutos_el_codigo_esta_vencido_aunque_sea_correcto()
    {
        var servicio = Crear();
        var emitido = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;

        _reloj.Avanzar(TimeSpan.FromMinutes(10));
        var resultado = await servicio.VerificarAsync(_propietario, Correo, Registro, emitido.Codigo, TestContext.Current.CancellationToken);

        Assert.Equal("codigo_vencido", resultado.Error!.Codigo);
    }

    // ---------- intentos ----------

    [Fact]
    public async Task Hay_un_maximo_de_5_intentos_y_el_quinto_fallido_agota_el_codigo()
    {
        var servicio = Crear();
        var emitido = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;
        var incorrecto = emitido.Codigo == "111111" ? "222222" : "111111";

        for (var intento = 1; intento <= 4; intento++)
        {
            var fallo = await servicio.VerificarAsync(_propietario, Correo, Registro, incorrecto, TestContext.Current.CancellationToken);
            Assert.Equal("codigo_invalido", fallo.Error!.Codigo);
        }

        var quinto = await servicio.VerificarAsync(_propietario, Correo, Registro, incorrecto, TestContext.Current.CancellationToken);
        Assert.Equal("intentos_agotados", quinto.Error!.Codigo);

        // Ya agotado: ni el código correcto sirve.
        var correcto = await servicio.VerificarAsync(_propietario, Correo, Registro, emitido.Codigo, TestContext.Current.CancellationToken);
        Assert.Equal("intentos_agotados", correcto.Error!.Codigo);
    }

    [Fact]
    public async Task Los_intentos_fallidos_de_un_propietario_no_afectan_a_otro()
    {
        var servicio = Crear();
        var otro = new PropietarioDeCodigo(null, Guid.CreateVersion7(), null);
        var emitidoA = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;
        var emitidoB = (await servicio.EmitirAsync(Solicitud(otro, destino: "otro@ejemplo.pe"), TestContext.Current.CancellationToken)).Valor;

        for (var i = 0; i < 5; i++)
        {
            await servicio.VerificarAsync(_propietario, Correo, Registro, "000000" == emitidoA.Codigo ? "000001" : "000000", TestContext.Current.CancellationToken);
        }

        Assert.True((await servicio.VerificarAsync(otro, Correo, Registro, emitidoB.Codigo, TestContext.Current.CancellationToken)).EsExito);
    }

    // ---------- un solo uso ----------

    [Fact]
    public async Task El_codigo_es_de_un_solo_uso()
    {
        var servicio = Crear();
        var emitido = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;

        Assert.True((await servicio.VerificarAsync(_propietario, Correo, Registro, emitido.Codigo, TestContext.Current.CancellationToken)).EsExito);
        var segundo = await servicio.VerificarAsync(_propietario, Correo, Registro, emitido.Codigo, TestContext.Current.CancellationToken);

        Assert.Equal("codigo_invalido", segundo.Error!.Codigo);
    }

    [Fact]
    public async Task Un_codigo_de_otro_canal_o_de_otro_proposito_no_sirve()
    {
        var servicio = Crear();
        var emitido = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;

        var otroCanal = await servicio.VerificarAsync(_propietario, Sms, Registro, emitido.Codigo, TestContext.Current.CancellationToken);
        var otroProposito = await servicio.VerificarAsync(_propietario, Correo, "activacion_invitacion", emitido.Codigo, TestContext.Current.CancellationToken);

        Assert.Equal("codigo_invalido", otroCanal.Error!.Codigo);
        Assert.Equal("codigo_invalido", otroProposito.Error!.Codigo);
    }

    // ---------- el nuevo invalida el anterior ----------

    [Fact]
    public async Task El_codigo_nuevo_invalida_el_anterior()
    {
        var servicio = Crear(generador: new GeneradorSecuencial(["111111", "222222"]));
        var primero = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;
        _reloj.Avanzar(TimeSpan.FromSeconds(45));
        var segundo = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;

        var conElViejo = await servicio.VerificarAsync(_propietario, Correo, Registro, primero.Codigo, TestContext.Current.CancellationToken);
        var conElNuevo = await servicio.VerificarAsync(_propietario, Correo, Registro, segundo.Codigo, TestContext.Current.CancellationToken);

        Assert.Equal("codigo_invalido", conElViejo.Error!.Codigo);
        Assert.True(conElNuevo.EsExito);
    }

    // ---------- reenvíos ----------

    [Fact]
    public async Task Hay_que_esperar_45_segundos_entre_envios_al_mismo_destino()
    {
        var servicio = Crear();
        await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken);

        _reloj.Avanzar(TimeSpan.FromSeconds(44));
        var muyPronto = await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken);
        _reloj.Avanzar(TimeSpan.FromSeconds(1));
        var enPunto = await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken);

        Assert.Equal("demasiadas_solicitudes", muyPronto.Error!.Codigo);
        Assert.Equal(TipoDeError.DemasiadasSolicitudes, muyPronto.Error.Tipo);
        Assert.True(enPunto.EsExito);
    }

    [Fact]
    public async Task El_envio_rechazado_por_espera_no_cuenta_ni_invalida_el_codigo_vigente()
    {
        var servicio = Crear();
        var vigente = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;

        _reloj.Avanzar(TimeSpan.FromSeconds(10));
        await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken);

        Assert.Single(_repositorio.Codigos);
        Assert.True((await servicio.VerificarAsync(_propietario, Correo, Registro, vigente.Codigo, TestContext.Current.CancellationToken)).EsExito);
    }

    [Fact]
    public async Task Hay_un_maximo_de_5_envios_por_hora_por_destino_aunque_cambie_el_propietario()
    {
        var servicio = Crear();
        for (var envio = 1; envio <= 5; envio++)
        {
            // Cada envío es de un registro pendiente distinto: el límite es por destino, no por registro.
            var propietario = new PropietarioDeCodigo(null, Guid.CreateVersion7(), null);
            Assert.True((await servicio.EmitirAsync(Solicitud(propietario), TestContext.Current.CancellationToken)).EsExito, $"El envío {envio} debía pasar.");
            _reloj.Avanzar(TimeSpan.FromSeconds(45));
        }

        var sexto = await servicio.EmitirAsync(Solicitud(new PropietarioDeCodigo(null, Guid.CreateVersion7(), null)), TestContext.Current.CancellationToken);

        Assert.Equal("demasiadas_solicitudes", sexto.Error!.Codigo);
    }

    [Fact]
    public async Task Pasada_la_hora_el_destino_vuelve_a_poder_recibir_codigos()
    {
        var servicio = Crear();
        for (var envio = 0; envio < 5; envio++)
        {
            await servicio.EmitirAsync(Solicitud(new PropietarioDeCodigo(null, Guid.CreateVersion7(), null)), TestContext.Current.CancellationToken);
            _reloj.Avanzar(TimeSpan.FromSeconds(45));
        }

        _reloj.Avanzar(TimeSpan.FromHours(1));
        var luegoDeLaHora = await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken);

        Assert.True(luegoDeLaHora.EsExito);
    }

    [Fact]
    public async Task El_limite_es_por_destino_y_por_canal()
    {
        var servicio = Crear();
        for (var envio = 0; envio < 5; envio++)
        {
            await servicio.EmitirAsync(Solicitud(new PropietarioDeCodigo(null, Guid.CreateVersion7(), null)), TestContext.Current.CancellationToken);
            _reloj.Avanzar(TimeSpan.FromSeconds(45));
        }

        var otroDestino = await servicio.EmitirAsync(Solicitud(_propietario, destino: "otra@ejemplo.pe"), TestContext.Current.CancellationToken);
        var otroCanal = await servicio.EmitirAsync(Solicitud(_propietario, Sms, "987654321"), TestContext.Current.CancellationToken);

        Assert.True(otroDestino.EsExito);
        Assert.True(otroCanal.EsExito);
    }

    [Fact]
    public async Task El_destino_se_compara_sin_distinguir_mayusculas_ni_espacios()
    {
        var servicio = Crear();
        await servicio.EmitirAsync(Solicitud(_propietario, destino: "Rosa@Ejemplo.pe"), TestContext.Current.CancellationToken);

        _reloj.Avanzar(TimeSpan.FromSeconds(10));
        var otraEscritura = await servicio.EmitirAsync(Solicitud(_propietario, destino: " rosa@ejemplo.pe "), TestContext.Current.CancellationToken);

        Assert.Equal("demasiadas_solicitudes", otraEscritura.Error!.Codigo);
    }

    // ---------- parámetros de SeguridadOptions ----------

    [Fact]
    public void Los_valores_por_defecto_son_los_de_R_06()
    {
        var opciones = new SeguridadOptions();

        Assert.Equal(6, opciones.LongitudDelCodigo);
        Assert.Equal(TimeSpan.FromMinutes(10), opciones.VigenciaDelCodigo);
        Assert.Equal(5, opciones.MaximoDeIntentosDelCodigo);
        Assert.Equal(TimeSpan.FromSeconds(45), opciones.EsperaEntreEnvios);
        Assert.Equal(5, opciones.MaximoDeEnviosPorHora);
        Assert.Equal(TimeSpan.FromHours(1), opciones.VentanaDeEnvios);
    }

    [Fact]
    public async Task Cambiar_las_opciones_cambia_el_comportamiento_sin_cambiar_el_codigo()
    {
        var opciones = new SeguridadOptions
        {
            VigenciaDelCodigo = TimeSpan.FromMinutes(2),
            MaximoDeIntentosDelCodigo = 2,
            EsperaEntreEnvios = TimeSpan.FromSeconds(5),
            MaximoDeEnviosPorHora = 2,
        };
        var servicio = Crear(opciones);

        var emitido = (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Valor;
        Assert.Equal(_reloj.AhoraUtc.AddMinutes(2), emitido.ExpiraEn);

        _reloj.Avanzar(TimeSpan.FromSeconds(5));
        Assert.True((await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).EsExito);
        _reloj.Avanzar(TimeSpan.FromSeconds(5));
        Assert.Equal("demasiadas_solicitudes", (await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken)).Error!.Codigo);
    }

    // ---------- validación de entradas ----------

    [Theory]
    [InlineData("whatsapp", "registro")]
    [InlineData("correo", "cambio_de_correo")]
    public async Task Un_canal_o_un_proposito_desconocido_se_rechaza(string canal, string proposito)
    {
        var servicio = Crear();

        await Assert.ThrowsAsync<ArgumentException>(() => servicio.EmitirAsync(
            new SolicitudDeCodigo(_propietario, canal, proposito, DestinoDeCorreo), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void El_propietario_debe_ser_exactamente_uno()
    {
        Assert.Throws<ArgumentException>(() => new PropietarioDeCodigo(null, null, null));
        Assert.Throws<ArgumentException>(() => new PropietarioDeCodigo(Guid.NewGuid(), Guid.NewGuid(), null));
    }

    [Fact]
    public async Task Un_codigo_que_no_tiene_6_digitos_no_cuenta_como_intento_valido_pero_no_revela_el_formato()
    {
        var servicio = Crear();
        await servicio.EmitirAsync(Solicitud(_propietario), TestContext.Current.CancellationToken);

        var resultado = await servicio.VerificarAsync(_propietario, Correo, Registro, "abc", TestContext.Current.CancellationToken);

        Assert.Equal("codigo_invalido", resultado.Error!.Codigo);
    }

    // ---------- dobles de prueba ----------

    private sealed class RelojDePrueba : IReloj
    {
        public DateTimeOffset AhoraUtc { get; private set; } = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

        public void Avanzar(TimeSpan tiempo) => AhoraUtc += tiempo;
    }

    private sealed class HasherDePrueba : IHasherDeCodigos
    {
        public string Hash(Guid codigoId, string codigo)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{codigoId:D}|{codigo}")));
    }

    private sealed class GeneradorFijo(int valor) : IGeneradorDeCodigos
    {
        public string Generar() => valor.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private sealed class GeneradorSecuencial(string[] codigos) : IGeneradorDeCodigos
    {
        private int _siguiente;

        public string Generar() => codigos[_siguiente++];
    }

    private sealed class RepositorioEnMemoria : ICodigosRepositorio
    {
        public List<Guardado> Codigos { get; } = [];

        public sealed class Guardado
        {
            public Guid Id { get; init; }

            public PropietarioDeCodigo Propietario { get; init; } = null!;

            public string Canal { get; init; } = string.Empty;

            public string Proposito { get; init; } = string.Empty;

            public string Destino { get; init; } = string.Empty;

            public string CodigoHash { get; init; } = string.Empty;

            public DateTimeOffset CreadoEn { get; init; }

            public DateTimeOffset ExpiraEn { get; init; }

            public int Intentos { get; set; }

            public DateTimeOffset? UsadoEn { get; set; }
        }

        public Task<DateTimeOffset?> UltimoEnvioAsync(string canal, string destino, CancellationToken cancelacion)
            => Task.FromResult(Codigos.Where(c => c.Canal == canal && c.Destino == destino).Select(c => (DateTimeOffset?)c.CreadoEn).Max());

        public Task<int> ContarEnviosDesdeAsync(string canal, string destino, DateTimeOffset desde, CancellationToken cancelacion)
            => Task.FromResult(Codigos.Count(c => c.Canal == canal && c.Destino == destino && c.CreadoEn >= desde));

        public Task ReemplazarAsync(
            PropietarioDeCodigo propietario, string canal, string proposito, string destino, NuevoCodigo nuevo, DateTimeOffset ahora,
            CancellationToken cancelacion)
        {
            foreach (var anterior in Codigos.Where(c => c.Propietario == propietario && c.Canal == canal && c.Proposito == proposito && c.UsadoEn is null))
            {
                anterior.UsadoEn = ahora; // invalidado
            }

            Codigos.Add(new Guardado
            {
                Id = nuevo.Id, Propietario = propietario, Canal = canal, Proposito = proposito, Destino = destino,
                CodigoHash = nuevo.CodigoHash, CreadoEn = nuevo.CreadoEn, ExpiraEn = nuevo.ExpiraEn,
            });
            return Task.CompletedTask;
        }

        public Task<CodigoGuardado?> ObtenerVigenteAsync(PropietarioDeCodigo propietario, string canal, string proposito, CancellationToken cancelacion)
        {
            var codigo = Codigos
                .Where(c => c.Propietario == propietario && c.Canal == canal && c.Proposito == proposito && c.UsadoEn is null)
                .OrderByDescending(c => c.CreadoEn)
                .FirstOrDefault();
            return Task.FromResult(codigo is null ? null : new CodigoGuardado(codigo.Id, codigo.CodigoHash, codigo.Intentos, codigo.ExpiraEn));
        }

        public Task<bool> CoincideElDestinoAsync(
            PropietarioDeCodigo propietario, string canal, string proposito, string destino, CancellationToken cancelacion)
            => Task.FromResult(Codigos
                .Where(c => c.Propietario == propietario && c.Canal == canal && c.Proposito == proposito && c.UsadoEn is null)
                .OrderByDescending(c => c.CreadoEn)
                .Select(c => c.Destino)
                .FirstOrDefault() == destino);

        public Task<int> RegistrarIntentoFallidoAsync(Guid id, CancellationToken cancelacion)
        {
            var codigo = Codigos.Single(c => c.Id == id);
            return Task.FromResult(++codigo.Intentos);
        }

        public Task<bool> MarcarUsadoAsync(Guid id, DateTimeOffset ahora, CancellationToken cancelacion)
        {
            var codigo = Codigos.Single(c => c.Id == id);
            if (codigo.UsadoEn is not null)
            {
                return Task.FromResult(false);
            }

            codigo.UsadoEn = ahora;
            return Task.FromResult(true);
        }
    }
}

using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Tests.Compartido;

public class IdentificadoresTests
{
    private sealed class RelojDePrueba(DateTimeOffset ahora) : IReloj
    {
        public DateTimeOffset AhoraUtc { get; set; } = ahora;
    }

    private static readonly DateTimeOffset Inicio = new(2026, 12, 1, 12, 0, 0, 123, TimeSpan.Zero);

    [Fact]
    public void Un_identificador_nuevo_es_uuid_v7()
    {
        var identificador = Identificadores.Nuevo(new RelojDePrueba(Inicio));

        Assert.True(Identificadores.EsUuidV7(identificador));
    }

    [Fact]
    public void El_identificador_lleva_la_hora_del_reloj_en_milisegundos()
    {
        var identificador = Identificadores.Nuevo(new RelojDePrueba(Inicio));

        Assert.Equal(Inicio, Identificadores.InstanteDe(identificador));
    }

    [Fact]
    public void Los_identificadores_ordenan_por_creacion()
    {
        var reloj = new RelojDePrueba(Inicio);
        var primero = Identificadores.Nuevo(reloj);
        reloj.AhoraUtc = Inicio.AddSeconds(5);
        var segundo = Identificadores.Nuevo(reloj);

        Assert.True(Comparar(primero, segundo) < 0);
    }

    [Fact]
    public void Dos_identificadores_del_mismo_instante_son_distintos()
    {
        var reloj = new RelojDePrueba(Inicio);

        var identificadores = Enumerable.Range(0, 1000).Select(_ => Identificadores.Nuevo(reloj)).ToHashSet();

        Assert.Equal(1000, identificadores.Count);
    }

    [Fact]
    public void Un_guid_aleatorio_no_es_uuid_v7()
    {
        Assert.False(Identificadores.EsUuidV7(Guid.NewGuid()));
        Assert.False(Identificadores.EsUuidV7(Guid.Empty));
    }

    [Fact]
    public void Pedir_el_instante_de_un_guid_que_no_es_v7_lanza_excepcion()
    {
        Assert.Throws<ArgumentException>(() => Identificadores.InstanteDe(Guid.NewGuid()));
    }

    [Fact]
    public void El_reloj_es_obligatorio()
    {
        Assert.Throws<ArgumentNullException>(() => Identificadores.Nuevo(null!));
    }

    // Orden de bytes del RFC 9562 (el mismo con el que PostgreSQL ordena los uuid).
    private static int Comparar(Guid a, Guid b)
    {
        Span<byte> x = stackalloc byte[16];
        Span<byte> y = stackalloc byte[16];
        a.TryWriteBytes(x, bigEndian: true, out _);
        b.TryWriteBytes(y, bigEndian: true, out _);
        return x.SequenceCompareTo(y);
    }
}

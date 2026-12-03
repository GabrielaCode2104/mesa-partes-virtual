namespace MesaPartes.Domain.Plazos;

/// <summary>
/// Feriados nacionales del Perú (enmienda 9, FR-275, R-223): los mismos para todas las instituciones, sin datos externos. Fechas
/// fijas más el Jueves y el Viernes Santo, que dependen del domingo de Pascua. Los días no laborables que decreta el Gobierno no
/// son feriados: cada institución los registra como días inhábiles (FR-031 del módulo 1). Si cambia la ley, se cambia esta lista
/// con su prueba y el recálculo de FR-276 corrige los plazos abiertos.
/// </summary>
public static class FeriadosNacionales
{
    /// <summary>Mes y día de los feriados de fecha fija.</summary>
    private static readonly (int Mes, int Dia)[] FechasFijas =
    [
        (1, 1),   // Año Nuevo
        (5, 1),   // Día del Trabajo
        (6, 7),   // Batalla de Arica y Día de la Bandera
        (6, 29),  // San Pedro y San Pablo
        (7, 23),  // Día de la Fuerza Aérea del Perú
        (7, 28),  // Fiestas Patrias
        (7, 29),  // Fiestas Patrias
        (8, 6),   // Batalla de Junín
        (8, 30),  // Santa Rosa de Lima
        (10, 8),  // Combate de Angamos
        (11, 1),  // Todos los Santos
        (12, 8),  // Inmaculada Concepción
        (12, 9),  // Batalla de Ayacucho
        (12, 25), // Navidad
    ];

    /// <summary>Los feriados nacionales de un año, en orden de fecha.</summary>
    public static IReadOnlyList<DateOnly> DelAnio(int anio)
    {
        var pascua = DomingoDePascua(anio);
        return [.. FechasFijas.Select(f => new DateOnly(anio, f.Mes, f.Dia))
            .Append(pascua.AddDays(-3)) // Jueves Santo
            .Append(pascua.AddDays(-2)) // Viernes Santo
            .Order()];
    }

    /// <summary>Verdadero si la fecha es feriado nacional.</summary>
    public static bool EsFeriado(DateOnly fecha)
        => FechasFijas.Contains((fecha.Month, fecha.Day)) || EsSemanaSanta(fecha);

    private static bool EsSemanaSanta(DateOnly fecha)
    {
        var pascua = DomingoDePascua(fecha.Year);
        return fecha == pascua.AddDays(-3) || fecha == pascua.AddDays(-2);
    }

    /// <summary>Domingo de Pascua del calendario gregoriano (algoritmo anónimo de Meeus, Jones y Butcher).</summary>
    private static DateOnly DomingoDePascua(int anio)
    {
        var a = anio % 19;
        var b = anio / 100;
        var c = anio % 100;
        var d = b / 4;
        var e = b % 4;
        var f = (b + 8) / 25;
        var g = (b - f + 1) / 3;
        var h = ((19 * a) + b - d - g + 15) % 30;
        var i = c / 4;
        var k = c % 4;
        var l = (32 + (2 * e) + (2 * i) - h - k) % 7;
        var m = (a + (11 * h) + (22 * l)) / 451;
        var mes = (h + l - (7 * m) + 114) / 31;
        var dia = ((h + l - (7 * m) + 114) % 31) + 1;
        return new DateOnly(anio, mes, dia);
    }
}

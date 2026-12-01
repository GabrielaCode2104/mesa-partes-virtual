using FluentValidation;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tramites;

/// <summary>
/// Forma de la entrada de un trámite antes de llegar a los casos de uso (esquema <c>TramiteEntrada</c>, RNF-16): el filtro de
/// validación de la API responde 422 <c>validacion</c> con un error por campo (solo campo y código, nunca el valor), para que la
/// interfaz mueva el foco al primer campo con error. Las reglas de negocio (nombre único, áreas activas, horario) las aplican los
/// casos de uso y el dominio.
/// </summary>
public sealed class EntradaDeTramiteValidator : AbstractValidator<EntradaDeTramite>
{
    public EntradaDeTramiteValidator()
    {
        RuleFor(e => e.Nombre).Must(n => (n ?? string.Empty).Trim().Length is >= Tramite.NombreMinimo and <= Tramite.NombreMaximo)
            .WithErrorCode("longitud_invalida");
        RuleFor(e => e.Descripcion).Must(d => (d ?? string.Empty).Trim().Length is > 0 and <= Tramite.DescripcionMaxima)
            .WithErrorCode("longitud_invalida");
        RuleFor(e => e.Costo).Matches(@"^[0-9]+\.[0-9]{2}$").WithErrorCode("formato_invalido");
        RuleFor(e => e.PlazoDiasHabiles).GreaterThan(0).WithErrorCode("valor_invalido");
        RuleFor(e => e.AreaId).NotEqual(Guid.Empty).WithErrorCode("requerido");
        RuleFor(e => e.Requisitos).NotEmpty().WithErrorCode("sin_requisitos");
        RuleForEach(e => e.Requisitos).ChildRules(r =>
        {
            r.RuleFor(x => x.Texto).Must(t => (t ?? string.Empty).Trim().Length is > 0 and <= Tramite.RequisitoMaximo).WithErrorCode("longitud_invalida");
            r.RuleFor(x => x.Modalidad).Must(ModalidadDeRequisito.EsValida).WithErrorCode("valor_invalido");
            r.RuleFor(x => x.Condicion).Must(CondicionDeRequisito.EsValida).WithErrorCode("valor_invalido");
            r.RuleFor(x => x.NombreDocumento)
                .Must(n => (n ?? string.Empty).Trim().Length is > 0 and <= Tramite.NombreDeDocumentoMaximo)
                .When(x => x.Modalidad == ModalidadDeRequisito.Adjuntar)
                .WithErrorCode("longitud_invalida");
        });
        RuleFor(e => e.Ruta).NotEmpty().WithErrorCode("sin_ruta");
        RuleForEach(e => e.Ruta).ChildRules(p =>
        {
            p.RuleFor(x => x.AreaId).NotEqual(Guid.Empty).WithErrorCode("requerido");
            p.RuleFor(x => x.Accion).Must(AccionDePaso.EsValida).WithErrorCode("valor_invalido");
        });
    }
}

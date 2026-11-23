namespace MesaPartes.Domain.Compartido;

/// <summary>
/// Marca las entidades de plataforma sin institución (T065, P026): solo existen en el contexto de plataforma. El contexto de
/// datos les aplica un filtro que falla cerrado fuera de él y la base de datos, una política RLS equivalente.
/// </summary>
public interface IDePlataforma;

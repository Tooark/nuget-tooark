namespace Tooark.Entities.Interfaces;

/// <summary>
/// Interface das entidades que têm versão.
/// </summary>
/// <remarks>
/// <para>
/// Implementada por <see cref="VersionedEntity"/> e por <see cref="AuditableEntity"/>, que herdam de
/// <see cref="DetailedEntity"/> lado a lado: a interface reconhece a versão sem testar cada classe.
/// </para>
/// <para>
/// O <c>Tooark.Entities.EntityFrameworkCore</c> marca a versão como token de concorrência nas entidades que a
/// implementam. Nas duas classes do Tooark, quem incrementa a versão é o <c>SetUpdatedBy</c>; numa entidade da
/// aplicação que implementa a interface por conta própria, a propriedade precisa ser pública e mapeada, e a aplicação
/// incrementa a versão a cada alteração, ou o token nunca detecta o conflito.
/// </para>
/// </remarks>
public interface IVersioned
{
  /// <summary>
  /// Versão da entidade.
  /// </summary>
  /// <value>A versão atual. Nas classes do Tooark, começa em 1.</value>
  long Version { get; }
}

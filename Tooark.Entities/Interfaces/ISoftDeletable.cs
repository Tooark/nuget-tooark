namespace Tooark.Entities.Interfaces;

/// <summary>
/// Interface das entidades que suportam exclusão lógica.
/// </summary>
/// <remarks>
/// <para>
/// Implementada por <see cref="SoftDeletableEntity"/> e por <see cref="AuditableEntity"/>, que herdam de
/// <see cref="DetailedEntity"/> lado a lado: a interface reconhece a exclusão lógica sem testar cada classe.
/// </para>
/// <para>
/// O <c>Tooark.Entities.EntityFrameworkCore</c> aplica o filtro de excluídos às entidades que a implementam e converte o
/// <c>Remove()</c> em exclusão lógica. Nas duas classes do Tooark, a conversão chama o <c>SetDeleted</c> e registra o
/// autor; numa entidade da aplicação que implementa a interface por conta própria, a propriedade precisa ser pública
/// e mapeada, e a conversão só grava <c>Deleted = true</c>, sem autor.
/// </para>
/// <para>
/// Sem o <c>Deleted</c> mapeado como <see cref="bool"/>, como numa implementação explícita, com <c>[NotMapped]</c> ou
/// com um getter calculado, as convenções falham na montagem do modelo e o interceptor recusa a remoção, em vez de
/// apagar a linha sem aviso.
/// </para>
/// </remarks>
public interface ISoftDeletable
{
  /// <summary>
  /// Indica se a entidade foi excluída logicamente.
  /// </summary>
  /// <value><c>true</c> quando a entidade foi excluída logicamente.</value>
  bool Deleted { get; }
}

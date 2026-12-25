using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Tooark.Entities.EntityFrameworkCore.Interceptors;

/// <summary>
/// Separa, entre as linhas já excluídas que chegaram marcadas para remoção, a que o Entity Framework arrastou da que a
/// aplicação removeu.
/// </summary>
/// <remarks>
/// O estado da entrada é o mesmo nos dois casos, e só a relação com o principal os separa. Os principais são lidos uma
/// vez, porque um expurgo pode ter milhares de linhas.
/// </remarks>
/// <param name="tracked">Todas as entradas do contexto.</param>
/// <param name="removed">As entidades que já estavam marcadas para remoção antes da detecção de alterações da gravação.</param>
/// <param name="isSoftDeletable">A função que diz se a remoção da entidade é convertida em exclusão lógica.</param>
/// <param name="isAlreadyDeleted">A função que diz se a linha já está excluída logicamente no banco.</param>
internal sealed class DraggedEntryFinder(
  IEnumerable<EntityEntry> tracked,
  IReadOnlySet<object> removed,
  Func<EntityEntry, bool> isSoftDeletable,
  Func<EntityEntry, bool> isAlreadyDeleted
)
{
  /// <summary>
  /// Entradas do contexto cujo tipo é principal de alguma relação.
  /// </summary>
  private readonly List<EntityEntry> _principals = [.. tracked.Where(entry => entry.Metadata.GetReferencingForeignKeys().Any())];

  /// <summary>
  /// Principais de cada relação, pela chave.
  /// </summary>
  private readonly Dictionary<IForeignKey, Dictionary<object?[], EntityEntry>> _principalsByKey = [];

  /// <summary>
  /// Verifica se a remoção de uma linha já excluída veio do principal dela, e não de um <c>Remove()</c> da aplicação.
  /// </summary>
  /// <param name="entry">A entrada marcada para remoção.</param>
  /// <returns>
  /// <c>true</c> quando, em uma relação com cascata, o principal também está sendo removido e continua no banco, ou
  /// quando a detecção de alterações da gravação encontrou a entidade desligada dele.
  /// </returns>
  public bool IsDragged(EntityEntry entry) => IsDragged(entry, []);

  /// <summary>
  /// Verifica a entrada, subindo pelos principais que também já estavam excluídos.
  /// </summary>
  /// <param name="entry">A entrada marcada para remoção.</param>
  /// <param name="visited">As entidades já conferidas, para o caso de uma relação em ciclo.</param>
  /// <returns><c>true</c> quando a entrada foi arrastada.</returns>
  private bool IsDragged(EntityEntry entry, HashSet<object> visited)
  {
    if (!visited.Add(entry.Entity))
    {
      return false;
    }

    foreach (var foreignKey in entry.Metadata.GetForeignKeys())
    {
      if (foreignKey.IsOwnership
        || foreignKey.DeleteBehavior is not (DeleteBehavior.Cascade or DeleteBehavior.ClientCascade)
        || FindPrincipal(entry, foreignKey) is not { } principal)
      {
        continue;
      }

      // O principal apagado de verdade leva os dependentes; o que só é marcado como excluído, ou que também foi
      // arrastado, continua no banco. A navegação desfeita só conta para quem a detecção da gravação marcou: o principal
      // lido depois do Remove() também não recebe o dependente na coleção, e aquela remoção a aplicação pediu
      var dragged = principal.State == EntityState.Deleted
        ? isSoftDeletable(principal) && (!isAlreadyDeleted(principal) || IsDragged(principal, visited))
        : !removed.Contains(entry.Entity) && IsSevered(entry, principal, foreignKey);

      if (dragged)
      {
        return true;
      }
    }

    return false;
  }

  /// <summary>
  /// Busca o principal de uma relação entre as entradas do contexto.
  /// </summary>
  /// <param name="entry">A entrada do dependente.</param>
  /// <param name="foreignKey">A chave estrangeira da relação.</param>
  /// <returns>A entrada do principal, ou <c>null</c> quando ele não está rastreado.</returns>
  private EntityEntry? FindPrincipal(EntityEntry entry, IForeignKey foreignKey)
  {
    if (!_principalsByKey.TryGetValue(foreignKey, out var principals))
    {
      principals = new(new KeyValuesComparer(foreignKey.PrincipalKey));

      foreach (var principal in _principals.Where(principal => foreignKey.PrincipalEntityType.IsAssignableFrom(principal.Metadata)))
      {
        principals.TryAdd(ReadValues(principal, foreignKey.PrincipalKey.Properties), principal);
      }

      _principalsByKey[foreignKey] = principals;
    }

    return principals.GetValueOrDefault(ReadValues(entry, foreignKey.Properties));
  }

  /// <summary>
  /// Verifica se a entidade foi desligada de um principal que continua rastreado.
  /// </summary>
  /// <remarks>
  /// Ao marcar o órfão para remoção, o Entity Framework mantém a chave estrangeira dele e só a navegação mostra o
  /// desligamento. A relação de um para um fica de fora: a chave estrangeira é única, e a parte antiga no banco impediria
  /// a gravação da que entra no lugar.
  /// A coleção é lida pelo acessor do modelo porque o <c>Collection()</c> da entrada refaz a detecção de todos os itens.
  /// </remarks>
  /// <param name="entry">A entrada do dependente.</param>
  /// <param name="principal">A entrada do principal.</param>
  /// <param name="foreignKey">A chave estrangeira da relação.</param>
  /// <returns><c>true</c> quando a navegação entre os dois foi desfeita.</returns>
  private static bool IsSevered(EntityEntry entry, EntityEntry principal, IForeignKey foreignKey) => foreignKey switch
  {
    { IsUnique: true } => false,
    { PrincipalToDependent: { } items } => items.GetCollectionAccessor() is { } accessor && !accessor.Contains(principal.Entity, entry.Entity),
    { DependentToPrincipal: { } parent } => entry.Reference(parent).CurrentValue is null,
    _ => false
  };

  /// <summary>
  /// Lê os valores atuais das propriedades de uma chave.
  /// </summary>
  /// <param name="entry">A entrada da entidade.</param>
  /// <param name="properties">As propriedades da chave.</param>
  /// <returns>Os valores, na ordem das propriedades.</returns>
  private static object?[] ReadValues(EntityEntry entry, IReadOnlyList<IProperty> properties) =>
    [.. properties.Select(property => entry.Property(property).CurrentValue)];

  /// <summary>
  /// Compara os valores de uma chave com o comparador que o modelo dá a cada propriedade.
  /// </summary>
  /// <param name="key">A chave do principal.</param>
  private sealed class KeyValuesComparer(IKey key) : IEqualityComparer<object?[]>
  {
    /// <inheritdoc/>
    public bool Equals(object?[]? x, object?[]? y)
    {
      for (var index = 0; index < key.Properties.Count; index++)
      {
        if (!key.Properties[index].GetKeyValueComparer().Equals(x![index], y![index]))
        {
          return false;
        }
      }

      return true;
    }

    /// <inheritdoc/>
    public int GetHashCode(object?[] values)
    {
      var hash = new HashCode();

      for (var index = 0; index < key.Properties.Count; index++)
      {
        hash.Add(values[index] is { } value ? key.Properties[index].GetKeyValueComparer().GetHashCode(value) : 0);
      }

      return hash.ToHashCode();
    }
  }
}

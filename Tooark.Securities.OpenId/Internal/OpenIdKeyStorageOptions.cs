namespace Tooark.Securities.OpenId.Internal;

/// <summary>
/// Opções internas da conferência do armazenamento de chaves do login interativo, acumuladas por provedor.
/// </summary>
/// <remarks>
/// Cada registro interativo acrescenta o próprio valor de <c>RequirePersistentKeyStorage</c>: a trava vale quando
/// algum provedor informa <c>true</c>, e o aviso sai só quando nenhum informa valor. O tipo é do próprio pacote, e
/// não o da trava do <c>Tooark.Securities</c>, porque um tipo interno compilado em dois assemblies vira dois tipos
/// diferentes no contêiner de DI.
/// </remarks>
internal sealed class OpenIdKeyStorageOptions
{
  /// <summary>
  /// Provedores que informaram <c>true</c>, na ordem do registro.
  /// </summary>
  public List<string> RequiredBy { get; } = [];

  /// <summary>
  /// Provedores registrados em contêiner sem valor informado, na ordem do registro.
  /// </summary>
  public List<string> WarnBy { get; } = [];

  /// <summary>
  /// Indica se algum provedor informou <c>true</c> ou <c>false</c>, o que cala o aviso.
  /// </summary>
  public bool Informed { get; set; }
}

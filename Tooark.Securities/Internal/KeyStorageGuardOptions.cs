using Tooark.Securities.Options;

namespace Tooark.Securities.Internal;

/// <summary>
/// Opções internas da trava do armazenamento de chaves.
/// </summary>
internal sealed class KeyStorageGuardOptions
{
  /// <summary>
  /// Valor informado pela aplicação em <see cref="KeyRingOptions.RequirePersistentKeyStorage"/>; nulo quando
  /// nenhuma chamada informou.
  /// </summary>
  public bool? Required { get; set; }

  /// <summary>
  /// Indica se a trava vale pelo padrão de contêiner, na falta de um valor informado.
  /// </summary>
  public bool RequiredByDefault { get; set; }

  /// <summary>
  /// Indica se o armazenamento de chaves é obrigatório: o valor informado vence o padrão.
  /// </summary>
  public bool IsRequired => Required ?? RequiredByDefault;
}

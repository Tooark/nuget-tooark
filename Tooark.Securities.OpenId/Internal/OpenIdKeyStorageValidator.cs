using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.OpenId.Options;

namespace Tooark.Securities.OpenId.Internal;

/// <summary>
/// Conferência do armazenamento de chaves do Data Protection para o login interativo: falha no startup quando um
/// provedor o exige, e avisa uma vez quando roda em contêiner sem ele.
/// </summary>
/// <remarks>
/// A conferência é a mesma da trava do <c>Tooark.Securities</c>: <see cref="KeyManagementOptions.XmlRepository"/>
/// nulo significa que não há repositório configurado, e o ASP.NET Core cai no perfil do usuário ou na memória. O
/// aviso usa a categoria <see cref="OpenIdOptions"/> (<c>Tooark.Securities.OpenId.Options.OpenIdOptions</c>), que é
/// pública, para a aplicação poder filtrar o log sem depender de um tipo interno.
/// </remarks>
/// <param name="storage">Valores informados pelos provedores interativos.</param>
/// <param name="logger">Logger do aviso. Opcional: sem logging configurado, usa um logger nulo.</param>
internal sealed class OpenIdKeyStorageValidator(
  IOptions<OpenIdKeyStorageOptions> storage,
  ILogger<OpenIdOptions>? logger = null
) : IValidateOptions<KeyManagementOptions>
{
  /// <summary>
  /// Logger do aviso.
  /// </summary>
  private readonly ILogger _logger = logger ?? NullLogger<OpenIdOptions>.Instance;

  /// <summary>
  /// Indica se o aviso já saiu (0 ou 1), para sair uma vez só por provedor de serviços.
  /// </summary>
  private int _warned;

  /// <summary>
  /// Confere se há um repositório de chaves configurado.
  /// </summary>
  /// <param name="name">Nome das opções.</param>
  /// <param name="options">Opções de gerenciamento de chaves já configuradas.</param>
  /// <returns>Sucesso: a falta do repositório lança, ou só avisa.</returns>
  /// <exception cref="InternalServerErrorException">Quando um provedor exige o armazenamento e não há repositório.</exception>
  public ValidateOptionsResult Validate(string? name, KeyManagementOptions options)
  {
    // Com repositório, as chaves sobrevivem à instância (o pacote não confere se ele é compartilhado)
    if (options.XmlRepository is not null)
    {
      return ValidateOptionsResult.Success;
    }

    var value = storage.Value;

    // Algum provedor exige: lança a exceção com a mensagem em chave, como as demais validações do pacote
    if (value.RequiredBy.Count > 0)
    {
      throw new InternalServerErrorException($"Options.OpenId.KeyStorageNotConfigured;{value.RequiredBy[0]}");
    }

    // Sem valor informado por nenhum provedor, em contêiner: avisa uma vez, com a saída. Os nomes dos provedores
    // vêm da configuração da aplicação e não são sensíveis
    if (!value.Informed && value.WarnBy.Count > 0 && Interlocked.Exchange(ref _warned, 1) == 0)
    {
      _logger.LogWarning(
        "Interactive OpenID Connect sign-in ({Schemes}) runs in a container without a persistent Data Protection " +
        "key storage: the keys that protect the sign-in state and the session cookie are lost when the instance " +
        "is recreated and are not shared between replicas. Call AddTooarkDataProtection with a shared KeysPath or " +
        "the key callbacks, or persist the keys with a PersistKeysTo* method; to accept the risk, set " +
        "RequirePersistentKeyStorage to false in the provider section. Version 6 is planned to refuse to start in " +
        "this case.",
        string.Join(", ", value.WarnBy));
    }

    return ValidateOptionsResult.Success;
  }
}

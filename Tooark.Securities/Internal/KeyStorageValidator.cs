using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;

namespace Tooark.Securities.Internal;

/// <summary>
/// Validação que barra o Data Protection sem armazenamento de chaves quando a trava está ligada.
/// </summary>
/// <param name="guard">Opções da trava.</param>
internal sealed class KeyStorageValidator(IOptions<KeyStorageGuardOptions> guard) : IValidateOptions<KeyManagementOptions>
{
  /// <summary>
  /// Confere se há um repositório de chaves configurado.
  /// </summary>
  /// <param name="name">Nome das opções.</param>
  /// <param name="options">Opções de gerenciamento de chaves já configuradas.</param>
  /// <returns>Sucesso quando a trava está desligada ou há repositório.</returns>
  /// <exception cref="InternalServerErrorException">Quando a trava está ligada e não há repositório.</exception>
  public ValidateOptionsResult Validate(string? name, KeyManagementOptions options)
  {
    // Sem repositório, o ASP.NET Core cai no perfil do usuário ou na memória, e em contêiner as chaves morrem com a
    // instância. Lança a exceção das demais validações do key ring, com a mensagem em chave, em vez de devolver falha.
    if (guard.Value.IsRequired && options.XmlRepository is null)
    {
      throw new InternalServerErrorException("Options.DataProtection.KeyStorageNotConfigured");
    }

    return ValidateOptionsResult.Success;
  }
}

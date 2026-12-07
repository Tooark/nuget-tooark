using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Options;

namespace Tooark.Securities.Internal;

/// <summary>
/// Validação das chaves da criptografia com os valores finais, no início da aplicação.
/// </summary>
/// <remarks>
/// Roda sobre as opções que o serviço registrado recebe: a seção, as ações do registro e qualquer
/// <c>services.Configure&lt;CryptographyOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Confere as chaves do
/// modo decidido no registro (chave única ou <see cref="CryptographyOptions.Keys"/>), que é o do serviço registrado.
/// Com o <c>ValidateOnStart</c>, o host não sobe com uma chave ausente ou inválida; sem host, a falha chega na
/// primeira injeção do serviço.
/// </remarks>
/// <param name="marker">O registro feito por <c>AddTooarkCryptography</c>, com o modo.</param>
internal sealed class CryptographyOptionsValidator(CryptographyRegistrationMarker marker) : IValidateOptions<CryptographyOptions>
{
  /// <summary>
  /// Confere as chaves do modo registrado.
  /// </summary>
  /// <param name="name">Nome das opções.</param>
  /// <param name="options">Opções da criptografia já configuradas.</param>
  /// <returns>Sucesso quando as chaves são válidas; as opções nomeadas, que o pacote não usa, ficam de fora.</returns>
  /// <exception cref="InternalServerErrorException">Quando as chaves são inválidas.</exception>
  public ValidateOptionsResult Validate(string? name, CryptographyOptions options)
  {
    if (name != Microsoft.Extensions.Options.Options.DefaultName)
    {
      return ValidateOptionsResult.Skip;
    }

    // Lança a exceção das demais validações do pacote, com a mensagem em chave, em vez de devolver falha
    if (marker.Keyed)
    {
      KeyedCryptographyService.ValidateOptions(options);

      // A chave legada é opcional, mas, quando informada, precisa ser uma chave AES-256
      if (!string.IsNullOrWhiteSpace(options.SecretBase64))
      {
        CryptographyService.ReadKey(options);
      }
    }
    else
    {
      CryptographyService.ReadKey(options);
    }

    return ValidateOptionsResult.Success;
  }
}

using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Options;

namespace Tooark.Securities.Internal;

/// <summary>
/// Validação das chaves da criptografia com os valores finais, no início da aplicação.
/// </summary>
/// <remarks>
/// <para>
/// Roda sobre as opções que o serviço registrado recebe: a seção, as ações do registro e qualquer
/// <c>services.Configure&lt;CryptographyOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Confere as chaves do
/// modo decidido no registro (chave única ou <see cref="CryptographyOptions.Keys"/>), que é o do serviço registrado.
/// No modo de chave única, <see cref="CryptographyOptions.Keys"/> preenchido só nas opções finais falha com
/// <c>Options.Cryptography.RegistrationOnly;Keys</c>, em vez de ser ignorado. Com o <c>ValidateOnStart</c>, o host não
/// sobe com uma chave ausente ou inválida; sem host, a falha chega na primeira injeção do serviço.
/// </para>
/// <para>
/// Roda só até a primeira conferência que passa, em cada container: o <c>IOptions</c> e o <c>IOptionsMonitor</c> montam
/// cada um a sua instância, e uma recarga da configuração monta outra no monitor, que o <c>ValidateOnStart</c> mantém
/// vivo. Nenhum código do pacote lê o <c>IOptionsMonitor</c> destas opções: os serviços leem o <c>IOptions</c> uma vez,
/// na criação, e conferem as chaves de novo ali. Conferir a recarga lançaria a exceção dentro do aviso de mudança da
/// configuração, por um valor que não chega ao serviço.
/// </para>
/// </remarks>
/// <param name="marker">O registro feito por <c>AddTooarkCryptography</c>, com o modo.</param>
internal sealed class CryptographyOptionsValidator(CryptographyRegistrationMarker marker) : IValidateOptions<CryptographyOptions>
{
  /// <summary>
  /// Um quando uma conferência já passou neste container.
  /// </summary>
  private int _passed;

  /// <summary>
  /// Confere as chaves do modo registrado.
  /// </summary>
  /// <param name="name">Nome das opções.</param>
  /// <param name="options">Opções da criptografia já configuradas.</param>
  /// <returns>
  /// Sucesso quando as chaves são válidas ou quando uma conferência já passou; as opções nomeadas, que o pacote não usa,
  /// ficam de fora.
  /// </returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando as chaves são inválidas, ou quando <see cref="CryptographyOptions.Keys"/> chega só por um <c>Configure</c>
  /// à parte no modo de chave única (<c>Options.Cryptography.RegistrationOnly;Keys</c>).
  /// </exception>
  public ValidateOptionsResult Validate(string? name, CryptographyOptions options)
  {
    if (name != Microsoft.Extensions.Options.Options.DefaultName)
    {
      return ValidateOptionsResult.Skip;
    }

    if (Volatile.Read(ref _passed) == 1)
    {
      return ValidateOptionsResult.Success;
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
      // As chaves identificadas escolhem o serviço no registro: informadas só num Configure à parte, o serviço de chave
      // única seguiria sem rotação, e a aplicação, achando que tem
      if (options.Keys.Count > 0)
      {
        throw new InternalServerErrorException($"Options.Cryptography.RegistrationOnly;{nameof(CryptographyOptions.Keys)}");
      }

      CryptographyService.ReadKey(options);
    }

    Volatile.Write(ref _passed, 1);

    return ValidateOptionsResult.Success;
  }
}

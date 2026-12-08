using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Options;

namespace Tooark.Securities.Internal;

/// <summary>
/// Validação das opções do JWT com os valores finais, no início da aplicação.
/// </summary>
/// <remarks>
/// <para>
/// Roda sobre as opções que o <see cref="JwtTokenService"/> recebe: a seção, as ações do registro e qualquer
/// <c>services.Configure&lt;JwtOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Com o <c>ValidateOnStart</c>, o
/// host não sobe com uma chave ausente ou inválida; sem host, a falha chega na primeira injeção do serviço.
/// </para>
/// <para>
/// Roda só até a primeira conferência que passa, em cada container: o <c>IOptions</c> e o <c>IOptionsMonitor</c> montam
/// cada um a sua instância, e uma recarga da configuração monta outra no monitor, que o <c>ValidateOnStart</c> mantém
/// vivo. Nenhum código do pacote lê o <c>IOptionsMonitor</c> destas opções: os serviços leem o <c>IOptions</c> uma vez,
/// na criação, e conferem as chaves de novo ali. Conferir a recarga lançaria a exceção dentro do aviso de mudança da
/// configuração, por um valor que não chega ao serviço.
/// </para>
/// </remarks>
internal sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
  /// <summary>
  /// Um quando uma conferência já passou neste container.
  /// </summary>
  private int _passed;

  /// <summary>
  /// Confere as chaves e as opções de emissão, como o <see cref="JwtTokenService"/> as carrega.
  /// </summary>
  /// <param name="name">Nome das opções.</param>
  /// <param name="options">Opções do JWT já configuradas.</param>
  /// <returns>
  /// Sucesso quando as opções são válidas ou quando uma conferência já passou; as opções nomeadas, que o pacote não usa,
  /// ficam de fora.
  /// </returns>
  /// <exception cref="InternalServerErrorException">Quando as opções do JWT ou as chaves são inválidas.</exception>
  public ValidateOptionsResult Validate(string? name, JwtOptions options)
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
    JwtTokenService.LoadKeys(options);

    Volatile.Write(ref _passed, 1);

    return ValidateOptionsResult.Success;
  }
}

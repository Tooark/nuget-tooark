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
/// Roda uma vez por container: o valor conferido fica congelado (<c>OptionsOnStart.Freeze</c>), e a recarga da
/// configuração não chega ao serviço nem monta as opções de novo.
/// </para>
/// </remarks>
internal sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
  /// <summary>
  /// Confere as chaves e as opções de emissão, como o <see cref="JwtTokenService"/> as carrega.
  /// </summary>
  /// <param name="name">Nome das opções.</param>
  /// <param name="options">Opções do JWT já configuradas.</param>
  /// <returns>Sucesso quando as opções são válidas; as opções nomeadas, que o pacote não usa, ficam de fora.</returns>
  /// <exception cref="InternalServerErrorException">Quando as opções do JWT ou as chaves são inválidas.</exception>
  public ValidateOptionsResult Validate(string? name, JwtOptions options)
  {
    if (name != Microsoft.Extensions.Options.Options.DefaultName)
    {
      return ValidateOptionsResult.Skip;
    }

    // Lança a exceção das demais validações do pacote, com a mensagem em chave, em vez de devolver falha
    JwtTokenService.LoadKeys(options);

    return ValidateOptionsResult.Success;
  }
}

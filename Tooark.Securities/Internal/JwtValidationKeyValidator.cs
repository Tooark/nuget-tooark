using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Options;

namespace Tooark.Securities.Internal;

/// <summary>
/// Validação da chave de validação do esquema <c>Bearer</c> com os valores finais, no início da aplicação.
/// </summary>
/// <remarks>
/// <para>
/// Roda sobre as opções que o esquema recebe: a seção, as ações dos registros e qualquer
/// <c>services.Configure&lt;JwtOptions&gt;</c> ou <c>PostConfigure</c> da aplicação. Confere só o que o esquema usa, a
/// chave que valida o token: a validade e as claims são do <see cref="JwtTokenService"/>. Com o <c>ValidateOnStart</c>,
/// o host não sobe sem uma chave de validação válida.
/// </para>
/// <para>
/// Roda uma vez por container: o valor conferido fica congelado (<c>OptionsOnStart.Freeze</c>), e a recarga da
/// configuração não chega ao esquema nem monta as opções de novo.
/// </para>
/// </remarks>
internal sealed class JwtValidationKeyValidator : IValidateOptions<JwtOptions>
{
  /// <summary>
  /// Carrega as chaves e confere que há uma chave de validação.
  /// </summary>
  /// <param name="name">Nome das opções.</param>
  /// <param name="options">Opções do JWT já configuradas.</param>
  /// <returns>
  /// Sucesso quando há uma chave de validação; as opções nomeadas, que o pacote não usa, ficam de fora.
  /// </returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando as chaves são inválidas, com as mensagens de <see cref="JwtSigningKeys.Load"/>, ou quando não há chave de
  /// validação (<c>Options.Jwt.KeyNotConfigured;PublicKey</c>).
  /// </exception>
  public ValidateOptionsResult Validate(string? name, JwtOptions options)
  {
    if (name != Microsoft.Extensions.Options.Options.DefaultName)
    {
      return ValidateOptionsResult.Skip;
    }

    // Sem chave de validação não há como aceitar token nenhum
    if (!JwtSigningKeys.Load(options).CanValidate)
    {
      throw new InternalServerErrorException("Options.Jwt.KeyNotConfigured;PublicKey");
    }

    return ValidateOptionsResult.Success;
  }
}

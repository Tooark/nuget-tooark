using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;

namespace Tooark.Securities.OpenId.Internal;

/// <summary>
/// Confere, no início da aplicação, o segredo do handler interativo de um preset que o exige.
/// </summary>
/// <remarks>
/// A conferência é feita nas opções finais do handler, e não nas do registro: o segredo pode vir da seção, da ação do
/// registro ou de um <c>services.PostConfigure&lt;OpenIdConnectOptions&gt;</c> com o nome do provedor, como o de um
/// valor lido de um cofre. Sem host, a falta aparece quando as opções do handler são montadas, no primeiro login.
/// </remarks>
/// <param name="scheme">O nome do provedor, que é o esquema do handler.</param>
internal sealed class OpenIdClientSecretValidator(string scheme) : IValidateOptions<OpenIdConnectOptions>
{
  /// <summary>
  /// Nome do esquema conferido.
  /// </summary>
  internal string Scheme => scheme;

  /// <summary>
  /// Lança <c>Options.OpenId.ClientSecretNotConfigured</c> quando o handler do esquema fica sem segredo.
  /// </summary>
  /// <param name="name">Nome das opções do handler; os outros esquemas ficam de fora.</param>
  /// <param name="options">As opções finais do handler.</param>
  /// <returns>Sucesso, quando o segredo está informado.</returns>
  public ValidateOptionsResult Validate(string? name, OpenIdConnectOptions options)
  {
    if (!string.Equals(name, scheme, StringComparison.Ordinal))
    {
      return ValidateOptionsResult.Skip;
    }

    if (string.IsNullOrWhiteSpace(options.ClientSecret))
    {
      throw new InternalServerErrorException("Options.OpenId.ClientSecretNotConfigured");
    }

    return ValidateOptionsResult.Success;
  }
}

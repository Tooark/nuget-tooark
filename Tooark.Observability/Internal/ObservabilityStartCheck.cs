using Microsoft.Extensions.Options;
using Tooark.Observability.Injections;
using Tooark.Observability.Options;

namespace Tooark.Observability.Internal;

/// <summary>
/// Conferência das opções finais do Observability no início da aplicação.
/// </summary>
/// <remarks>
/// <para>
/// As opções finais somam a seção, a <c>Action</c> do registro e qualquer <c>services.Configure</c> ou
/// <c>PostConfigure</c> da aplicação. A conferência recusa uma opção decidida no registro que mudou à parte
/// (<c>Options.Observability.RegistrationOnly;{opção}</c>) e um endpoint ou cabeçalho OTLP inválido num sinal que
/// exporta por OTLP.
/// </para>
/// <para>
/// Roda uma vez por container: o valor conferido fica congelado (<c>OptionsOnStart.Freeze</c>), e a recarga da seção
/// não chega aos provedores do OpenTelemetry nem monta as opções de novo.
/// </para>
/// </remarks>
/// <param name="registered">As opções do registro, com a identidade e os nomes já resolvidos.</param>
/// <param name="identity">A identidade do serviço resolvida no registro.</param>
internal sealed class ObservabilityStartCheck(ObservabilityOptions registered, ServiceIdentity identity)
  : IValidateOptions<ObservabilityOptions>
{
  /// <summary>
  /// Confere as opções finais sem nome.
  /// </summary>
  /// <param name="name">Nome das opções.</param>
  /// <param name="options">Opções já configuradas.</param>
  /// <returns>Sucesso quando as opções são válidas; as de outros nomes ficam de fora.</returns>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">
  /// Quando uma opção decidida no registro mudou à parte, ou quando o endpoint ou os cabeçalhos OTLP de um sinal
  /// são inválidos.
  /// </exception>
  public ValidateOptionsResult Validate(string? name, ObservabilityOptions options)
  {
    if (!string.Equals(name, Microsoft.Extensions.Options.Options.DefaultName, StringComparison.Ordinal))
    {
      return ValidateOptionsResult.Skip;
    }

    TooarkDependencyInjection.CheckRegistrationOnly(registered, identity, options);
    TooarkDependencyInjection.CheckExporters(registered, options);

    return ValidateOptionsResult.Success;
  }
}

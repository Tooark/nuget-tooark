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
/// Roda só até a primeira conferência que passa, em cada container: o <c>IOptions</c> e o <c>IOptionsMonitor</c> montam
/// cada um a sua instância, e uma recarga da seção monta outra. Os provedores do OpenTelemetry já foram montados e não
/// leem a recarga; conferi-la lançaria a exceção dentro do aviso de mudança do monitor, por um valor que não vale.
/// </para>
/// <para>
/// É registrada por fábrica, e não como instância, para que cada container tenha a sua.
/// </para>
/// </remarks>
/// <param name="registered">As opções do registro, com a identidade e os nomes já resolvidos.</param>
/// <param name="identity">A identidade do serviço resolvida no registro.</param>
internal sealed class ObservabilityStartCheck(ObservabilityOptions registered, ServiceIdentity identity)
  : IValidateOptions<ObservabilityOptions>
{
  /// <summary>
  /// Um quando uma conferência já passou neste container.
  /// </summary>
  private int _passed;

  /// <summary>
  /// Confere as opções finais sem nome, até a primeira conferência que passa.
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

    if (Volatile.Read(ref _passed) == 1)
    {
      return ValidateOptionsResult.Success;
    }

    TooarkDependencyInjection.CheckRegistrationOnly(registered, identity, options);
    TooarkDependencyInjection.CheckExporters(registered, options);

    Volatile.Write(ref _passed, 1);

    return ValidateOptionsResult.Success;
  }
}

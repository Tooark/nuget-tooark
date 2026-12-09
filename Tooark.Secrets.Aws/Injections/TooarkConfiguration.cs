using Microsoft.Extensions.Configuration;
using Tooark.Exceptions;
using Tooark.Secrets.Aws.Internal;
using Tooark.Secrets.Aws.Options;
using Tooark.Secrets.Configuration;

namespace Tooark.Secrets.Aws.Injections;

/// <summary>
/// Classe para adicionar os segredos da AWS à configuração da aplicação.
/// </summary>
public static class TooarkConfiguration
{
  /// <summary>
  /// Adiciona à configuração os segredos do Secrets Manager e os parâmetros do Parameter Store.
  /// </summary>
  /// <remarks>
  /// As opções vêm da seção <c>Secrets</c> das fontes já adicionadas (<c>appsettings.json</c>, variáveis de ambiente)
  /// e do ajuste programático. Chame depois delas: os valores do cofre passam a valer por cima. A leitura acontece
  /// uma vez, quando a configuração é montada.
  /// </remarks>
  /// <param name="builder">O builder da configuração.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>O builder, com a fonte da AWS.</returns>
  /// <exception cref="ArgumentNullException">Quando o builder é nulo.</exception>
  /// <exception cref="InternalServerErrorException">
  /// Quando as opções são inválidas, quando nem <c>SecretsPrefix</c> nem <c>ParametersPath</c> foi informado, quando o
  /// perfil de <c>Profile</c> não existe ou não forma uma credencial, ou quando a carga falha e a fonte não é opcional.
  /// </exception>
  public static IConfigurationBuilder AddTooarkSecretsAws(this IConfigurationBuilder builder, Action<AwsSecretsOptions>? configure = null)
  {
    ArgumentNullException.ThrowIfNull(builder);

    var options = SecretsOptionsReader.Read(builder, configure);
    options.Validate();

    // Sem prefixo nem caminho, a fonte não teria o que carregar
    if (string.IsNullOrWhiteSpace(options.SecretsPrefix) && string.IsNullOrWhiteSpace(options.ParametersPath))
    {
      throw new InternalServerErrorException("Options.Secrets.SourceNotConfigured");
    }

    // O perfil é lido aqui, fora da carga: um nome errado falha mesmo com a fonte opcional
    var profile = AwsSdkSupport.ResolveProfile(options.Profile, "Options.Secrets.Aws");

    return builder.Add(new AwsSecretsConfigurationSource(
      options,
      () => AwsClients.CreateSecretsManager(options, profile),
      () => AwsClients.CreateParameterStore(options, profile)
    ));
  }
}

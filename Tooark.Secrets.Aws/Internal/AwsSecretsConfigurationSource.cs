using Amazon.SecretsManager;
using Amazon.SimpleSystemsManagement;
using Microsoft.Extensions.Configuration;
using Tooark.Secrets.Aws.Options;

namespace Tooark.Secrets.Aws.Internal;

/// <summary>
/// Fonte de configuração da AWS.
/// </summary>
/// <param name="options">As opções já validadas.</param>
/// <param name="secretsManager">Cria o cliente do Secrets Manager.</param>
/// <param name="parameterStore">Cria o cliente do Parameter Store.</param>
internal sealed class AwsSecretsConfigurationSource(
  AwsSecretsOptions options,
  Func<IAmazonSecretsManager> secretsManager,
  Func<IAmazonSimpleSystemsManagement> parameterStore
) : IConfigurationSource
{
  /// <inheritdoc/>
  public IConfigurationProvider Build(IConfigurationBuilder builder) =>
    new AwsSecretsConfigurationProvider(options, secretsManager, parameterStore);
}

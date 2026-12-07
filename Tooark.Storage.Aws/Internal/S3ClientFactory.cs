using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Tooark.Storage.Aws.Options;

namespace Tooark.Storage.Aws.Internal;

/// <summary>
/// Montagem do cliente do S3 a partir das opções.
/// </summary>
internal static class S3ClientFactory
{
  #region Methods

  /// <summary>
  /// Monta o cliente do S3 a partir das opções.
  /// </summary>
  /// <param name="options">As opções já validadas.</param>
  /// <param name="profile">Credenciais e região do perfil de <see cref="AwsStorageOptions.Profile"/>, quando informado.</param>
  /// <returns>O cliente do S3.</returns>
  internal static AmazonS3Client Create(AwsStorageOptions options, AwsProfile? profile = null)
  {
    var config = new AmazonS3Config { ForcePathStyle = options.ForcePathStyle };
    var region = options.Region?.Trim();

    if (string.IsNullOrWhiteSpace(options.ServiceUrl))
    {
      if (!string.IsNullOrEmpty(region))
      {
        config.RegionEndpoint = RegionEndpoint.GetBySystemName(region);
      }
      else if (profile?.Region is { } profileRegion)
      {
        // Sem região nas opções, vale a do perfil escolhido
        config.RegionEndpoint = profileRegion;
      }
    }
    else
    {
      // Serviço compatível: o endereço substitui o da AWS. O SDK descarta a região ao receber o endereço, então a
      // região informada vale só para a assinatura, que é o que o serviço confere
      config.ServiceURL = options.ServiceUrl.Trim();

      if (!string.IsNullOrEmpty(region))
      {
        config.AuthenticationRegion = region;
      }
    }

    // Com perfil, as credenciais vêm só dele
    if (profile is not null)
    {
      return new AmazonS3Client(profile.Credentials, config);
    }

    // Sem chaves nas opções, a cadeia padrão da AWS resolve as credenciais
    if (string.IsNullOrWhiteSpace(options.AccessKey))
    {
      return new AmazonS3Client(config);
    }

    AWSCredentials credentials = string.IsNullOrWhiteSpace(options.SessionToken)
      ? new BasicAWSCredentials(options.AccessKey, options.SecretKey)
      : new SessionAWSCredentials(options.AccessKey, options.SecretKey, options.SessionToken);

    return new AmazonS3Client(credentials, config);
  }

  #endregion
}

using Amazon;
using Amazon.Runtime;
using Google.Cloud.SecretManager.V1;
using Microsoft.Extensions.Configuration;
using Moq;
using Tooark.Exceptions;
using Tooark.Secrets.Aws;
using Tooark.Secrets.Aws.Injections;
using Tooark.Secrets.Aws.Internal;
using Tooark.Secrets.Aws.Options;
using Tooark.Secrets.Gcp;
using Tooark.Secrets.Gcp.Injections;
using Tooark.Secrets.Gcp.Internal;
using Tooark.Secrets.Gcp.Options;
using Tooark.Secrets.Vault.Injections;
using Tooark.Secrets.Vault.Internal;

namespace Tooark.Tests.Secrets;

/// <summary>
/// Testes do registro das fontes de configuração dos segredos (a fonte entra no builder sem nenhuma chamada ao
/// provedor) e da criação dos clientes da AWS a partir das opções.
/// </summary>
public class SecretsSourceRegistrationTests
{
  // Um perfil com credencial fixa, para a criação do cliente não consultar o ambiente
  private static Tooark.Shared.AwsProfile Perfil(RegionEndpoint? regiao = null) =>
    new(new BasicAWSCredentials("AKIAPERFIL", "segredo"), regiao);

  // A fonte da AWS entra no builder com as opções válidas, sem criar cliente nem chamar a AWS
  [Fact]
  public void AddTooarkSecretsAws_ShouldAddTheSource()
  {
    // Arrange
    var builder = new ConfigurationBuilder();

    // Act
    builder.AddTooarkSecretsAws(opcoes =>
    {
      opcoes.Region = "sa-east-1";
      opcoes.SecretsPrefix = "app/";
    });

    // Assert
    Assert.Single(builder.Sources.OfType<AwsSecretsConfigurationSource>());
  }

  // A fonte do Google Cloud entra no builder com as opções válidas, sem criar cliente
  [Fact]
  public void AddTooarkSecretsGcp_ShouldAddTheSource()
  {
    // Arrange
    var builder = new ConfigurationBuilder();

    // Act
    builder.AddTooarkSecretsGcp(opcoes =>
    {
      opcoes.ProjectId = "projeto";
      opcoes.SecretsPrefix = "app-";
    });

    // Assert
    Assert.Single(builder.Sources.OfType<GcpSecretsConfigurationSource>());
  }

  // A fonte do Vault entra no builder com as opções válidas, sem chamar o cofre
  [Fact]
  public void AddTooarkSecretsVault_ShouldAddTheSource()
  {
    // Arrange
    var builder = new ConfigurationBuilder();

    // Act
    builder.AddTooarkSecretsVault(opcoes =>
    {
      opcoes.Address = "http://cofre.local:8200";
      opcoes.Token = "token-raiz";
      opcoes.Path = "app/prod";
    });

    // Assert
    Assert.Single(builder.Sources.OfType<VaultSecretsConfigurationSource>());
  }

  // O serviço do Google Cloud aceita o cliente do Secret Manager criado pela aplicação
  [Fact]
  public void GcpSecretService_ShouldAcceptTheClientOfTheApplication()
  {
    // Arrange
    var opcoes = Microsoft.Extensions.Options.Options.Create(new GcpSecretsOptions { ProjectId = "projeto" });

    // Act
    var servico = new GcpSecretService(new Mock<SecretManagerServiceClient>().Object, opcoes);

    // Assert
    Assert.NotNull(servico);
  }

  // O serviço do Google Cloud criado direto, sem o registro, valida as opções e falha com a chave de mensagem
  [Fact]
  public void GcpSecretService_ShouldValidateOptions_WhenCreatedDirectly()
  {
    // Arrange
    var opcoes = Microsoft.Extensions.Options.Options.Create(new GcpSecretsOptions());

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => new GcpSecretService(new Mock<SecretManagerServiceClient>().Object, opcoes));

    // Assert
    Assert.Contains("Options.Secrets.Gcp.ProjectIdNotConfigured", ex.GetErrorMessages());
  }

  // O serviço do Google Cloud criado direto recusa opções nulas
  [Fact]
  public void GcpSecretService_ShouldThrow_WhenOptionsAreNull()
  {
    // Arrange & Act
    var ex = Assert.Throws<ArgumentNullException>(() => new GcpSecretService(new Mock<SecretManagerServiceClient>().Object, null!));

    // Assert
    Assert.Equal("options", ex.ParamName);
  }

  // O cliente do Parameter Store usa a região das opções e, sem ela, a do perfil
  [Fact]
  public void CreateParameterStore_ShouldUseTheRegionOfTheOptionsOrOfTheProfile()
  {
    // Act
    using var doPerfil = AwsClients.CreateParameterStore(new AwsSecretsOptions(), Perfil(RegionEndpoint.SAEast1));
    using var dasOpcoes = AwsClients.CreateParameterStore(new AwsSecretsOptions { Region = " us-east-1 " }, Perfil(RegionEndpoint.SAEast1));

    // Assert
    Assert.Equal(RegionEndpoint.SAEast1, doPerfil.Config.RegionEndpoint);
    Assert.Equal(RegionEndpoint.USEast1, dasOpcoes.Config.RegionEndpoint);
  }

  // Com o endereço do serviço informado, a região vale só para a assinatura
  [Theory]
  [InlineData("sa-east-1", "sa-east-1")]
  [InlineData(null, null)]
  public void CreateClients_ShouldUseTheServiceUrl_WithTheRegionOnlyForSigning(string? regiao, string? assinatura)
  {
    // Arrange
    var opcoes = new AwsSecretsOptions { ServiceUrl = " http://localhost:4566 ", Region = regiao };

    // Act
    using var segredos = AwsClients.CreateSecretsManager(opcoes, Perfil());
    using var parametros = AwsClients.CreateParameterStore(opcoes, Perfil());

    // Assert
    Assert.StartsWith("http://localhost:4566", segredos.Config.ServiceURL);
    Assert.StartsWith("http://localhost:4566", parametros.Config.ServiceURL);
    Assert.Equal(assinatura, segredos.Config.AuthenticationRegion);
    Assert.Equal(assinatura, parametros.Config.AuthenticationRegion);
  }

  // Sem perfil, o cliente é criado com a região das opções e a credencial do ambiente, lida só no uso
  [Fact]
  public void CreateClients_ShouldNotNeedAProfile()
  {
    // Arrange
    var opcoes = new AwsSecretsOptions { Region = "sa-east-1" };

    // Act
    using var segredos = AwsClients.CreateSecretsManager(opcoes);
    using var parametros = AwsClients.CreateParameterStore(opcoes);

    // Assert
    Assert.Equal(RegionEndpoint.SAEast1, segredos.Config.RegionEndpoint);
    Assert.Equal(RegionEndpoint.SAEast1, parametros.Config.RegionEndpoint);
  }
}

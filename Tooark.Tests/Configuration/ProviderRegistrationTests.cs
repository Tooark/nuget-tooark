using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Tooark.Exceptions;
using Tooark.Secrets.Aws.Injections;
using Tooark.Secrets.Aws.Options;
using Tooark.Secrets.Gcp.Injections;
using Tooark.Secrets.Gcp.Options;
using Tooark.Secrets.Interfaces;
using Tooark.Secrets.Vault.Injections;
using Tooark.Secrets.Vault.Options;
using Tooark.Storage.Aws.Injections;
using Tooark.Storage.Aws.Options;
using Tooark.Storage.Gcp.Injections;
using Tooark.Storage.Gcp.Options;
using Tooark.Storage.Interfaces;

namespace Tooark.Tests.Configuration;

/// <summary>
/// Testes do registro dos cinco provedores de nuvem (Secrets.Aws, Secrets.Gcp, Secrets.Vault, Storage.Aws e
/// Storage.Gcp): argumentos nulos, o primeiro registro que vale e o serviço que a aplicação registrou antes.
/// </summary>
public class ProviderRegistrationTests
{
  // Os provedores, pelo nome usado nos testes
  public static TheoryData<string> Provedores() => ["SecretsAws", "SecretsGcp", "SecretsVault", "StorageAws", "StorageGcp"];

  // A seção mínima para as opções de cada provedor valerem
  private static IConfiguration Configuracao(string provedor) => new ConfigurationBuilder()
    .AddInMemoryCollection(provedor switch
    {
      "SecretsGcp" => new Dictionary<string, string?> { ["Secrets:ProjectId"] = "tooark-teste" },
      "SecretsVault" => new Dictionary<string, string?> { ["Secrets:Address"] = "http://cofre.local:8200", ["Secrets:Token"] = "token-raiz" },
      "StorageAws" or "StorageGcp" => new Dictionary<string, string?> { ["Storage:Bucket"] = "tooark" },
      _ => []
    })
    .Build();

  // Registra o provedor com a ação que grava o valor numa opção numérica comum: CacheMinutes nos segredos e
  // SignedUrlExpirationMinutes no storage
  private static IServiceCollection Registrar(string provedor, IServiceCollection services, IConfiguration configuracao, int valor) => provedor switch
  {
    "SecretsAws" => services.AddTooarkSecretsAws(configuracao, opcoes => opcoes.CacheMinutes = valor),
    "SecretsGcp" => services.AddTooarkSecretsGcp(configuracao, opcoes => opcoes.CacheMinutes = valor),
    "SecretsVault" => services.AddTooarkSecretsVault(configuracao, opcoes => opcoes.CacheMinutes = valor),
    "StorageAws" => services.AddTooarkStorageAws(configuracao, opcoes => opcoes.SignedUrlExpirationMinutes = valor),
    "StorageGcp" => services.AddTooarkStorageGcp(configuracao, opcoes => opcoes.SignedUrlExpirationMinutes = valor),
    _ => throw new ArgumentOutOfRangeException(nameof(provedor))
  };

  // Lê a opção numérica gravada pela ação do registro
  private static int Valor(string provedor, IServiceProvider provider) => provedor switch
  {
    "SecretsAws" => provider.GetRequiredService<IOptions<AwsSecretsOptions>>().Value.CacheMinutes,
    "SecretsGcp" => provider.GetRequiredService<IOptions<GcpSecretsOptions>>().Value.CacheMinutes,
    "SecretsVault" => provider.GetRequiredService<IOptions<VaultSecretsOptions>>().Value.CacheMinutes,
    "StorageAws" => provider.GetRequiredService<IOptions<AwsStorageOptions>>().Value.SignedUrlExpirationMinutes,
    "StorageGcp" => provider.GetRequiredService<IOptions<GcpStorageOptions>>().Value.SignedUrlExpirationMinutes,
    _ => throw new ArgumentOutOfRangeException(nameof(provedor))
  };

  // O tipo do serviço principal de cada provedor
  private static Type Servico(string provedor) => provedor.StartsWith("Secrets", StringComparison.Ordinal) ? typeof(ISecretService) : typeof(IStorageService);

  // Testa se o registro recusa a coleção de serviços e a configuração nulas, com o nome do parâmetro
  [Theory]
  [MemberData(nameof(Provedores))]
  public void Register_ShouldThrow_WhenServicesOrConfigurationIsNull(string provedor)
  {
    // Act
    var semServices = Assert.Throws<ArgumentNullException>(() => Registrar(provedor, null!, Configuracao(provedor), 7));
    var semConfiguracao = Assert.Throws<ArgumentNullException>(() => Registrar(provedor, new ServiceCollection(), null!, 7));

    // Assert
    Assert.Equal(("services", "configuration"), (semServices.ParamName, semConfiguracao.ParamName));
  }

  // Testa se só o primeiro registro vale: a ação da segunda chamada não chega às opções, e as opções têm um Configure só
  [Theory]
  [MemberData(nameof(Provedores))]
  public void Register_ShouldKeepTheFirstRegistration_WhenCalledTwice(string provedor)
  {
    // Arrange
    var services = new ServiceCollection();
    var configuracao = Configuracao(provedor);

    // Act
    Registrar(provedor, services, configuracao, 7);
    var quantidade = services.Count;
    Registrar(provedor, services, configuracao, 9);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal(quantidade, services.Count);
    Assert.Equal(7, Valor(provedor, provider));
  }

  // Testa se a segunda chamada ainda confere as próprias opções, e falha com a chave de mensagem quando são inválidas
  [Theory]
  [MemberData(nameof(Provedores))]
  public void Register_ShouldValidateTheSecondCall(string provedor)
  {
    // Arrange
    var services = new ServiceCollection();
    var configuracao = Configuracao(provedor);
    Registrar(provedor, services, configuracao, 7);

    // Act
    // Fora da faixa nos dois casos: CacheMinutes negativo e SignedUrlExpirationMinutes zero
    var ex = Assert.Throws<InternalServerErrorException>(() => Registrar(provedor, services, configuracao, provedor.StartsWith("Secrets", StringComparison.Ordinal) ? -1 : 0));

    // Assert
    Assert.Contains(ex.Message, new[] { "Options.Secrets.CacheMinutesInvalid", "Options.Storage.SignedUrlExpirationInvalid;10080" });
  }

  // Testa se o serviço que a aplicação registrou antes continua valendo, com as opções registradas pelo provedor
  [Theory]
  [MemberData(nameof(Provedores))]
  public void Register_ShouldKeepTheServiceOfTheApplication_AndStillRegisterTheOptions(string provedor)
  {
    // Arrange
    var services = new ServiceCollection();
    object servico = Servico(provedor) == typeof(ISecretService) ? new Mock<ISecretService>().Object : new Mock<IStorageService>().Object;
    services.AddSingleton(Servico(provedor), servico);

    // Act
    Registrar(provedor, services, Configuracao(provedor), 7);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Same(servico, provider.GetRequiredService(Servico(provedor)));
    Assert.Equal(7, Valor(provedor, provider));
  }
}

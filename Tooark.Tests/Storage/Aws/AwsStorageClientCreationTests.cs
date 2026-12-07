using System.Reflection;
using System.Runtime.ExceptionServices;
using Amazon;
using Amazon.Runtime.CredentialManagement;
using Amazon.S3;
using Tooark.Exceptions;
using Tooark.Storage.Aws;
using Tooark.Storage.Aws.Options;

namespace Tooark.Tests.Storage.Aws;

/// <summary>
/// Testes da leitura do perfil e da criação do cliente do S3 a partir das opções. O pacote não expõe os internos aos
/// testes (o suporte compartilhado do AWS SDK também é compilado no <c>Tooark.Secrets.Aws</c>, e os dois tipos
/// colidiriam), então os métodos são chamados pelo nome.
/// </summary>
public class AwsStorageClientCreationTests
{
  // Fonte de perfis em memória, no lugar dos arquivos de credenciais da máquina
  private sealed class FontePerfis(params CredentialProfile[] perfis) : ICredentialProfileSource
  {
    public bool TryGetProfile(string profileName, out CredentialProfile profile)
    {
      profile = perfis.FirstOrDefault(perfil => perfil.Name == profileName)!;

      return profile is not null;
    }
  }

  // Um perfil com chaves fixas e região
  private static CredentialProfile PerfilComChaves() =>
    new("padrao", new CredentialProfileOptions { AccessKey = "AKIAPERFIL", SecretKey = "segredo" }) { Region = RegionEndpoint.SAEast1 };

  // Chama um método interno do pacote, devolvendo a exceção original no lugar da que a reflexão embrulha
  private static object? Chamar(Type tipo, string metodo, params object?[] argumentos)
  {
    try
    {
      return tipo.GetMethod(metodo, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(null, argumentos);
    }
    catch (TargetInvocationException excecao) when (excecao.InnerException is not null)
    {
      ExceptionDispatchInfo.Capture(excecao.InnerException).Throw();

      throw;
    }
  }

  // Lê o perfil pela cópia do suporte do AWS SDK compilada no pacote de storage
  private static object? Perfil(string? nome, ICredentialProfileSource fonte) => Chamar(
    typeof(AwsStorageService).Assembly.GetType("Tooark.Shared.AwsSdkSupport", throwOnError: true)!,
    "ResolveProfile", nome, "Options.Storage.Aws", fonte);

  // Cria o cliente do S3 a partir das opções e do perfil
  private static AmazonS3Client Cliente(AwsStorageOptions opcoes, object? perfil = null) =>
    (AmazonS3Client)Chamar(
      typeof(AwsStorageService).Assembly.GetType("Tooark.Storage.Aws.Internal.S3ClientFactory", throwOnError: true)!,
      "Create", opcoes, perfil)!;

  // Sem nome de perfil, não há perfil: vale a cadeia padrão de credenciais
  [Theory]
  [InlineData(null)]
  [InlineData("  ")]
  public void ResolveProfile_ShouldReturnNull_WithoutAName(string? nome)
  {
    Assert.Null(Perfil(nome, new FontePerfis()));
  }

  // O perfil inexistente e o que não forma credencial falham com a chave de mensagem do pacote
  [Fact]
  public void ResolveProfile_ShouldThrow_WhenTheProfileIsMissingOrIncomplete()
  {
    // Arrange
    var fonte = new FontePerfis(
      new CredentialProfile("incompleto", new CredentialProfileOptions { RoleArn = "arn:aws:iam::123456789012:role/x", SourceProfile = "nao-existe" }));

    // Act
    var ausente = Assert.Throws<InternalServerErrorException>(() => Perfil(" sumiu ", fonte));
    var incompleto = Assert.Throws<InternalServerErrorException>(() => Perfil("incompleto", fonte));

    // Assert
    Assert.Contains("Options.Storage.Aws.ProfileNotFound;sumiu", ausente.Message);
    Assert.Contains("Options.Storage.Aws.ProfileInvalid;incompleto", incompleto.Message);
    Assert.NotNull(incompleto.InnerException);
  }

  // Com perfil, a região das opções vale; sem ela, a do perfil
  [Fact]
  public void CreateClient_ShouldUseTheRegionOfTheOptionsOrOfTheProfile()
  {
    // Arrange
    var perfil = Perfil("padrao", new FontePerfis(PerfilComChaves()));

    // Act
    using var doPerfil = Cliente(new AwsStorageOptions(), perfil);
    using var dasOpcoes = Cliente(new AwsStorageOptions { Region = " us-east-1 " }, perfil);

    // Assert
    Assert.NotNull(perfil);
    Assert.Equal(RegionEndpoint.SAEast1, doPerfil.Config.RegionEndpoint);
    Assert.Equal(RegionEndpoint.USEast1, dasOpcoes.Config.RegionEndpoint);
  }

  // Com o endereço de um serviço compatível, a região vale só para a assinatura, com ou sem perfil
  [Theory]
  [InlineData(true, "sa-east-1", "sa-east-1")]
  [InlineData(true, null, null)]
  [InlineData(false, "sa-east-1", "sa-east-1")]
  public void CreateClient_ShouldUseTheServiceUrl_WithTheRegionOnlyForSigning(bool comPerfil, string? regiao, string? assinatura)
  {
    // Arrange
    var perfil = comPerfil ? Perfil("padrao", new FontePerfis(PerfilComChaves())) : null;
    var opcoes = new AwsStorageOptions
    {
      ServiceUrl = " http://localhost:9000 ",
      Region = regiao,
      ForcePathStyle = true,
      AccessKey = comPerfil ? null : "AKIAOPCOES",
      SecretKey = comPerfil ? null : "segredo"
    };

    // Act
    using var cliente = Cliente(opcoes, perfil);
    var config = (AmazonS3Config)cliente.Config;

    // Assert
    Assert.StartsWith("http://localhost:9000", config.ServiceURL);
    Assert.Equal(assinatura, config.AuthenticationRegion);
    Assert.True(config.ForcePathStyle);
  }

  // Sem perfil: com as chaves das opções (com ou sem token de sessão) ou, sem elas, com a cadeia padrão, lida só no uso
  [Theory]
  [InlineData("AKIAOPCOES", "segredo", null)]
  [InlineData("AKIAOPCOES", "segredo", "token-de-sessao")]
  [InlineData(null, null, null)]
  public void CreateClient_ShouldNotNeedAProfile(string? acesso, string? segredo, string? token)
  {
    // Arrange
    var opcoes = new AwsStorageOptions { Region = "sa-east-1", AccessKey = acesso, SecretKey = segredo, SessionToken = token };

    // Act
    using var cliente = Cliente(opcoes);

    // Assert
    Assert.Equal(RegionEndpoint.SAEast1, cliente.Config.RegionEndpoint);
  }
}

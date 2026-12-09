using Google.Cloud.Storage.V1;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Tooark.Exceptions;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;
using Tooark.Storage.Gcp;
using Tooark.Storage.Gcp.Injections;
using Tooark.Storage.Gcp.Options;
using Tooark.Storage.Interfaces;

namespace Tooark.Tests.Storage.Gcp;

/// <summary>
/// Testes do registro e das opções do storage no Google Cloud.
/// </summary>
public class GcpStorageInjectionTests
{
  // Monta a configuração a partir dos pares informados
  private static IConfiguration Configuracao(Dictionary<string, string?> valores) =>
    new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

  // Roda a conferência das opções que o host faz ao subir
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  // Testa se o serviço é registrado com a chave da conta de serviço em JSON e assina URLs
  [Fact]
  public async Task AddTooarkStorageGcp_ShouldRegisterService_WithCredentialsJson()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["Storage:Bucket"] = "tooark",
      ["Storage:CredentialsJson"] = GcpStorageServiceTests.ContaDeServicoFalsa()
    });
    var services = new ServiceCollection();

    // Act
    services.AddTooarkStorageGcp(configuracao);
    using var provider = services.BuildServiceProvider();
    var servico = provider.GetRequiredService<IStorageService>();
    var url = await servico.GetSignedUrlAsync("a.txt", access: ESignedUrlAccess.Write, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.IsType<GcpStorageService>(servico);
    Assert.NotNull(provider.GetRequiredService<StorageClient>());
    Assert.Contains("X-Goog-Signature=", url.Query);
  }

  // Testa se o upload direto é registrado e assina formulários com a mesma credencial
  [Fact]
  public async Task AddTooarkStorageGcp_ShouldRegisterDirectUpload_WithSameCredential()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["Storage:Bucket"] = "tooark",
      ["Storage:CredentialsJson"] = GcpStorageServiceTests.ContaDeServicoFalsa(),
      ["Storage:UploadPartSizeMegabytes"] = "8",
      ["Storage:CacheControl"] = "no-cache"
    });
    var services = new ServiceCollection();

    // Act
    services.AddTooarkStorageGcp(configuracao);
    using var provider = services.BuildServiceProvider();
    var servico = provider.GetRequiredService<IDirectUploadService>();
    var formulario = await servico.CreateUploadFormAsync(new UploadFormRequest { Key = "a.png", ContentType = "image/png" }, TestContext.Current.CancellationToken);

    // Assert
    Assert.IsType<GcpDirectUploadService>(servico);
    Assert.Equal("no-cache", formulario.Fields["cache-control"]);
    Assert.Equal(8, provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<GcpStorageOptions>>().Value.UploadPartSizeMegabytes);
  }

  // Testa se uma opção de upload fora do intervalo impede o início da aplicação
  [Fact]
  public void AddTooarkStorageGcp_ShouldThrowOnStart_WhenMaxUploadSizeIsInvalid()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:MaxUploadSizeMegabytes"] = "0" }));

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Storage.MaxUploadSizeInvalid;5242880", ex.GetErrorMessages());
  }

  // Testa se a chave em arquivo também é aceita
  [Fact]
  public void AddTooarkStorageGcp_ShouldRegisterService_WithCredentialsPath()
  {
    // Arrange
    var caminho = Path.GetTempFileName();
    File.WriteAllText(caminho, GcpStorageServiceTests.ContaDeServicoFalsa());

    try
    {
      var services = new ServiceCollection();

      // Act
      services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:Bucket"] = "tooark", ["Storage:CredentialsPath"] = caminho }));
      using var provider = services.BuildServiceProvider();

      // Assert
      Assert.IsType<GcpStorageService>(provider.GetRequiredService<IStorageService>());
    }
    finally
    {
      File.Delete(caminho);
    }
  }

  // Testa se o cliente já registrado pela aplicação é mantido
  [Fact]
  public void AddTooarkStorageGcp_ShouldKeepClientRegisteredByApplication()
  {
    // Arrange
    var proprio = new Mock<StorageClient>().Object;
    var services = new ServiceCollection();
    services.AddSingleton(proprio);

    // Act
    services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:Bucket"] = "tooark" }));
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Same(proprio, provider.GetRequiredService<StorageClient>());
    Assert.IsType<GcpStorageService>(provider.GetRequiredService<IStorageService>());
  }

  // Testa se as duas formas de credencial juntas impedem o início da aplicação
  [Fact]
  public void AddTooarkStorageGcp_ShouldThrowOnStart_WhenCredentialsAreAmbiguous()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:CredentialsJson"] = "{}", ["Storage:CredentialsPath"] = "/chave.json" }));

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Storage.Gcp.CredentialsAmbiguous", ex.GetErrorMessages());
  }

  // Testa se o arquivo de chave inexistente impede o início da aplicação
  [Fact]
  public void AddTooarkStorageGcp_ShouldThrowOnStart_WhenCredentialsFileIsMissing()
  {
    // Arrange
    var caminho = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
    var services = new ServiceCollection();
    services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:CredentialsPath"] = caminho }));

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains($"Options.Storage.Gcp.CredentialsNotFound;{caminho}", ex.GetErrorMessages());
  }

  // Testa se a chave inválida falha no primeiro uso, com a chave de erro própria
  [Theory]
  [InlineData("não é json")]
  [InlineData("{\"type\":\"authorized_user\",\"client_id\":\"x\",\"client_secret\":\"y\",\"refresh_token\":\"z\"}")]
  [InlineData("{\"type\":\"service_account\",\"client_email\":\"a@b.com\",\"private_key\":\"invalida\"}")]
  public void AddTooarkStorageGcp_ShouldThrowOnFirstUse_WhenCredentialsAreInvalid(string json)
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:Bucket"] = "tooark", ["Storage:CredentialsJson"] = json }));
    using var provider = services.BuildServiceProvider();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IStorageService>());

    // Assert
    Assert.Contains("Options.Storage.Gcp.CredentialsInvalid", ex.GetErrorMessages());
  }

  // Testa se a falha ao carregar a credencial não fica guardada: com o arquivo corrigido, o uso seguinte funciona
  [Fact]
  public void AddTooarkStorageGcp_ShouldLoadTheCredentialAgain_AfterAFailedFirstUse()
  {
    // Arrange
    var caminho = Path.GetTempFileName();
    File.WriteAllText(caminho, "ainda não é a chave");

    try
    {
      var services = new ServiceCollection();
      services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:Bucket"] = "tooark", ["Storage:CredentialsPath"] = caminho }));
      using var provider = services.BuildServiceProvider();

      // Act
      var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IStorageService>());
      File.WriteAllText(caminho, GcpStorageServiceTests.ContaDeServicoFalsa());
      var servico = provider.GetRequiredService<IStorageService>();

      // Assert
      Assert.Contains("Options.Storage.Gcp.CredentialsInvalid", ex.GetErrorMessages());
      Assert.IsType<GcpStorageService>(servico);
    }
    finally
    {
      File.Delete(caminho);
    }
  }

  // Testa se a chave informada num Configure ou PostConfigure à parte, antes ou depois do registro, chega ao assinador
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public async Task AddTooarkStorageGcp_WithCredentialsJsonFromASeparateConfigure_ShouldSignWithIt(bool postConfigure, bool before)
  {
    // Arrange
    var chave = GcpStorageServiceTests.ContaDeServicoFalsa("cofre@tooark-testes.iam.gserviceaccount.com");
    void Informar(IServiceCollection services)
    {
      if (postConfigure)
      {
        services.PostConfigure<GcpStorageOptions>(options => options.CredentialsJson = chave);
      }
      else
      {
        services.Configure<GcpStorageOptions>(options => options.CredentialsJson = chave);
      }
    }

    var services = new ServiceCollection();

    if (before)
    {
      Informar(services);
    }

    services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:Bucket"] = "tooark" }));

    if (!before)
    {
      Informar(services);
    }

    // Act
    ValidateOnStart(services);
    using var provider = services.BuildServiceProvider();
    var url = await provider.GetRequiredService<IStorageService>()
      .GetSignedUrlAsync("a.txt", cancellationToken: TestContext.Current.CancellationToken);
    var formulario = await provider.GetRequiredService<IDirectUploadService>()
      .CreateUploadFormAsync(new UploadFormRequest { Key = "a.png", ContentType = "image/png" }, TestContext.Current.CancellationToken);

    // Assert
    Assert.Contains("cofre%40tooark-testes.iam.gserviceaccount.com", url.Query);
    Assert.StartsWith("cofre@tooark-testes.iam.gserviceaccount.com/", formulario.Fields["x-goog-credential"]);
  }

  // Testa se um PostConfigure à parte que aponta para um arquivo inexistente impede o início da aplicação
  [Fact]
  public void AddTooarkStorageGcp_WithPostConfigureThatBreaksTheCredential_ShouldThrowOnStart()
  {
    // Arrange
    var caminho = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
    var services = new ServiceCollection();
    services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:Bucket"] = "tooark" }));
    services.PostConfigure<GcpStorageOptions>(options => options.CredentialsPath = caminho);

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains($"Options.Storage.Gcp.CredentialsNotFound;{caminho}", ex.GetErrorMessages());
  }

  // Testa se, sem host, uma opção inválida falha na primeira injeção do serviço, e não no registro
  [Fact]
  public void AddTooarkStorageGcp_WithInvalidOptionAndWithoutHost_ShouldThrowOnFirstUse()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:SignedUrlExpirationMinutes"] = "0" }));
    using var provider = services.BuildServiceProvider();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IStorageService>());

    // Assert
    Assert.Contains("Options.Storage.SignedUrlExpirationInvalid;10080", ex.GetErrorMessages());
  }

  // Testa se uma chave desconhecida na seção continua falhando no registro, com a configuração estrita ligada
  [Fact]
  public void AddTooarkStorageGcp_WithUnknownKey_ShouldThrowAtRegistration()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Storage:Bucket"] = "tooark", ["Storage:Credencial"] = "x" });

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => new ServiceCollection().AddTooarkStorageGcp(configuracao));

    // Assert
    Assert.Contains("Options.Configuration.UnknownKey;Storage;Credencial", ex.GetErrorMessages());
  }

  // Testa se as opções nomeadas, que o pacote não usa, ficam fora da conferência
  [Fact]
  public void AddTooarkStorageGcp_WithNamedOptions_ShouldNotValidateThem()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkStorageGcp(Configuracao(new() { ["Storage:Bucket"] = "tooark" }));
    services.Configure<GcpStorageOptions>("outro", options => options.SignedUrlExpirationMinutes = 0);
    using var provider = services.BuildServiceProvider();

    // Act
    var outras = provider.GetRequiredService<IOptionsMonitor<GcpStorageOptions>>().Get("outro");

    // Assert
    Assert.Equal(0, outras.SignedUrlExpirationMinutes);
  }

  // Testa se o registro repetido não duplica o serviço
  [Fact]
  public void AddTooarkStorageGcp_ShouldNotDuplicateServices_WhenCalledTwice()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Storage:Bucket"] = "tooark" });
    var services = new ServiceCollection();

    // Act
    services.AddTooarkStorageGcp(configuracao);
    services.AddTooarkStorageGcp(configuracao);

    // Assert
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IStorageService));
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IDirectUploadService));
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(StorageClient));
  }
}

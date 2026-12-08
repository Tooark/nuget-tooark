using System.Net;
using System.Text;
using Amazon.Runtime.CredentialManagement;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Tooark.Exceptions;
using Tooark.Secrets.Aws;
using Tooark.Secrets.Aws.Injections;
using Tooark.Secrets.Aws.Internal;
using Tooark.Secrets.Aws.Options;
using Tooark.Secrets.Interfaces;
using InternalServerErrorException = Tooark.Exceptions.InternalServerErrorException;
using Parameter = Amazon.SimpleSystemsManagement.Model.Parameter;

namespace Tooark.Tests.Secrets.Aws;

/// <summary>
/// Testes dos segredos na AWS: fonte de configuração, serviço e registro.
/// </summary>
public class AwsSecretsTests
{
  // Cliente do Secrets Manager com os segredos informados, listados em duas páginas
  private static Mock<IAmazonSecretsManager> SecretsManager(Dictionary<string, string> segredos)
  {
    var nomes = segredos.Keys.ToList();
    var cliente = new Mock<IAmazonSecretsManager>();

    cliente
      .Setup(c => c.ListSecretsAsync(It.Is<ListSecretsRequest>(r => r.NextToken == null), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new ListSecretsResponse { SecretList = [.. nomes.Take(1).Select(n => new SecretListEntry { Name = n })], NextToken = "pagina-2" });
    cliente
      .Setup(c => c.ListSecretsAsync(It.Is<ListSecretsRequest>(r => r.NextToken == "pagina-2"), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new ListSecretsResponse { SecretList = [.. nomes.Skip(1).Select(n => new SecretListEntry { Name = n })] });
    cliente
      .Setup(c => c.GetSecretValueAsync(It.IsAny<GetSecretValueRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync((GetSecretValueRequest r, CancellationToken _) => segredos.TryGetValue(r.SecretId, out var valor)
        ? new GetSecretValueResponse { Name = r.SecretId, SecretString = valor }
        : throw new Amazon.SecretsManager.Model.ResourceNotFoundException("não existe"));

    return cliente;
  }

  // Cliente do Parameter Store com os parâmetros informados, em duas páginas
  private static Mock<IAmazonSimpleSystemsManagement> ParameterStore(Dictionary<string, string> parametros)
  {
    var lista = parametros.Select(p => new Parameter { Name = p.Key, Value = p.Value }).ToList();
    var cliente = new Mock<IAmazonSimpleSystemsManagement>();

    cliente
      .Setup(c => c.GetParametersByPathAsync(It.Is<GetParametersByPathRequest>(r => r.NextToken == null), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new GetParametersByPathResponse { Parameters = [.. lista.Take(1)], NextToken = "pagina-2" });
    cliente
      .Setup(c => c.GetParametersByPathAsync(It.Is<GetParametersByPathRequest>(r => r.NextToken == "pagina-2"), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new GetParametersByPathResponse { Parameters = [.. lista.Skip(1)] });

    return cliente;
  }

  // Monta a configuração só com a fonte da AWS
  private static IConfigurationRoot Montar(AwsSecretsOptions opcoes, IAmazonSecretsManager? sm = null, IAmazonSimpleSystemsManagement? ps = null) =>
    new ConfigurationBuilder()
      .Add(new AwsSecretsConfigurationSource(
        opcoes,
        () => sm ?? throw new InvalidOperationException("Secrets Manager não deveria ser usado"),
        () => ps ?? throw new InvalidOperationException("Parameter Store não deveria ser usado")))
      .Build();

  // Testa se os parâmetros abaixo do caminho viram chaves, lidos recursivamente e descriptografados
  [Fact]
  public void Configuration_ShouldLoadParametersUnderPath()
  {
    // Arrange
    var ps = ParameterStore(new()
    {
      ["/arkuest/prod/Storage/Bucket"] = "arquivos",
      ["/arkuest/prod/Jwt/Secret"] = "segredo"
    });

    // Act
    var configuracao = Montar(new AwsSecretsOptions { ParametersPath = "arkuest/prod/" }, ps: ps.Object);

    // Assert
    Assert.Equal("arquivos", configuracao["Storage:Bucket"]);
    Assert.Equal("segredo", configuracao["Jwt:Secret"]);
    ps.Verify(c => c.GetParametersByPathAsync(
      It.Is<GetParametersByPathRequest>(r => r.Path == "/arkuest/prod" && r.Recursive == true && r.WithDecryption == true),
      It.IsAny<CancellationToken>()), Times.Exactly(2));
  }

  // Testa se os segredos do prefixo viram chaves, respeitando o limite de nível e expandindo o JSON da raiz
  [Fact]
  public void Configuration_ShouldLoadSecretsUnderPrefix()
  {
    // Arrange
    var sm = SecretsManager(new()
    {
      ["arkuest/prod"] = """{"Jwt":{"Issuer":"tooark"}}""",
      ["arkuest/prod/Storage/SecretKey"] = "chave-s3",
      ["arkuest/production/Storage/SecretKey"] = "de outro ambiente"
    });

    // Act
    var configuracao = Montar(new AwsSecretsOptions { SecretsPrefix = "arkuest/prod", ExpandJson = true }, sm: sm.Object);

    // Assert
    Assert.Equal("tooark", configuracao["Jwt:Issuer"]);
    Assert.Equal("chave-s3", configuracao["Storage:SecretKey"]);
    Assert.DoesNotContain(configuracao.AsEnumerable(), par => par.Value == "de outro ambiente");
    sm.Verify(c => c.ListSecretsAsync(
      It.Is<ListSecretsRequest>(r => r.Filters[0].Key == FilterNameStringType.Name && r.Filters[0].Values[0] == "arkuest/prod"),
      It.IsAny<CancellationToken>()), Times.Exactly(2));
  }

  // Testa se o segredo vence o parâmetro com o mesmo nome
  [Fact]
  public void Configuration_ShouldPreferSecretsOverParameters()
  {
    // Arrange
    var sm = SecretsManager(new() { ["arkuest/prod/Jwt/Secret"] = "do-secrets-manager" });
    var ps = ParameterStore(new() { ["/arkuest/prod/Jwt/Secret"] = "do-parameter-store" });

    // Act
    var configuracao = Montar(new AwsSecretsOptions { SecretsPrefix = "arkuest/prod", ParametersPath = "/arkuest/prod" }, sm.Object, ps.Object);

    // Assert
    Assert.Equal("do-secrets-manager", configuracao["Jwt:Secret"]);
  }

  // Testa se o segredo excluído entre a listagem e a leitura é ignorado
  [Fact]
  public void Configuration_ShouldSkipSecretDeletedAfterListing()
  {
    // Arrange
    var sm = new Mock<IAmazonSecretsManager>();
    sm.Setup(c => c.ListSecretsAsync(It.IsAny<ListSecretsRequest>(), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new ListSecretsResponse { SecretList = [new() { Name = "app/Excluido" }, new() { Name = "app/Existe" }] });
    sm.Setup(c => c.GetSecretValueAsync(It.Is<GetSecretValueRequest>(r => r.SecretId == "app/Excluido"), It.IsAny<CancellationToken>()))
      .ThrowsAsync(new Amazon.SecretsManager.Model.ResourceNotFoundException("excluído"));
    sm.Setup(c => c.GetSecretValueAsync(It.Is<GetSecretValueRequest>(r => r.SecretId == "app/Existe"), It.IsAny<CancellationToken>()))
      .ReturnsAsync(new GetSecretValueResponse { SecretBinary = new MemoryStream(Encoding.UTF8.GetBytes("binário")) });

    // Act
    var configuracao = Montar(new AwsSecretsOptions { SecretsPrefix = "app" }, sm: sm.Object);

    // Assert
    Assert.Null(configuracao["Excluido"]);
    Assert.Equal("binário", configuracao["Existe"]);
  }

  // Testa se a falha da AWS impede a aplicação de subir, e a fonte opcional sobe vazia
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Configuration_ShouldHandleFailure(bool opcional)
  {
    // Arrange
    var sm = new Mock<IAmazonSecretsManager>();
    sm.Setup(c => c.ListSecretsAsync(It.IsAny<ListSecretsRequest>(), It.IsAny<CancellationToken>()))
      .ThrowsAsync(new AmazonSecretsManagerException("sem permissão") { StatusCode = HttpStatusCode.Forbidden });
    var opcoes = new AwsSecretsOptions { SecretsPrefix = "app", Optional = opcional };

    // Act
    var acao = () => Montar(opcoes, sm: sm.Object);

    // Assert
    if (opcional)
    {
      Assert.Empty(acao().AsEnumerable());
    }
    else
    {
      Assert.Contains("Secrets.LoadFailed;AWS", Assert.Throws<InternalServerErrorException>(acao).GetErrorMessages());
    }
  }

  // Testa se a fonte sem prefixo nem caminho é recusada ao ser adicionada
  [Fact]
  public void AddTooarkSecretsAws_ShouldThrow_WhenNoSourceIsConfigured()
  {
    // Arrange
    var builder = new ConfigurationBuilder();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => builder.AddTooarkSecretsAws(opcoes => opcoes.Region = "sa-east-1"));

    // Assert
    Assert.Contains("Options.Secrets.SourceNotConfigured", ex.GetErrorMessages());
  }

  // Testa se o endereço de serviço inválido é recusado
  [Fact]
  public void AddTooarkSecretsAws_ShouldThrow_WhenServiceUrlIsInvalid()
  {
    // Arrange
    var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Secrets:SecretsPrefix"] = "app",
      ["Secrets:ServiceUrl"] = "localhost:4566"
    });

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => builder.AddTooarkSecretsAws());

    // Assert
    Assert.Contains("Options.Secrets.Aws.ServiceUrlInvalid;localhost:4566", ex.GetErrorMessages());
  }

  // Testa se uma região fora do formato da AWS falha no registro
  [Theory]
  [InlineData("SA-EAST-1")]
  [InlineData("sa_east_1")]
  [InlineData("auto")]
  public void AddTooarkSecretsAws_ShouldThrow_WhenRegionIsInvalid(string regiao)
  {
    // Arrange
    var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Secrets:SecretsPrefix"] = "app",
      ["Secrets:Region"] = regiao
    });

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => builder.AddTooarkSecretsAws());

    // Assert
    Assert.Contains($"Options.Secrets.Aws.RegionInvalid;{regiao}", ex.GetErrorMessages());
  }

  // Testa se um perfil que não existe falha ao adicionar a fonte e impede o início da aplicação, mesmo com a fonte opcional
  [Fact]
  public void AddTooarkSecretsAws_ShouldThrow_WhenProfileDoesNotExist_EvenWhenOptional()
  {
    // Arrange
    var perfil = $"tooark-teste-{Guid.NewGuid():N}";
    var builder = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Secrets:SecretsPrefix"] = "app",
      ["Secrets:Optional"] = "true",
      ["Secrets:Profile"] = perfil
    });

    // Act
    var daFonte = Assert.Throws<InternalServerErrorException>(() => builder.AddTooarkSecretsAws());
    var doServico = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(new ServiceCollection().AddTooarkSecretsAws(builder.Build())));

    // Assert
    Assert.Contains($"Options.Secrets.Aws.ProfileNotFound;{perfil}", daFonte.GetErrorMessages());
    Assert.Contains($"Options.Secrets.Aws.ProfileNotFound;{perfil}", doServico.GetErrorMessages());
  }

  // Testa se o perfil monta a credencial e entrega a região dele
  [Fact]
  public void ResolveProfile_ShouldBuildCredentialsAndRegion_FromProfile()
  {
    // Arrange
    var fonte = new FontePerfis(new CredentialProfile("dev", new CredentialProfileOptions { AccessKey = "AKIAPERFIL", SecretKey = "segredo" })
    {
      Region = Amazon.RegionEndpoint.SAEast1
    });

    // Act
    var perfil = Tooark.Shared.AwsSdkSupport.ResolveProfile(" dev ", "Options.Secrets.Aws", fonte);

    // Assert
    Assert.NotNull(perfil);
    Assert.Equal("AKIAPERFIL", perfil.Credentials.GetCredentials().AccessKey);
    Assert.Equal(Amazon.RegionEndpoint.SAEast1, perfil.Region);
  }

  // Testa se o cliente usa a região do perfil quando as opções não informam uma
  [Fact]
  public void CreateSecretsManager_ShouldUseProfileRegion_WhenOptionsHaveNone()
  {
    // Arrange
    var perfil = new Tooark.Shared.AwsProfile(new Amazon.Runtime.BasicAWSCredentials("AKIAPERFIL", "segredo"), Amazon.RegionEndpoint.SAEast1);

    // Act
    using var semRegiao = AwsClients.CreateSecretsManager(new AwsSecretsOptions(), perfil);
    using var comRegiao = AwsClients.CreateSecretsManager(new AwsSecretsOptions { Region = "us-east-1" }, perfil);

    // Assert
    Assert.Equal(Amazon.RegionEndpoint.SAEast1, semRegiao.Config.RegionEndpoint);
    Assert.Equal(Amazon.RegionEndpoint.USEast1, comRegiao.Config.RegionEndpoint);
  }

  // Testa se um perfil que não forma credencial falha com a mensagem do Tooark, com a do SDK na exceção interna
  [Fact]
  public void ResolveProfile_ShouldThrow_WhenProfileIsIncomplete()
  {
    // Arrange
    var fonte = new FontePerfis(new CredentialProfile("incompleto", new CredentialProfileOptions { RoleArn = "arn:aws:iam::123456789012:role/x", SourceProfile = "nao-existe" }));

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Tooark.Shared.AwsSdkSupport.ResolveProfile("incompleto", "Options.Secrets.Aws", fonte));

    // Assert
    Assert.Contains("Options.Secrets.Aws.ProfileInvalid;incompleto", ex.GetErrorMessages());
    Assert.NotNull(ex.InnerException);
  }

  // Fonte de perfis em memória, sem ler os arquivos da AWS da máquina
  private sealed class FontePerfis(params CredentialProfile[] perfis) : ICredentialProfileSource
  {
    public bool TryGetProfile(string profileName, out CredentialProfile profile)
    {
      profile = perfis.FirstOrDefault(p => p.Name == profileName)!;
      return profile is not null;
    }
  }

  // Cria o serviço sobre o cliente informado
  private static AwsSecretService Servico(IAmazonSecretsManager cliente) =>
    new(cliente, Microsoft.Extensions.Options.Options.Create(new AwsSecretsOptions()));

  // Testa se o serviço lê o segredo e o campo, com cache
  [Fact]
  public async Task Service_ShouldReadSecretAndField_WithCache()
  {
    // Arrange
    var sm = SecretsManager(new() { ["arkuest/tenants/acme"] = """{"ApiKey":"chave-acme"}""" });
    var servico = Servico(sm.Object);

    // Act
    var valor = await servico.GetAsync("arkuest/tenants/acme", TestContext.Current.CancellationToken);
    var campo = await servico.GetFieldAsync("arkuest/tenants/acme", "ApiKey", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("""{"ApiKey":"chave-acme"}""", valor);
    Assert.Equal("chave-acme", campo);
    sm.Verify(c => c.GetSecretValueAsync(It.IsAny<GetSecretValueRequest>(), It.IsAny<CancellationToken>()), Times.Once);
  }

  // Testa se o segredo inexistente devolve nulo
  [Fact]
  public async Task Service_ShouldReturnNull_WhenSecretIsMissing()
  {
    // Arrange
    var servico = Servico(SecretsManager([]).Object);

    // Act
    var valor = await servico.GetAsync("inexistente", TestContext.Current.CancellationToken);

    // Assert
    Assert.Null(valor);
  }

  // Testa se as falhas da AWS viram as exceções do Tooark
  [Theory]
  [InlineData(HttpStatusCode.BadRequest, "AccessDeniedException", "Secrets.AccessDenied")]
  [InlineData(HttpStatusCode.Forbidden, "Forbidden", "Secrets.AccessDenied")]
  [InlineData(HttpStatusCode.InternalServerError, "InternalServiceError", "Secrets.OperationFailed")]
  public async Task Service_ShouldMapAwsErrors(HttpStatusCode status, string codigo, string chave)
  {
    // Arrange
    var erro = new AmazonSecretsManagerException("falha") { StatusCode = status, ErrorCode = codigo };
    var sm = new Mock<IAmazonSecretsManager>();
    sm.Setup(c => c.GetSecretValueAsync(It.IsAny<GetSecretValueRequest>(), It.IsAny<CancellationToken>())).ThrowsAsync(erro);

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => Servico(sm.Object).GetAsync("app", TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains(chave, ex.GetErrorMessages());
    Assert.Same(erro, ex.InnerException);
  }

  // Testa se o registro monta o serviço e mantém o cliente já registrado pela aplicação
  [Fact]
  public void AddTooarkSecretsAws_ShouldRegisterService_KeepingApplicationClient()
  {
    // Arrange
    var proprio = new Mock<IAmazonSecretsManager>().Object;
    var services = new ServiceCollection();
    services.AddSingleton(proprio);

    // Act
    services.AddTooarkSecretsAws(new ConfigurationBuilder().Build());
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<AwsSecretService>(provider.GetRequiredService<ISecretService>());
    Assert.Same(proprio, provider.GetRequiredService<IAmazonSecretsManager>());
  }

  // Testa se opções inválidas impedem o início da aplicação
  [Fact]
  public void AddTooarkSecretsAws_ShouldThrowOnStart_WhenOptionsAreInvalid()
  {
    // Arrange
    var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Secrets:CacheMinutes"] = "-1" }).Build();
    var services = new ServiceCollection().AddTooarkSecretsAws(configuracao);

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Secrets.CacheMinutesInvalid", ex.GetErrorMessages());
  }

  // Testa se a região e o endereço informados num Configure ou PostConfigure à parte, antes ou depois do registro,
  // chegam ao cliente
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public void AddTooarkSecretsAws_WithClientOptionsFromASeparateConfigure_ShouldReachTheClient(bool postConfigure, bool before)
  {
    // Arrange
    static void Cliente(AwsSecretsOptions options)
    {
      options.ServiceUrl = "http://localhost:4566";
      options.Region = "sa-east-1";
    }

    void Informar(IServiceCollection services)
    {
      if (postConfigure)
      {
        services.PostConfigure<AwsSecretsOptions>(Cliente);
      }
      else
      {
        services.Configure<AwsSecretsOptions>(Cliente);
      }
    }

    var services = new ServiceCollection();

    if (before)
    {
      Informar(services);
    }

    services.AddTooarkSecretsAws(new ConfigurationBuilder().Build());

    if (!before)
    {
      Informar(services);
    }

    // Act
    ValidateOnStart(services);
    using var provider = services.BuildServiceProvider();
    var cliente = (AmazonSecretsManagerClient)provider.GetRequiredService<IAmazonSecretsManager>();

    // Assert
    Assert.StartsWith("http://localhost:4566", cliente.Config.ServiceURL);
    Assert.Equal("sa-east-1", cliente.Config.AuthenticationRegion);
  }

  // Testa se um PostConfigure à parte com um endereço inválido impede o início da aplicação
  [Fact]
  public void AddTooarkSecretsAws_WithPostConfigureThatBreaksAValue_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection().AddTooarkSecretsAws(new ConfigurationBuilder().Build());
    services.PostConfigure<AwsSecretsOptions>(options => options.ServiceUrl = "localhost:4566");

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Secrets.Aws.ServiceUrlInvalid;localhost:4566", ex.GetErrorMessages());
  }

  // Testa se, sem host, uma opção inválida falha na primeira injeção do serviço, e não no registro
  [Fact]
  public void AddTooarkSecretsAws_WithInvalidOptionAndWithoutHost_ShouldThrowOnFirstUse()
  {
    // Arrange
    var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Secrets:CacheMinutes"] = "-1" }).Build();
    using var provider = new ServiceCollection().AddTooarkSecretsAws(configuracao).BuildServiceProvider();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<ISecretService>());

    // Assert
    Assert.Contains("Options.Secrets.CacheMinutesInvalid", ex.GetErrorMessages());
  }

  // Testa se as opções nomeadas, que o pacote não usa, ficam fora da conferência
  [Fact]
  public void AddTooarkSecretsAws_WithNamedOptions_ShouldNotValidateThem()
  {
    // Arrange
    var services = new ServiceCollection().AddTooarkSecretsAws(new ConfigurationBuilder().Build());
    services.Configure<AwsSecretsOptions>("outro", options => options.CacheMinutes = -1);
    using var provider = services.BuildServiceProvider();

    // Act
    var outras = provider.GetRequiredService<IOptionsMonitor<AwsSecretsOptions>>().Get("outro");

    // Assert
    Assert.Equal(-1, outras.CacheMinutes);
  }

  // Roda a conferência das opções que o host faz ao subir
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }
}

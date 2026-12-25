using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Exceptions;
using Tooark.Secrets.Interfaces;
using Tooark.Secrets.Vault;
using Tooark.Secrets.Vault.Injections;
using Tooark.Secrets.Vault.Internal;
using Tooark.Secrets.Vault.Options;

namespace Tooark.Tests.Secrets.Vault;

/// <summary>
/// Testes dos segredos no HashiCorp Vault e no OpenBao: cliente, fonte de configuração, serviço e registro.
/// </summary>
public class VaultSecretsTests
{
  // Endereço do cofre falso
  private const string Endereco = "http://cofre.local:8200";

  // Ambiente vazio, para as variáveis da máquina não interferirem
  private static string? SemAmbiente(string _) => null;

  // Cofre com os segredos de um ambiente e de outro, fora do caminho
  private static CofreFalso Cofre()
  {
    var cofre = new CofreFalso();
    cofre.Segredos["arkuest/prod"] = new JsonObject { ["Jwt__Secret"] = "segredo-jwt" };
    cofre.Segredos["arkuest/prod/Storage"] = new JsonObject
    {
      ["SecretKey"] = "chave-s3",
      ["CredentialsJson"] = """{"type":"service_account"}""",
      ["Porta"] = 9000
    };
    cofre.Segredos["arkuest/prod/Storage/Extra"] = new JsonObject { ["Bucket"] = "arquivos" };
    cofre.Segredos["arkuest/prod/OpenId/Entra"] = new JsonObject { ["ClientSecret"] = "segredo-entra" };
    cofre.Segredos["arkuest/homolog"] = new JsonObject { ["Jwt__Secret"] = "de outro ambiente" };

    return cofre;
  }

  // Opções com token e o caminho do ambiente de produção
  private static void ComToken(VaultSecretsOptions opcoes)
  {
    opcoes.Address = Endereco;
    opcoes.Token = "token-raiz";
    opcoes.Path = "arkuest/prod";
  }

  // Monta a configuração só com a fonte do cofre falso
  private static IConfigurationRoot Montar(CofreFalso cofre, Action<VaultSecretsOptions> configurar) =>
    TooarkConfiguration.AddTooarkSecretsVault(new ConfigurationBuilder(), configurar, SemAmbiente, cofre).Build();

  // Cria o serviço sobre o cofre falso
  private static VaultSecretService Servico(CofreFalso cofre, Action<VaultSecretsOptions> configurar)
  {
    var opcoes = new VaultSecretsOptions();
    configurar(opcoes);
    opcoes.Validate();

    return new VaultSecretService(new VaultClient(opcoes, cofre), Microsoft.Extensions.Options.Options.Create(opcoes));
  }

  // Testa se o caminho é percorrido e cada campo vira uma chave, com o JSON como texto
  [Fact]
  public void Configuration_ShouldWalkPathAndMapFields()
  {
    // Arrange
    var cofre = Cofre();

    // Act
    var configuracao = Montar(cofre, ComToken);

    // Assert
    Assert.Equal("segredo-jwt", configuracao["Jwt:Secret"]);
    Assert.Equal("chave-s3", configuracao["Storage:SecretKey"]);
    Assert.Equal("""{"type":"service_account"}""", configuracao["Storage:CredentialsJson"]);
    Assert.Equal("9000", configuracao["Storage:Porta"]);
    Assert.Equal("arquivos", configuracao["Storage:Extra:Bucket"]);
    Assert.Equal("segredo-entra", configuracao["OpenId:Entra:ClientSecret"]);
    Assert.DoesNotContain(configuracao.AsEnumerable(), par => par.Value == "de outro ambiente");
  }

  // Testa se o token e o namespace vão em todas as requisições
  [Fact]
  public void Configuration_ShouldSendTokenAndNamespace()
  {
    // Arrange
    var cofre = Cofre();

    // Act
    Montar(cofre, opcoes =>
    {
      ComToken(opcoes);
      opcoes.Namespace = "arkuest";
    });

    // Assert
    Assert.NotEmpty(cofre.Requisicoes);
    Assert.All(cofre.Requisicoes, requisicao =>
    {
      Assert.Equal("token-raiz", requisicao.Token);
      Assert.Equal("arkuest", requisicao.Namespace);
    });
  }

  // Testa se a falha do cofre impede a aplicação de subir
  [Fact]
  public void Configuration_ShouldThrow_WhenVaultFails()
  {
    // Arrange
    var cofre = Cofre();
    cofre.FalhaForcada = HttpStatusCode.ServiceUnavailable;

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Montar(cofre, ComToken));

    // Assert
    Assert.Contains("Secrets.LoadFailed;Vault", ex.GetErrorMessages());
  }

  // Testa as validações das opções do cofre
  [Theory]
  [InlineData(null, "Token", "t", "arkuest/prod", "Options.Secrets.Vault.AddressNotConfigured")]
  [InlineData("cofre:8200", "Token", "t", "arkuest/prod", "Options.Secrets.Vault.AddressInvalid;cofre:8200")]
  [InlineData("ftp://cofre.local", "Token", "t", "arkuest/prod", "Options.Secrets.Vault.AddressInvalid;ftp://cofre.local")]
  [InlineData("cofre/v1", "Token", "t", "arkuest/prod", "Options.Secrets.Vault.AddressInvalid;cofre/v1")]
  [InlineData(Endereco, "Ldap", "t", "arkuest/prod", "Options.Secrets.Vault.AuthMethodInvalid;Ldap")]
  [InlineData(Endereco, "Token", null, "arkuest/prod", "Options.Secrets.Vault.TokenNotConfigured")]
  [InlineData(Endereco, "AppRole", null, "arkuest/prod", "Options.Secrets.Vault.AppRoleNotConfigured")]
  [InlineData(Endereco, "Kubernetes", null, "arkuest/prod", "Options.Secrets.Vault.KubernetesRoleNotConfigured")]
  [InlineData(Endereco, "Token", "t", null, "Options.Secrets.SourceNotConfigured")]
  public void AddTooarkSecretsVault_ShouldThrow_WhenOptionsAreInvalid(string? endereco, string metodo, string? token, string? caminho, string chave)
  {
    // Arrange
    void Configurar(VaultSecretsOptions opcoes)
    {
      opcoes.Address = endereco;
      opcoes.AuthMethod = metodo;
      opcoes.Token = token;
      opcoes.Path = caminho;
    }

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Montar(Cofre(), Configurar));

    // Assert
    Assert.Contains(chave, ex.GetErrorMessages());
  }

  // Testa a validação do caminho de montagem do KV e da autenticação
  [Theory]
  [InlineData("", null, "Options.Secrets.Vault.MountInvalid;")]
  [InlineData("/", null, "Options.Secrets.Vault.MountInvalid;/")]
  [InlineData("   ", null, "Options.Secrets.Vault.MountInvalid;")]
  [InlineData("kv/../sys", null, "Options.Secrets.Vault.MountInvalid;kv/../sys")]
  [InlineData(".", null, "Options.Secrets.Vault.MountInvalid;.")]
  [InlineData("kv/ /x", null, "Options.Secrets.Vault.MountInvalid;kv/ /x")]
  [InlineData("secret", "", "Options.Secrets.Vault.AuthMountInvalid;")]
  [InlineData("secret", "auth/..", "Options.Secrets.Vault.AuthMountInvalid;auth/..")]
  public void AddTooarkSecretsVault_ShouldThrow_WhenMountIsInvalid(string mount, string? authMount, string chave)
  {
    // Arrange
    void Configurar(VaultSecretsOptions opcoes)
    {
      opcoes.Address = Endereco;
      opcoes.AuthMethod = "Token";
      opcoes.Token = "t";
      opcoes.Path = "arkuest/prod";
      opcoes.Mount = mount;
      opcoes.AuthMount = authMount;
    }

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => Montar(Cofre(), Configurar));

    // Assert
    Assert.Contains(chave, ex.GetErrorMessages());
  }

  // Testa se barras nas pontas do caminho de montagem são aceitas
  [Theory]
  [InlineData("/kv/")]
  [InlineData("apps/kv")]
  public void VaultSecretsOptions_Validate_ShouldAccept_MountWithSlashes(string mount)
  {
    // Arrange
    var opcoes = new VaultSecretsOptions { Address = Endereco, AuthMethod = "Token", Token = "t", Mount = mount, AuthMount = "/k8s-cluster-a/" };

    // Act & Assert
    opcoes.Validate();
  }

  // Testa se o tempo de cada chamada ao cofre aceita as bordas da faixa
  [Theory]
  [InlineData(1)]
  [InlineData(300)]
  public void VaultSecretsOptions_Validate_ShouldAccept_RequestTimeoutAtTheEdges(int segundos)
  {
    // Arrange
    var opcoes = new VaultSecretsOptions { Address = Endereco, Token = "t", RequestTimeoutSeconds = segundos };

    // Act & Assert
    opcoes.Validate();
  }

  // Testa se o tempo de cada chamada fora da faixa impede a aplicação de subir, com a faixa na mensagem
  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(301)]
  public void VaultSecretsOptions_Validate_ShouldReject_RequestTimeoutOutsideTheRange(int segundos)
  {
    // Arrange
    var opcoes = new VaultSecretsOptions { Address = Endereco, Token = "t", RequestTimeoutSeconds = segundos };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(opcoes.Validate);

    // Assert
    Assert.Equal("Options.Secrets.Vault.RequestTimeoutInvalid;1;300", ex.Message);
  }

  // Testa se o tempo de cada chamada vem da seção Secrets, e o padrão é o do HttpClient do .NET
  [Fact]
  public void AddTooarkSecretsVault_ShouldReadTheRequestTimeoutFromTheSection()
  {
    // Arrange
    var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Secrets:Address"] = Endereco,
      ["Secrets:Token"] = "token-raiz",
      ["Secrets:RequestTimeoutSeconds"] = "15"
    }).Build();
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSecretsVault(configuracao);
    using var provider = services.BuildServiceProvider();
    var opcoes = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<VaultSecretsOptions>>().Value;

    // Assert
    Assert.Equal(15, opcoes.RequestTimeoutSeconds);
    Assert.Equal(100, new VaultSecretsOptions().RequestTimeoutSeconds);
  }

  // Testa se endereço, token e namespace ausentes vêm das variáveis do Vault ou do OpenBao, sem passar por cima do informado
  [Fact]
  public void ApplyEnvironment_ShouldFillMissingValues()
  {
    // Arrange
    var ambiente = new Dictionary<string, string?>
    {
      ["BAO_ADDR"] = "http://bao.local:8200",
      ["VAULT_TOKEN"] = "token-do-vault",
      ["BAO_TOKEN"] = "token-do-bao",
      ["VAULT_NAMESPACE"] = "ns-do-ambiente"
    };
    var opcoes = new VaultSecretsOptions { Namespace = "ns-informado" };

    // Act
    opcoes.ApplyEnvironment(nome => ambiente.GetValueOrDefault(nome));

    // Assert
    Assert.Equal("http://bao.local:8200", opcoes.Address);
    Assert.Equal("token-do-vault", opcoes.Token);
    Assert.Equal("ns-informado", opcoes.Namespace);
  }

  // Testa se o serviço lê os campos de um segredo como objeto JSON, e um campo dele
  [Fact]
  public async Task Service_ShouldReadSecretAndField()
  {
    // Arrange
    var servico = Servico(Cofre(), ComToken);

    // Act
    var segredo = await servico.GetAsync("arkuest/prod/OpenId/Entra", TestContext.Current.CancellationToken);
    var campo = await servico.GetFieldAsync("arkuest/prod/Storage", "SecretKey", TestContext.Current.CancellationToken);
    var ausente = await servico.GetAsync("arkuest/prod/Inexistente", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("""{"ClientSecret":"segredo-entra"}""", segredo);
    Assert.Equal("chave-s3", campo);
    Assert.Null(ausente);
  }

  // Testa se o nome com "." ou ".." é recusado sem chamada ao cofre, sem o nome na mensagem: resolvido no endereço, ele
  // sairia do caminho que a aplicação fixou, e até do Mount
  [Theory]
  [InlineData("arkuest/tenants/../prod")]
  [InlineData("arkuest/tenants/../../../../outro/data/x")]
  [InlineData("arkuest/./prod")]
  [InlineData("/arkuest/prod/..")]
  [InlineData("../sys")]
  [InlineData("..")]
  [InlineData(".")]
  public async Task Service_ShouldRefuseTheName_WhenItHasARelativeSegment(string nome)
  {
    // Arrange
    var cofre = Cofre();
    var servico = Servico(cofre, ComToken);

    // Act
    var leitura = await Assert.ThrowsAsync<BadRequestException>(() => servico.GetAsync(nome, TestContext.Current.CancellationToken));
    var campo = await Assert.ThrowsAsync<BadRequestException>(() => servico.GetFieldAsync(nome, "Jwt__Secret", TestContext.Current.CancellationToken));

    // Assert
    Assert.Equal(["Secrets.NameInvalid"], leitura.GetErrorMessages());
    Assert.Equal(["Secrets.NameInvalid"], campo.GetErrorMessages());
    Assert.Empty(cofre.Requisicoes);
  }

  // Testa se o ponto dentro do trecho, as barras nas pontas e a barra repetida continuam aceitos
  [Theory]
  [InlineData("arkuest/app.config")]
  [InlineData("arkuest/..oculto")]
  [InlineData("arkuest/v1..v2")]
  [InlineData("arkuest/...")]
  [InlineData("/arkuest//prod/")]
  public async Task Service_ShouldAcceptTheName_WhenTheDotsArePartOfIt(string nome)
  {
    // Arrange
    var cofre = Cofre();
    cofre.Segredos[nome.Trim('/').Replace("//", "/")] = new JsonObject { ["Chave"] = "valor" };
    var servico = Servico(cofre, ComToken);

    // Act
    var valor = await servico.GetFieldAsync(nome, "Chave", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("valor", valor);
  }

  // Testa se o AppRole faz login no primeiro uso e de novo quando o token é revogado
  [Fact]
  public async Task Service_ShouldLoginWithAppRole_AndLoginAgainWhenTokenIsRevoked()
  {
    // Arrange
    var cofre = Cofre();
    var servico = Servico(cofre, opcoes =>
    {
      opcoes.Address = Endereco;
      opcoes.AuthMethod = "AppRole";
      opcoes.RoleId = "role-arkuest";
      opcoes.SecretId = "secret-arkuest";
      opcoes.CacheMinutes = 0;
    });

    // Act
    var primeira = await servico.GetFieldAsync("arkuest/prod/Storage", "SecretKey", TestContext.Current.CancellationToken);
    cofre.TokensValidos.Remove("token-login-1");
    var segunda = await servico.GetFieldAsync("arkuest/prod/Storage", "SecretKey", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("chave-s3", primeira);
    Assert.Equal("chave-s3", segunda);
    Assert.Equal(2, cofre.Logins);
  }

  // Testa se o Kubernetes faz login com o token da conta de serviço do pod
  [Fact]
  public async Task Service_ShouldLoginWithKubernetesServiceAccountToken()
  {
    // Arrange
    var arquivo = Path.GetTempFileName();
    await File.WriteAllTextAsync(arquivo, "jwt-do-pod\n", TestContext.Current.CancellationToken);

    try
    {
      var cofre = Cofre();
      var servico = Servico(cofre, opcoes =>
      {
        opcoes.Address = Endereco;
        opcoes.AuthMethod = "kubernetes";
        opcoes.Role = "arkuest";
        opcoes.KubernetesTokenPath = arquivo;
      });

      // Act
      var valor = await servico.GetFieldAsync("arkuest/prod/Storage", "SecretKey", TestContext.Current.CancellationToken);

      // Assert
      Assert.Equal("chave-s3", valor);
      Assert.Equal(1, cofre.Logins);
    }
    finally
    {
      File.Delete(arquivo);
    }
  }

  // Testa as falhas de autenticação e de acesso
  [Theory]
  [InlineData("AppRole", "Secrets.Vault.LoginFailed")]
  [InlineData("Kubernetes", "Secrets.Vault.KubernetesTokenNotFound")]
  [InlineData("Token", "Secrets.AccessDenied")]
  public async Task Service_ShouldThrow_WhenAuthenticationFails(string metodo, string chave)
  {
    // Arrange
    var cofre = Cofre();
    var servico = Servico(cofre, opcoes =>
    {
      opcoes.Address = Endereco;
      opcoes.AuthMethod = metodo;
      opcoes.Token = "token-revogado";
      opcoes.RoleId = "role-arkuest";
      opcoes.SecretId = "secret-errado";
      opcoes.Role = "arkuest";
      opcoes.KubernetesTokenPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.token");
    });

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.GetAsync("arkuest/prod", TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains(ex.GetErrorMessages(), mensagem => mensagem.StartsWith(chave, StringComparison.Ordinal));
    Assert.Equal(0, cofre.Logins);
  }

  // Testa se a falha do cofre vira erro do Tooark
  [Fact]
  public async Task Service_ShouldThrow_WhenVaultFails()
  {
    // Arrange
    var cofre = Cofre();
    cofre.FalhaForcada = HttpStatusCode.InternalServerError;
    var servico = Servico(cofre, ComToken);

    // Act
    var ex = await Assert.ThrowsAsync<InternalServerErrorException>(() => servico.GetAsync("arkuest/prod", TestContext.Current.CancellationToken));

    // Assert
    Assert.Contains("Secrets.OperationFailed", ex.GetErrorMessages());
  }

  // Testa se o registro monta o serviço com as opções da seção Secrets
  [Fact]
  public void AddTooarkSecretsVault_ShouldRegisterService()
  {
    // Arrange
    var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Secrets:Address"] = Endereco,
      ["Secrets:Token"] = "token-raiz"
    }).Build();
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSecretsVault(configuracao);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<VaultSecretService>(provider.GetRequiredService<ISecretService>());
  }

  // Testa se o serviço criado direto, sem o registro, valida as opções e falha com a chave de mensagem
  [Theory]
  [InlineData(null, "token-raiz", "Options.Secrets.Vault.AddressNotConfigured")]
  [InlineData(Endereco, null, "Options.Secrets.Vault.TokenNotConfigured")]
  public void Service_ShouldValidateOptions_WhenCreatedDirectly(string? endereco, string? token, string chave)
  {
    // Arrange
    var opcoes = Microsoft.Extensions.Options.Options.Create(new VaultSecretsOptions { Address = endereco, Token = token });

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => new VaultSecretService(opcoes));

    // Assert
    Assert.Contains(chave, ex.GetErrorMessages());
  }

  // Testa se o serviço criado direto recusa opções nulas
  [Fact]
  public void Service_ShouldThrow_WhenOptionsAreNull()
  {
    // Arrange & Act
    var ex = Assert.Throws<ArgumentNullException>(() => new VaultSecretService(null!));

    // Assert
    Assert.Equal("options", ex.ParamName);
  }

  // Handler que registra o descarte e recusa qualquer chamada
  private sealed class HandlerDescartavel : HttpMessageHandler
  {
    public bool Descartado { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
      throw new InvalidOperationException("O handler não deveria ser chamado");

    protected override void Dispose(bool disposing)
    {
      Descartado = true;
      base.Dispose(disposing);
    }
  }

  // Opções com token, prontas para o serviço
  private static Microsoft.Extensions.Options.IOptions<VaultSecretsOptions> OpcoesComToken()
  {
    var opcoes = new VaultSecretsOptions();
    ComToken(opcoes);

    return Microsoft.Extensions.Options.Options.Create(opcoes);
  }

  // Testa se o construtor com handler manda as chamadas ao cofre pelo handler da aplicação
  [Fact]
  public async Task Service_ShouldSendCallsThroughTheHandlerOfTheApplication()
  {
    // Arrange
    var cofre = Cofre();
    using var servico = new VaultSecretService(cofre, OpcoesComToken());

    // Act
    var valor = await servico.GetFieldAsync("arkuest/prod/Storage", "SecretKey", TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("chave-s3", valor);
    Assert.Contains(cofre.Requisicoes, requisicao => requisicao.Caminho == "/v1/secret/data/arkuest/prod/Storage");
  }

  // Testa se o handler da aplicação não é descartado junto com o serviço
  [Fact]
  public void Service_ShouldNotDisposeTheHandlerOfTheApplication()
  {
    // Arrange
    using var handler = new HandlerDescartavel();
    var servico = new VaultSecretService(handler, OpcoesComToken());

    // Act
    servico.Dispose();

    // Assert
    Assert.False(handler.Descartado);
  }

  // Testa se o construtor com handler recusa o handler nulo
  [Fact]
  public void Service_ShouldThrow_WhenHandlerIsNull()
  {
    // Arrange & Act
    var ex = Assert.Throws<ArgumentNullException>(() => new VaultSecretService((HttpMessageHandler)null!, OpcoesComToken()));

    // Assert
    Assert.Equal("handler", ex.ParamName);
  }

  // Testa se o construtor só com as opções continua aceitando o relógio nulo, sem ambiguidade com o do handler
  [Fact]
  public void Service_ShouldKeepTheOptionsConstructor()
  {
    // Arrange & Act
    using var servico = new VaultSecretService(OpcoesComToken(), null);

    // Assert
    Assert.NotNull(servico);
  }

  // Testa se o registro ignora um HttpMessageHandler que a aplicação registrou para outro fim
  [Fact]
  public async Task AddTooarkSecretsVault_ShouldIgnoreARegisteredHandler()
  {
    // Arrange
    var controle = Cofre();
    var registrado = Cofre();
    var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Secrets:Address"] = Endereco,
      ["Secrets:Token"] = "token-raiz"
    }).Build();
    var services = new ServiceCollection();
    services.AddSingleton<HttpMessageHandler>(registrado);
    services.AddTooarkSecretsVault(configuracao);
    using var provider = services.BuildServiceProvider();
    using var cancelado = new CancellationTokenSource();
    await cancelado.CancelAsync();

    // Act
    // Pelo handler, o pedido chega ao cofre falso mesmo cancelado; o handler padrão o descarta antes de sair
    using (var direto = new VaultSecretService(controle, OpcoesComToken()))
    {
      await Record.ExceptionAsync(() => direto.GetAsync("arkuest/prod", cancelado.Token));
    }

    var ex = await Record.ExceptionAsync(() => provider.GetRequiredService<ISecretService>().GetAsync("arkuest/prod", cancelado.Token));

    // Assert
    Assert.NotEmpty(controle.Requisicoes);
    Assert.IsAssignableFrom<OperationCanceledException>(ex);
    Assert.Empty(registrado.Requisicoes);
  }

  // Testa se a fonte de configuração com handler carrega os segredos pelas chamadas ao handler da aplicação
  [Fact]
  public void AddTooarkSecretsVault_ShouldLoadThroughTheHandlerOfTheApplication()
  {
    // Arrange
    var cofre = Cofre();

    // Act
    var configuracao = new ConfigurationBuilder().AddTooarkSecretsVault(cofre, ComToken).Build();

    // Assert
    Assert.Equal("segredo-jwt", configuracao["Jwt:Secret"]);
    Assert.Equal("chave-s3", configuracao["Storage:SecretKey"]);
    Assert.Contains(cofre.Requisicoes, requisicao => requisicao.Caminho == "/v1/secret/data/arkuest/prod");
  }

  // Testa se a fonte de configuração não descarta o handler da aplicação depois da carga
  [Fact]
  public void AddTooarkSecretsVault_ShouldNotDisposeTheHandlerAfterTheLoad()
  {
    // Arrange
    using var handler = new HandlerDescartavel();

    // Act
    // A carga falha no handler que recusa as chamadas; com a fonte opcional, a configuração é montada mesmo assim
    new ConfigurationBuilder().AddTooarkSecretsVault(handler, opcoes =>
    {
      ComToken(opcoes);
      opcoes.Optional = true;
    }).Build();

    // Assert
    Assert.False(handler.Descartado);
  }

  // Testa se a fonte de configuração com handler recusa o builder e o handler nulos
  [Fact]
  public void AddTooarkSecretsVault_ShouldThrow_WhenTheBuilderOrTheHandlerIsNull()
  {
    // Arrange
    var cofre = Cofre();

    // Act
    var semBuilder = Assert.Throws<ArgumentNullException>(() => TooarkConfiguration.AddTooarkSecretsVault(null!, cofre, ComToken));
    var semHandler = Assert.Throws<ArgumentNullException>(() => new ConfigurationBuilder().AddTooarkSecretsVault((HttpMessageHandler)null!, ComToken));

    // Assert
    Assert.Equal(("builder", "handler"), (semBuilder.ParamName, semHandler.ParamName));
  }

  // Testa se a chamada com um argumento só continua indo para a sobrecarga sem handler, sem ambiguidade
  [Fact]
  public void AddTooarkSecretsVault_ShouldKeepTheCallWithOneArgument()
  {
    // Arrange
    var builder = new ConfigurationBuilder();

    // Act
    // Só compila se a chamada não for ambígua; falha nas opções (sem endereço ou sem caminho), e não no handler
    var ex = Record.Exception(() => builder.AddTooarkSecretsVault(null));

    // Assert
    Assert.IsType<InternalServerErrorException>(ex);
  }

  // Testa se o handler padrão recicla as conexões a cada 5 minutos, para a troca de DNS do cofre valer
  [Fact]
  public void CreateDefaultHandler_ShouldLimitTheConnectionLifetime()
  {
    // Arrange & Act
    using var handler = VaultClient.CreateDefaultHandler();

    // Assert
    var sockets = Assert.IsType<SocketsHttpHandler>(handler);
    Assert.Equal(TimeSpan.FromMinutes(5), sockets.PooledConnectionLifetime);
  }

  // Testa se o token informado só num Configure ou PostConfigure à parte, antes ou depois do registro, deixa a
  // aplicação subir e chega ao serviço; na 5.0.0, o registro falhava com Options.Secrets.Vault.TokenNotConfigured
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public void AddTooarkSecretsVault_WithTokenFromASeparateConfigure_ShouldStart(bool postConfigure, bool before)
  {
    // Arrange
    void Informar(IServiceCollection services)
    {
      if (postConfigure)
      {
        services.PostConfigure<VaultSecretsOptions>(options => options.Token = "token-do-cofre");
      }
      else
      {
        services.Configure<VaultSecretsOptions>(options => options.Token = "token-do-cofre");
      }
    }

    var configuracao = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?> { ["Secrets:Address"] = Endereco })
      .Build();
    var services = new ServiceCollection();

    if (before)
    {
      Informar(services);
    }

    services.AddTooarkSecretsVault(configuracao);

    if (!before)
    {
      Informar(services);
    }

    // Act
    ValidateOnStart(services);
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<VaultSecretService>(provider.GetRequiredService<ISecretService>());
    Assert.Equal("token-do-cofre", provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<VaultSecretsOptions>>().Value.Token);
  }

  // Testa se a credencial ausente nas opções finais impede o início da aplicação, e não falha mais no registro
  [Fact]
  public void AddTooarkSecretsVault_WithoutToken_ShouldThrowOnStart()
  {
    // Arrange
    var configuracao = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?> { ["Secrets:Address"] = Endereco })
      .Build();
    var services = new ServiceCollection();

    // Act
    services.AddTooarkSecretsVault(configuracao);
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Secrets.Vault.TokenNotConfigured", ex.GetErrorMessages());
  }

  // Testa se um PostConfigure à parte que quebra um valor impede o início da aplicação
  [Fact]
  public void AddTooarkSecretsVault_WithPostConfigureThatBreaksAValue_ShouldThrowOnStart()
  {
    // Arrange
    var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Secrets:Address"] = Endereco,
      ["Secrets:Token"] = "token-raiz"
    }).Build();
    var services = new ServiceCollection();
    services.AddTooarkSecretsVault(configuracao);
    services.PostConfigure<VaultSecretsOptions>(options => options.AuthMethod = "ldap");

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Secrets.Vault.AuthMethodInvalid;ldap", ex.GetErrorMessages());
  }

  // Testa se, sem host, a credencial ausente falha na primeira injeção do serviço, e não no registro
  [Fact]
  public void AddTooarkSecretsVault_WithoutTokenAndWithoutHost_ShouldThrowOnFirstUse()
  {
    // Arrange
    var configuracao = new ConfigurationBuilder()
      .AddInMemoryCollection(new Dictionary<string, string?> { ["Secrets:Address"] = Endereco })
      .Build();
    using var provider = new ServiceCollection().AddTooarkSecretsVault(configuracao).BuildServiceProvider();

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<ISecretService>());

    // Assert
    Assert.Contains("Options.Secrets.Vault.TokenNotConfigured", ex.GetErrorMessages());
  }

  // Roda a conferência das opções que o host faz ao subir
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<Microsoft.Extensions.Options.IStartupValidator>().Validate();
  }
}

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.Injections;
using Tooark.Securities.Interfaces;
using Tooark.Securities.Options;

namespace Tooark.Tests.Securities.Injections;

/// <summary>
/// Testes da recarga da configuração depois do início nas opções da criptografia e do JWT: o valor conferido no início
/// fica congelado em cada container, a recarga não chega ao <c>IOptions</c>, ao <c>IOptionsMonitor</c> nem a um serviço
/// criado depois, e nunca lança a exceção dentro do aviso de mudança, nem por uma chave inválida nem por uma chave
/// desconhecida na seção.
/// </summary>
public class TooarkDependencyInjectionSecuritiesReloadTests
{
  #region Helpers

  /// <summary>
  /// Monta a configuração com uma fonte em memória que a aplicação troca e recarrega, como um arquivo com
  /// <c>reloadOnChange</c> ou um cofre lido de tempos em tempos.
  /// </summary>
  /// <param name="values">Valores da configuração.</param>
  /// <returns>A configuração e a fonte em memória.</returns>
  private static (IConfigurationRoot Root, MemoryConfigurationProvider Source) Reloadable(Dictionary<string, string?> values)
  {
    var root = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    return (root, root.Providers.OfType<MemoryConfigurationProvider>().Single());
  }

  /// <summary>
  /// A configuração da criptografia de chave única.
  /// </summary>
  /// <returns>A configuração e a fonte em memória.</returns>
  private static (IConfigurationRoot Root, MemoryConfigurationProvider Source) Cryptography() => Reloadable(new()
  {
    [$"{CryptographyOptions.Section}:Algorithm"] = "GCM",
    [$"{CryptographyOptions.Section}:SecretBase64"] = CryptographyTestKeys.FromText("chave-do-inicio")
  });

  /// <summary>
  /// A configuração do JWT com chave simétrica.
  /// </summary>
  /// <returns>A configuração e a fonte em memória.</returns>
  private static (IConfigurationRoot Root, MemoryConfigurationProvider Source) Jwt() => Reloadable(new()
  {
    [$"{JwtOptions.Section}:Algorithm"] = "HS256",
    [$"{JwtOptions.Section}:Secret"] = "secret-test-1234567890-ABCDEFGHIJ",
    [$"{JwtOptions.Section}:Issuer"] = "TestIssuer",
    [$"{JwtOptions.Section}:Audience"] = "TestAudience"
  });

  /// <summary>
  /// Executa a conferência do início da aplicação, como o host faz.
  /// </summary>
  /// <param name="provider">O container.</param>
  private static void ValidateOnStart(IServiceProvider provider) => provider.GetRequiredService<IStartupValidator>().Validate();

  #endregion

  #region Cryptography

  // Testa se uma recarga com uma chave inválida, depois do início, não lança a exceção dentro do aviso de mudança: o
  // serviço já criado segue com a chave do início, como na 5.0.0
  [Fact]
  public void AddTooarkCryptography_WithAnInvalidKeyReloadedAfterTheStart_ShouldNotThrowFromTheReload()
  {
    // Arrange
    var (root, source) = Cryptography();
    var services = new ServiceCollection();
    services.AddTooarkCryptography(root);
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);
    var cryptography = provider.GetRequiredService<ICryptographyService>();
    var encrypted = cryptography.Encrypt("payload");

    // Act
    source.Set($"{CryptographyOptions.Section}:SecretBase64", "AAAA");
    var exception = Record.Exception(root.Reload);

    // Assert
    Assert.Null(exception);
    Assert.Equal("payload", provider.GetRequiredService<ICryptographyService>().Decrypt(encrypted));
  }

  // Testa se chaves identificadas que chegam por uma recarga, no modo de chave única, não lançam a exceção dentro do
  // aviso de mudança: o modo foi decidido no registro, e a troca de modo pede reinício
  [Fact]
  public void AddTooarkCryptography_WithKeysReloadedInSingleKeyMode_ShouldNotThrowFromTheReload()
  {
    // Arrange
    var (root, source) = Cryptography();
    var services = new ServiceCollection();
    services.AddTooarkCryptography(root);
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set($"{CryptographyOptions.Section}:CurrentKeyId", "k1");
    source.Set($"{CryptographyOptions.Section}:Keys:k1", CryptographyTestKeys.FromText("chave-nova"));
    var exception = Record.Exception(root.Reload);

    // Assert
    Assert.Null(exception);
    Assert.IsType<global::Tooark.Securities.CryptographyService>(provider.GetRequiredService<ICryptographyService>());
  }

  // Testa se uma chave válida recarregada depois do início não chega às opções: o IOptions e o IOptionsMonitor seguem
  // com a chave conferida no início, e a rotação pede reinício
  [Fact]
  public void AddTooarkCryptography_WithAValidKeyReloadedAfterTheStart_ShouldKeepTheStartKey()
  {
    // Arrange
    var (root, source) = Cryptography();
    var services = new ServiceCollection();
    services.AddTooarkCryptography(root);
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);
    var started = CryptographyTestKeys.FromText("chave-do-inicio");

    // Act
    source.Set($"{CryptographyOptions.Section}:SecretBase64", CryptographyTestKeys.FromText("chave-rotacionada"));
    root.Reload();

    // Assert
    Assert.Equal(started, provider.GetRequiredService<IOptionsMonitor<CryptographyOptions>>().CurrentValue.SecretBase64);
    Assert.Equal(started, provider.GetRequiredService<IOptions<CryptographyOptions>>().Value.SecretBase64);
  }

  // Testa se uma chave inválida recarregada entre o início e a primeira injeção do serviço não chega a ele: o serviço
  // criado depois usa a chave conferida no início, em vez de falhar na criação
  [Fact]
  public void AddTooarkCryptography_WithAnInvalidKeyReloadedBeforeTheFirstInjection_ShouldUseTheStartKey()
  {
    // Arrange
    var (root, source) = Cryptography();
    var services = new ServiceCollection();
    services.AddTooarkCryptography(root);
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set($"{CryptographyOptions.Section}:SecretBase64", "AAAA");
    root.Reload();
    var cryptography = provider.GetRequiredService<ICryptographyService>();

    // Assert
    Assert.Equal("payload", cryptography.Decrypt(cryptography.Encrypt("payload")));
  }

  // Testa se cada container tem a própria conferência: um container novo, montado depois de uma recarga com chave
  // inválida, não sobe, mesmo que o anterior tenha subido
  [Fact]
  public void AddTooarkCryptography_WithANewContainerAfterAnInvalidReload_ShouldThrowOnStart()
  {
    // Arrange
    var (root, source) = Cryptography();
    var services = new ServiceCollection();
    services.AddTooarkCryptography(root);
    using var first = services.BuildServiceProvider();
    ValidateOnStart(first);
    source.Set($"{CryptographyOptions.Section}:SecretBase64", "AAAA");
    root.Reload();
    using var second = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(second));

    // Assert
    Assert.Equal("Options.Cryptography.SecretBase64InvalidSize", exception.Message);
  }

  // Testa se, sem host, a chave inválida continua falhando na primeira injeção do serviço: a conferência ainda não
  // passou
  [Fact]
  public void AddTooarkCryptography_WithAnInvalidKeyAndWithoutHost_ShouldThrowOnTheFirstInjection()
  {
    // Arrange
    var (root, source) = Cryptography();
    source.Set($"{CryptographyOptions.Section}:SecretBase64", "AAAA");
    var services = new ServiceCollection();
    services.AddTooarkCryptography(root);
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(provider.GetRequiredService<ICryptographyService>);

    // Assert
    Assert.Equal("Options.Cryptography.SecretBase64InvalidSize", exception.Message);
  }

  #endregion

  #region JWT

  // Testa se uma recarga com uma chave curta do JWT, depois do início, não lança a exceção dentro do aviso de mudança, e
  // se o IOptionsMonitor segue com a chave conferida no início
  [Fact]
  public void AddTooarkJwtToken_WithAnInvalidSecretReloadedAfterTheStart_ShouldNotThrowFromTheReload()
  {
    // Arrange
    var (root, source) = Jwt();
    var services = new ServiceCollection();
    services.AddTooarkJwtToken(root);
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);
    _ = provider.GetRequiredService<IJwtTokenService>();

    // Act
    source.Set($"{JwtOptions.Section}:Secret", "curto");
    var exception = Record.Exception(root.Reload);

    // Assert
    Assert.Null(exception);
    Assert.Equal("secret-test-1234567890-ABCDEFGHIJ", provider.GetRequiredService<IOptionsMonitor<JwtOptions>>().CurrentValue.Secret);
  }

  // Testa se uma recarga com uma chave desconhecida na seção do JWT não lança a exceção da leitura estrita dentro do aviso
  // de mudança, com e sem o Configure da aplicação sobre a mesma seção
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void AddTooarkJwtToken_WithAnUnknownKeyReloadedAfterTheStart_ShouldNotThrowFromTheReload(bool appConfigure)
  {
    // Arrange
    var (root, source) = Jwt();
    var services = new ServiceCollection();
    services.AddTooarkJwtToken(root);

    if (appConfigure)
    {
      services.Configure<JwtOptions>(root.GetSection(JwtOptions.Section));
    }

    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set($"{JwtOptions.Section}:Desconhecida", "valor");
    var exception = Record.Exception(root.Reload);

    // Assert
    Assert.Null(exception);
    Assert.Equal("TestIssuer", provider.GetRequiredService<IOptionsMonitor<JwtOptions>>().CurrentValue.Issuer);
  }

  // Testa se uma recarga sem chave de validação, depois do início, não lança a exceção do esquema Bearer dentro do
  // aviso de mudança
  [Fact]
  public void AddTooarkJwtBearer_WithTheKeyRemovedByAReloadAfterTheStart_ShouldNotThrowFromTheReload()
  {
    // Arrange
    var (root, source) = Jwt();
    var services = new ServiceCollection();
    services.AddTooarkJwtBearer(root);
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set($"{JwtOptions.Section}:Secret", null);
    var exception = Record.Exception(root.Reload);

    // Assert
    Assert.Null(exception);
  }

  // Testa se a chave curta do JWT continua impedindo o início, antes de qualquer recarga
  [Fact]
  public void AddTooarkJwtToken_WithAnInvalidSecretOnStart_ShouldStillThrowOnStart()
  {
    // Arrange
    var (root, source) = Jwt();
    source.Set($"{JwtOptions.Section}:Secret", "curto");
    var services = new ServiceCollection();
    services.AddTooarkJwtToken(root);
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(provider));

    // Assert
    Assert.StartsWith("Options.Jwt.SecretTooShort", exception.Message);
  }

  #endregion
}

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Caching.Distributed.Injections;
using Tooark.Caching.Distributed.Options;
using Tooark.Caching.Injections;
using Tooark.Exceptions;
using Tooark.Http.Injections;
using Tooark.Http.Options;
using Tooark.Storage.Aws.Injections;
using Tooark.Storage.Aws.Options;

namespace Tooark.Tests.Configuration;

/// <summary>
/// Testes da recarga da configuração depois do início nos pacotes que conferem as opções finais no início
/// (<c>OptionsOnStart</c> e o nível distribuído do cache).
/// </summary>
/// <remarks>
/// O primeiro valor montado e conferido fica congelado em cada container: a recarga não chega ao <c>IOptions</c>, ao
/// <c>IOptionsMonitor</c> nem a um serviço criado depois, nem monta as opções de novo. Assim, ela nunca lança a exceção
/// dentro do aviso de mudança da configuração, nem por uma conferência nem pela leitura estrita da seção, e um serviço
/// criado horas depois do início usa o valor conferido, e não o daquele momento.
/// </remarks>
public class OptionsOnStartReloadTests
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
  /// A configuração do storage da AWS com credencial.
  /// </summary>
  /// <returns>A configuração e a fonte em memória.</returns>
  private static (IConfigurationRoot Root, MemoryConfigurationProvider Source) Storage() => Reloadable(new()
  {
    ["Storage:Bucket"] = "tooark",
    ["Storage:Region"] = "sa-east-1",
    ["Storage:AccessKey"] = "AKIAEXEMPLO",
    ["Storage:SecretKey"] = "segredo"
  });

  /// <summary>
  /// Registra o storage da AWS e o <c>Configure</c> da aplicação sobre a mesma seção, que avisa o monitor a cada
  /// recarga.
  /// </summary>
  /// <param name="root">A configuração.</param>
  /// <returns>A coleção de serviços.</returns>
  private static ServiceCollection StorageWithAppConfigure(IConfigurationRoot root)
  {
    var services = new ServiceCollection();
    services.AddTooarkStorageAws(root);
    services.Configure<AwsStorageOptions>(root.GetSection("Storage"));

    return services;
  }

  /// <summary>
  /// Executa a conferência do início da aplicação, como o host faz.
  /// </summary>
  /// <param name="provider">O container.</param>
  private static void ValidateOnStart(IServiceProvider provider) => provider.GetRequiredService<IStartupValidator>().Validate();

  #endregion

  #region Storage

  // Testa se uma recarga que deixa a credencial incompleta, e depois uma válida, não lançam a exceção dentro do aviso de
  // mudança, e se o IOptions e o IOptionsMonitor seguem com o valor conferido no início, a mesma instância
  [Fact]
  public void AddTooarkStorageAws_WithReloadsAfterTheStart_ShouldNotThrowAndKeepTheStartValue()
  {
    // Arrange
    var (root, source) = Storage();
    using var provider = StorageWithAppConfigure(root).BuildServiceProvider();
    ValidateOnStart(provider);
    var monitor = provider.GetRequiredService<IOptionsMonitor<AwsStorageOptions>>();
    var started = monitor.CurrentValue;

    // Act
    source.Set("Storage:SecretKey", null);
    var invalid = Record.Exception(root.Reload);
    source.Set("Storage:SecretKey", "segredo-novo");
    source.Set("Storage:Bucket", "outro");
    var valid = Record.Exception(root.Reload);

    // Assert
    Assert.Null(invalid);
    Assert.Null(valid);
    Assert.Same(started, monitor.CurrentValue);
    Assert.Same(started, provider.GetRequiredService<IOptions<AwsStorageOptions>>().Value);
    Assert.Equal("tooark", started.Bucket);
    Assert.Equal("segredo", started.SecretKey);
  }

  // Testa se uma recarga entre o início e a primeira leitura não chega às opções: o serviço criado depois lê o valor
  // conferido no início, e não um valor sem conferência
  [Fact]
  public void AddTooarkStorageAws_WithAReloadBeforeTheFirstRead_ShouldReadTheStartValue()
  {
    // Arrange
    var (root, source) = Storage();
    var services = new ServiceCollection();
    services.AddTooarkStorageAws(root);
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set("Storage:SecretKey", null);
    source.Set("Storage:Bucket", "outro");
    root.Reload();
    var options = provider.GetRequiredService<IOptions<AwsStorageOptions>>().Value;

    // Assert
    Assert.Equal("tooark", options.Bucket);
    Assert.Equal("segredo", options.SecretKey);
  }

  // Testa se uma recarga com uma chave desconhecida na seção, com o Configure da aplicação avisando o monitor, não lança
  // a exceção da leitura estrita dentro do aviso de mudança: as opções não são montadas de novo
  [Fact]
  public void AddTooarkStorageAws_WithAnUnknownKeyReloadedAfterTheStart_ShouldNotThrowFromTheReload()
  {
    // Arrange
    var (root, source) = Storage();
    using var provider = StorageWithAppConfigure(root).BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set("Storage:Desconhecida", "valor");
    var exception = Record.Exception(root.Reload);

    // Assert
    Assert.Null(exception);
    Assert.Equal("tooark", provider.GetRequiredService<IOptionsMonitor<AwsStorageOptions>>().CurrentValue.Bucket);
  }

  // Testa se cada container tem a própria conferência e o próprio valor: um container novo, montado depois de uma
  // recarga inválida, não sobe, mesmo que o anterior tenha subido
  [Fact]
  public void AddTooarkStorageAws_WithANewContainerAfterAnInvalidReload_ShouldThrowOnStart()
  {
    // Arrange
    var (root, source) = Storage();
    var services = StorageWithAppConfigure(root);
    using var first = services.BuildServiceProvider();
    ValidateOnStart(first);
    source.Set("Storage:SecretKey", null);
    root.Reload();
    using var second = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(second));

    // Assert
    Assert.Equal("Options.Storage.Aws.CredentialsIncomplete", exception.Message);
  }

  // Testa se, sem host, a opção inválida falha na primeira leitura e de novo na seguinte: uma montagem que falha não
  // fica guardada
  [Fact]
  public void AddTooarkStorageAws_WithAnInvalidValueAndWithoutHost_ShouldThrowOnEveryRead()
  {
    // Arrange
    var (root, source) = Storage();
    source.Set("Storage:SecretKey", null);
    using var provider = StorageWithAppConfigure(root).BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<AwsStorageOptions>>();

    // Act
    var first = Assert.Throws<InternalServerErrorException>(() => options.Value);
    var second = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IOptionsMonitor<AwsStorageOptions>>().CurrentValue);

    // Assert
    Assert.Equal("Options.Storage.Aws.CredentialsIncomplete", first.Message);
    Assert.Equal("Options.Storage.Aws.CredentialsIncomplete", second.Message);
  }

  // Testa se, sem host, a aplicação que chama o IStartupValidator logo depois de montar o container recebe a falha ali,
  // antes do primeiro uso, como o host faria
  [Fact]
  public void AddTooarkStorageAws_WithAnInvalidValueAndTheStartupValidatorWithoutHost_ShouldThrowBeforeTheFirstUse()
  {
    // Arrange
    var (root, source) = Storage();
    source.Set("Storage:SecretKey", null);
    var services = new ServiceCollection();
    services.AddTooarkStorageAws(root);
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetService<IStartupValidator>()?.Validate());

    // Assert
    Assert.Equal("Options.Storage.Aws.CredentialsIncomplete", exception.Message);
  }

  #endregion

  #region Http

  // Testa se a recarga que muda uma opção decidida no registro não lança a exceção dentro do aviso de mudança, e se o
  // cliente seguinte sai da fábrica
  [Fact]
  public void AddTooarkHttpClient_WithARegistrationOnlyOptionReloadedAfterTheStart_ShouldNotThrowFromTheReload()
  {
    // Arrange
    var (root, source) = Reloadable(new()
    {
      [$"{HttpClientOptions.Section}:BaseAddress"] = "https://api.tooark.com/"
    });

    var services = new ServiceCollection();
    services.AddTooarkHttpClient(root);
    services.Configure<HttpClientOptions>(root.GetSection(HttpClientOptions.Section));
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set($"{HttpClientOptions.Section}:Resilience", "false");
    var exception = Record.Exception(root.Reload);
    var client = Record.Exception(() => provider.GetRequiredService<IHttpClientFactory>().CreateClient(global::Tooark.Http.HttpClientService.ClientName));

    // Assert
    Assert.Null(exception);
    Assert.Null(client);
  }

  // Testa se o cliente criado depois de uma recarga do endereço base e de um tempo limite inválido usa o endereço
  // conferido no início, sem falhar: o cliente lê as opções uma vez, na subida
  [Fact]
  public void AddTooarkHttpClient_WithTheBaseAddressReloadedAfterTheStart_ShouldKeepTheStartAddress()
  {
    // Arrange
    var (root, source) = Reloadable(new()
    {
      [$"{HttpClientOptions.Section}:BaseAddress"] = "https://api.tooark.com/",
      [$"{HttpClientOptions.Section}:Resilience"] = "false"
    });

    var services = new ServiceCollection();
    services.AddTooarkHttpClient(root);
    services.Configure<HttpClientOptions>(root.GetSection(HttpClientOptions.Section));
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set($"{HttpClientOptions.Section}:BaseAddress", "https://outro.tooark.com/");
    source.Set($"{HttpClientOptions.Section}:TotalTimeoutSeconds", "0");
    root.Reload();
    using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(global::Tooark.Http.HttpClientService.ClientName);

    // Assert
    Assert.Equal(new Uri("https://api.tooark.com/"), client.BaseAddress);
  }

  // Testa se o cliente com nome criado depois de uma recarga, sem o Configure da aplicação, usa o endereço conferido no
  // início, e não o da configuração daquele momento
  [Fact]
  public void AddTooarkNamedHttpClient_WithTheBaseAddressReloadedBeforeTheFirstClient_ShouldKeepTheStartAddress()
  {
    // Arrange
    var (root, source) = Reloadable(new()
    {
      [$"{HttpClientOptions.NamedSection}:pedidos:BaseAddress"] = "https://pedidos.tooark.com/"
    });

    var services = new ServiceCollection();
    services.AddTooarkNamedHttpClient("pedidos", root);
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set($"{HttpClientOptions.NamedSection}:pedidos:BaseAddress", "https://outro.tooark.com/");
    root.Reload();
    using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("pedidos");

    // Assert
    Assert.Equal(new Uri("https://pedidos.tooark.com/"), client.BaseAddress);
  }

  #endregion

  #region Distributed cache

  // Testa se uma recarga sem a ConnectionString, depois do início, não lança a exceção do nível distribuído dentro do
  // aviso de mudança, e se as opções seguem com a ConnectionString conferida no início
  [Fact]
  public void AddTooarkCacheDistributed_WithTheConnectionStringRemovedByAReloadAfterTheStart_ShouldNotThrowFromTheReload()
  {
    // Arrange
    var (root, source) = Reloadable(new()
    {
      ["Cache:DefaultDurationSeconds"] = "60",
      [$"{DistributedCacheOptions.Section}:ConnectionString"] = "127.0.0.1:1,connectTimeout=300,connectRetry=0",
      [$"{DistributedCacheOptions.Section}:InstanceName"] = "pedidos-tests"
    });

    var services = new ServiceCollection();
    services.AddTooarkCache(root).AddTooarkCacheDistributed(root);
    services.Configure<DistributedCacheOptions>(root.GetSection(DistributedCacheOptions.Section));
    using var provider = services.BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set($"{DistributedCacheOptions.Section}:ConnectionString", null);
    var exception = Record.Exception(root.Reload);

    // Assert
    Assert.Null(exception);
    Assert.Equal(
      "127.0.0.1:1,connectTimeout=300,connectRetry=0",
      provider.GetRequiredService<IOptions<DistributedCacheOptions>>().Value.ConnectionString);
  }

  #endregion
}

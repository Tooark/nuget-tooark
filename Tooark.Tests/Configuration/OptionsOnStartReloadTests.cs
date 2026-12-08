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
/// O pacote não faz as opções acompanharem a recarga, mas um <c>services.Configure&lt;T&gt;(seção)</c> da aplicação
/// faz, e o <c>ValidateOnStart</c> mantém vivo o <c>IOptionsMonitor</c>, que monta as opções de novo a cada recarga. A
/// conferência roda só até a primeira que passa, em cada container: a recarga depois do início não é conferida, como
/// na 5.0.0, e nunca lança a exceção dentro do aviso de mudança da configuração.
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
  /// Registra o storage da AWS e o <c>Configure</c> da aplicação sobre a mesma seção, que acompanha a recarga.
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

  // Testa se uma recarga que deixa a credencial incompleta, depois do início, não lança a exceção dentro do aviso de
  // mudança, e se uma recarga válida chega ao IOptionsMonitor
  [Fact]
  public void AddTooarkStorageAws_WithAnInvalidReloadAfterTheStart_ShouldNotThrowFromTheReload()
  {
    // Arrange
    var (root, source) = Storage();
    using var provider = StorageWithAppConfigure(root).BuildServiceProvider();
    ValidateOnStart(provider);

    // Act
    source.Set("Storage:SecretKey", null);
    var invalid = Record.Exception(root.Reload);
    source.Set("Storage:SecretKey", "segredo-novo");
    source.Set("Storage:Bucket", "outro");
    var valid = Record.Exception(root.Reload);

    // Assert
    Assert.Null(invalid);
    Assert.Null(valid);
    Assert.Equal("outro", provider.GetRequiredService<IOptionsMonitor<AwsStorageOptions>>().CurrentValue.Bucket);
  }

  // Testa se cada container tem a própria conferência: um container novo, montado depois de uma recarga inválida, não
  // sobe, mesmo que o anterior tenha subido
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

  // Testa se, sem host, a opção inválida continua falhando na primeira leitura: a conferência ainda não passou
  [Fact]
  public void AddTooarkStorageAws_WithAnInvalidValueAndWithoutHost_ShouldThrowOnTheFirstRead()
  {
    // Arrange
    var (root, source) = Storage();
    source.Set("Storage:SecretKey", null);
    using var provider = StorageWithAppConfigure(root).BuildServiceProvider();

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => provider.GetRequiredService<IOptions<AwsStorageOptions>>().Value);

    // Assert
    Assert.Equal("Options.Storage.Aws.CredentialsIncomplete", exception.Message);
  }

  #endregion

  #region Http

  // Testa se a recarga que muda uma opção decidida no registro, num cliente que lê as opções a cada uso, não lança a
  // exceção dentro do aviso de mudança, e se o cliente seguinte sai da fábrica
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

  #endregion

  #region Distributed cache

  // Testa se uma recarga sem a ConnectionString, depois do início, não lança a exceção do nível distribuído dentro do
  // aviso de mudança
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
  }

  #endregion
}

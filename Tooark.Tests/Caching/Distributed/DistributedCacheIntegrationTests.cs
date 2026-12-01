using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching;
using Tooark.Caching.Distributed.Injections;
using Tooark.Caching.Injections;
using Tooark.Tests.Moq.Caching;

namespace Tooark.Tests.Caching.Distributed;

/// <summary>
/// Testes de integração do nível distribuído contra um servidor RESP de verdade (Redis, Valkey, Garnet).
/// </summary>
/// <remarks>
/// <para>
/// Só rodam com a variável de ambiente <c>TOOARK_TEST_REDIS</c> informada, com a connection string do servidor; sem ela,
/// aparecem como ignorados. Ficam na categoria <c>Integration</c>, para o CI filtrar.
/// </para>
/// <para>
/// O <c>ci.yml</c> sobe o Valkey como serviço do job e informa a variável no passo dos testes. Para rodar só esta
/// categoria num job próprio:
/// </para>
/// <code>
/// services:
///   valkey:
///     image: valkey/valkey:8
///     ports: ["6379:6379"]
///     options: --health-cmd "valkey-cli ping" --health-interval 2s --health-retries 15
/// env:
///   TOOARK_TEST_REDIS: localhost:6379
/// steps:
///   - run: dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-trait "Category=Integration"
/// </code>
/// <para>
/// Cada teste usa um nome de instância próprio, então os testes não se enxergam no servidor, e as entradas vencem
/// sozinhas (fail-safe desligado, tempo de 30 s).
/// </para>
/// </remarks>
[Trait("Category", "Integration")]
public class DistributedCacheIntegrationTests
{
  // Variável de ambiente com a connection string do servidor de testes
  private const string Variavel = "TOOARK_TEST_REDIS";

  private const string Motivo = "Defina TOOARK_TEST_REDIS com a connection string de um servidor RESP para rodar.";

  // Indica se há um servidor configurado para os testes
  public static bool ServidorDisponivel => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variavel));

  // Cria uma instância da aplicação ligada ao servidor, com o nome de instância do teste
  private static ServiceProvider Instancia(string nome) =>
    CacheTestHost.Create(
      options =>
      {
        options.DefaultDurationSeconds = 30;
        options.FailSafe.Enabled = false;
      },
      services: services => services.AddTooarkCacheDistributed(options =>
      {
        options.ConnectionString = Environment.GetEnvironmentVariable(Variavel);
        options.InstanceName = nome;
      }));

  // Nome de instância único por teste
  private static string Nome() => $"tooark-tests-{Guid.NewGuid():N}";

  // Espera até a condição valer, ou até o tempo acabar
  private static async Task<bool> EsperarAsync(Func<Task<bool>> condicao, TimeSpan limite)
  {
    var fim = DateTime.UtcNow + limite;

    while (DateTime.UtcNow < fim)
    {
      if (await condicao())
      {
        return true;
      }

      await Task.Delay(100, TestContext.Current.CancellationToken);
    }

    return await condicao();
  }

  // Testa se o valor gravado por uma instância chega à outra pelo servidor
  [Fact(Skip = Motivo, SkipUnless = nameof(ServidorDisponivel))]
  public async Task Value_ShouldBeSharedThroughServer()
  {
    // Arrange
    var nome = Nome();
    using var instancia1 = Instancia(nome);
    using var instancia2 = Instancia(nome);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();

    // Act
    await escopo1.Cache().SetAsync("produto:1", "Caneta", cancellationToken: TestContext.Current.CancellationToken);
    var lido = await escopo2.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("Caneta", lido.Value);
  }

  // Testa se a remoção numa instância tira a cópia da memória da outra pelo backplane
  [Fact(Skip = Motivo, SkipUnless = nameof(ServidorDisponivel))]
  public async Task Remove_ShouldReachOtherInstanceMemoryThroughBackplane()
  {
    // Arrange
    var nome = Nome();
    using var instancia1 = Instancia(nome);
    using var instancia2 = Instancia(nome);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();
    await escopo1.Cache().SetAsync("produto:1", "Caneta", cancellationToken: TestContext.Current.CancellationToken);
    await escopo2.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    await escopo1.Cache().RemoveAsync("produto:1", cancellationToken: TestContext.Current.CancellationToken);
    var removido = await EsperarAsync(
      async () => (await escopo2.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken)).IsMiss,
      TimeSpan.FromSeconds(5));

    // Assert
    Assert.True(removido);
  }

  // Testa se a trava distribuída faz duas instâncias rodarem o factory da mesma chave uma vez só
  [Fact(Skip = Motivo, SkipUnless = nameof(ServidorDisponivel))]
  public async Task GetOrSet_ShouldRunFactoryOnceAcrossInstances()
  {
    // Arrange
    var nome = Nome();
    using var instancia1 = Instancia(nome);
    using var instancia2 = Instancia(nome);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();
    var chamadas = 0;

    async Task<int> Factory(CancellationToken token)
    {
      Interlocked.Increment(ref chamadas);
      await Task.Delay(500, token);

      return 42;
    }

    // Act
    var resultados = await Task.WhenAll(
      escopo1.Cache().GetOrSetAsync("relatorio", Factory, cancellationToken: TestContext.Current.CancellationToken).AsTask(),
      escopo2.Cache().GetOrSetAsync("relatorio", Factory, cancellationToken: TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal(1, chamadas);
    Assert.All(resultados, valor => Assert.Equal(42, valor));
  }

  // Testa se a remoção por tag numa instância vale para as entradas da outra
  [Fact(Skip = Motivo, SkipUnless = nameof(ServidorDisponivel))]
  public async Task RemoveByTag_ShouldReachOtherInstance()
  {
    // Arrange
    var nome = Nome();
    using var instancia1 = Instancia(nome);
    using var instancia2 = Instancia(nome);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();
    await escopo1.Cache().SetAsync("produto:1", "Caneta", new CacheEntryOptions { Tags = ["produtos"] }, TestContext.Current.CancellationToken);
    await escopo1.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    await escopo2.Cache().RemoveByTagAsync("produtos", cancellationToken: TestContext.Current.CancellationToken);
    var removido = await EsperarAsync(
      async () => (await escopo1.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken)).IsMiss,
      TimeSpan.FromSeconds(5));

    // Assert
    Assert.True(removido);
  }

  // Testa se a ausência guardada por uma instância chega à outra, que não consulta a origem
  [Fact(Skip = Motivo, SkipUnless = nameof(ServidorDisponivel))]
  public async Task NotFound_ShouldBeSharedThroughServer()
  {
    // Arrange
    var nome = Nome();
    using var instancia1 = Instancia(nome);
    using var instancia2 = Instancia(nome);
    using var escopo1 = instancia1.CreateScope();
    using var escopo2 = instancia2.CreateScope();
    var chamadas = 0;

    // Act
    await escopo1.Cache().GetOrSetAsync("produto:404", _ => Task.FromResult(CacheResult<string>.NotFound), cancellationToken: TestContext.Current.CancellationToken);
    var resultado = await escopo2.Cache().GetOrSetAsync(
      "produto:404",
      _ =>
      {
        chamadas++;

        return Task.FromResult(CacheResult<string>.Found("x"));
      },
      cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(0, chamadas);
    Assert.True(resultado.IsNotFound);
  }

  // Testa se duas aplicações com nomes de instância diferentes no mesmo servidor não se enxergam
  [Fact(Skip = Motivo, SkipUnless = nameof(ServidorDisponivel))]
  public async Task InstanceName_ShouldSeparateApplications()
  {
    // Arrange
    using var aplicacao1 = Instancia(Nome());
    using var aplicacao2 = Instancia(Nome());
    using var escopo1 = aplicacao1.CreateScope();
    using var escopo2 = aplicacao2.CreateScope();

    // Act
    await escopo1.Cache().SetAsync("produto:1", "Caneta", cancellationToken: TestContext.Current.CancellationToken);
    var lido = await escopo2.Cache().TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(lido.IsMiss);
  }
}

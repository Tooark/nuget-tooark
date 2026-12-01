using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching;
using Tooark.Caching.Enums;
using Tooark.Exceptions;
using Tooark.Tests.Moq.Caching;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes do get-or-set, da leitura, da gravação, da remoção e das tags do cache.
/// </summary>
public class CacheServiceTests
{
  // Registro imutável usado como valor do cache
  private sealed record Produto(Guid Id, string Nome);

  // Testa se o segundo get-or-set devolve o valor guardado, sem rodar o factory de novo
  [Fact]
  public async Task GetOrSetAsync_ShouldRunFactoryOnce_WhenValueIsCached()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var chamadas = 0;

    Task<Produto> Factory(CancellationToken _)
    {
      chamadas++;

      return Task.FromResult(new Produto(Guid.NewGuid(), "Caneta"));
    }

    // Act
    var primeiro = await cache.GetOrSetAsync("produto:1", Factory, cancellationToken: TestContext.Current.CancellationToken);
    var segundo = await cache.GetOrSetAsync("produto:1", Factory, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(1, chamadas);
    Assert.Same(primeiro, segundo);
  }

  // Testa se chamadas simultâneas pela mesma chave rodam o factory uma vez só (proteção contra stampede)
  [Fact]
  public async Task GetOrSetAsync_ShouldRunFactoryOnce_WhenCalledConcurrently()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var chamadas = 0;

    async Task<int> Factory(CancellationToken token)
    {
      Interlocked.Increment(ref chamadas);
      await Task.Delay(100, token);

      return 42;
    }

    // Act
    var tarefas = Enumerable.Range(0, 20)
      .Select(_ => cache.GetOrSetAsync("relatorio", Factory, cancellationToken: TestContext.Current.CancellationToken).AsTask());
    var resultados = await Task.WhenAll(tarefas);

    // Assert
    Assert.Equal(1, chamadas);
    Assert.All(resultados, valor => Assert.Equal(42, valor));
  }

  // Testa se a inferência escolhe a sobrecarga do cache negativo quando o factory devolve CacheResult, e a comum
  // quando devolve o valor: as duas têm o mesmo nome, e um erro aqui só apareceria no tipo do resultado
  [Fact]
  public async Task GetOrSetAsync_ShouldResolveOverloadByFactoryReturnType()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();

    // Act
    CacheResult<int> resultado = await cache.GetOrSetAsync("a", _ => Task.FromResult(CacheResult<int>.Found(7)), cancellationToken: TestContext.Current.CancellationToken);
    int valor = await cache.GetOrSetAsync("b", _ => Task.FromResult(7), cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(resultado.HasValue);
    Assert.Equal(7, resultado.Value);
    Assert.Equal(7, valor);
  }

  // Testa se a leitura distingue o que não está guardado de um valor padrão guardado
  [Fact]
  public async Task TryGetAsync_ShouldDistinguishMissFromDefaultValue()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await cache.SetAsync("zero", 0, cancellationToken: TestContext.Current.CancellationToken);

    // Act
    var guardado = await cache.TryGetAsync<int>("zero", cancellationToken: TestContext.Current.CancellationToken);
    var ausente = await cache.TryGetAsync<int>("nada", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True(guardado.HasValue);
    Assert.False(guardado.IsMiss);
    Assert.Equal(0, guardado.Value);
    Assert.True(ausente.IsMiss);
    Assert.False(ausente.HasValue);
    Assert.False(ausente.IsNotFound);
  }

  // Testa se a gravação substitui o valor guardado
  [Fact]
  public async Task SetAsync_ShouldReplaceCachedValue()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await cache.SetAsync("cor", "azul", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    await cache.SetAsync("cor", "verde", cancellationToken: TestContext.Current.CancellationToken);
    var valor = await cache.GetOrSetAsync("cor", _ => Task.FromResult("vermelho"), cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("verde", valor);
  }

  // Testa se a remoção faz o próximo get-or-set consultar a origem
  [Fact]
  public async Task RemoveAsync_ShouldMakeNextReadRunFactory()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await cache.SetAsync("cor", "azul", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    await cache.RemoveAsync("cor", cancellationToken: TestContext.Current.CancellationToken);
    var valor = await cache.GetOrSetAsync("cor", _ => Task.FromResult("verde"), cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal("verde", valor);
  }

  // Testa se a remoção por tag tira só as entradas com a tag
  [Fact]
  public async Task RemoveByTagAsync_ShouldRemoveOnlyTaggedEntries()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var comTag = new CacheEntryOptions { Tags = ["produtos"] };
    await cache.SetAsync("produto:1", "Caneta", comTag, TestContext.Current.CancellationToken);
    await cache.SetAsync("produto:2", "Lápis", comTag, TestContext.Current.CancellationToken);
    await cache.SetAsync("cliente:1", "Ana", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    await cache.RemoveByTagAsync("produtos", cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.True((await cache.TryGetAsync<string>("produto:1", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
    Assert.True((await cache.TryGetAsync<string>("produto:2", cancellationToken: TestContext.Current.CancellationToken)).IsMiss);
    Assert.Equal("Ana", (await cache.TryGetAsync<string>("cliente:1", cancellationToken: TestContext.Current.CancellationToken)).Value);
  }

  // Testa se a tag de uma entrada compartilhada não é alcançada pela remoção no escopo do tenant, e vice-versa: as
  // tags levam o prefixo do escopo
  [Fact]
  public async Task RemoveByTagAsync_ShouldStayWithinScope()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await cache.SetAsync("pais:br", "Brasil", new CacheEntryOptions { Tags = ["referencia"], Scope = ECacheScope.Shared }, TestContext.Current.CancellationToken);

    // Act
    await cache.RemoveByTagAsync("referencia", ECacheScope.Shared, TestContext.Current.CancellationToken);

    // Assert
    Assert.True((await cache.TryGetAsync<string>("pais:br", ECacheScope.Shared, TestContext.Current.CancellationToken)).IsMiss);
  }

  // Testa se a entrada vence no tempo informado e a leitura seguinte consulta a origem
  [Fact]
  public async Task GetOrSetAsync_ShouldExpireAfterEntryDuration()
  {
    // Arrange
    using var provider = CacheTestHost.Create(options => options.FailSafe.Enabled = false);
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var curta = new CacheEntryOptions { Duration = TimeSpan.FromMilliseconds(150) };
    await cache.GetOrSetAsync("hora", _ => Task.FromResult(1), curta, TestContext.Current.CancellationToken);

    // Act
    await Task.Delay(400, TestContext.Current.CancellationToken);
    var valor = await cache.GetOrSetAsync("hora", _ => Task.FromResult(2), curta, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(2, valor);
  }

  // Testa se uma entrada com o tempo perto do máximo do TimeSpan é guardada sem estourar a soma com o tempo do
  // fail-safe nem o acréscimo aleatório
  [Fact]
  public async Task SetAsync_ShouldAcceptHugeDuration()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();

    // Act
    await cache.SetAsync("eterno", 1, new CacheEntryOptions { Duration = TimeSpan.MaxValue }, TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(1, (await cache.TryGetAsync<int>("eterno", cancellationToken: TestContext.Current.CancellationToken)).Value);
  }

  // Testa se a mesma chave com outro tipo falha com a chave de mensagem, em vez da InvalidCastException do motor
  [Fact]
  public async Task GetOrSetAsync_ShouldFailWithTypeMismatch_WhenKeyHoldsAnotherType()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await cache.SetAsync("k", "texto", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    var leitura = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.TryGetAsync<int>("k", cancellationToken: TestContext.Current.CancellationToken).AsTask());
    var getOrSet = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.GetOrSetAsync("k", _ => Task.FromResult(1), cancellationToken: TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal("Cache.TypeMismatch;k", leitura.Message);
    Assert.Equal("Cache.TypeMismatch;k", getOrSet.Message);
    Assert.IsType<InvalidCastException>(leitura.InnerException);
  }

  // Testa se a gravação substitui a entrada mesmo com outro tipo: ela não lê o que estava guardado
  [Fact]
  public async Task SetAsync_ShouldReplaceEntryOfAnotherType()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    await cache.SetAsync("k", "texto", cancellationToken: TestContext.Current.CancellationToken);

    // Act
    await cache.SetAsync("k", 1, cancellationToken: TestContext.Current.CancellationToken);

    // Assert
    Assert.Equal(1, (await cache.TryGetAsync<int>("k", cancellationToken: TestContext.Current.CancellationToken)).Value);
  }

  // Testa se chave e tag em branco falham com a chave de mensagem em todas as operações
  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  public async Task Operations_ShouldRejectBlankKeyOrTag(string? chave)
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var token = TestContext.Current.CancellationToken;

    // Act & Assert
    Assert.Equal("Cache.KeyRequired", (await Assert.ThrowsAsync<InternalServerErrorException>(() => cache.GetOrSetAsync(chave!, _ => Task.FromResult(1), cancellationToken: token).AsTask())).Message);
    Assert.Equal("Cache.KeyRequired", (await Assert.ThrowsAsync<InternalServerErrorException>(() => cache.GetOrSetAsync(chave!, _ => Task.FromResult(CacheResult<int>.NotFound), cancellationToken: token).AsTask())).Message);
    Assert.Equal("Cache.KeyRequired", (await Assert.ThrowsAsync<InternalServerErrorException>(() => cache.TryGetAsync<int>(chave!, cancellationToken: token).AsTask())).Message);
    Assert.Equal("Cache.KeyRequired", (await Assert.ThrowsAsync<InternalServerErrorException>(() => cache.SetAsync(chave!, 1, cancellationToken: token).AsTask())).Message);
    Assert.Equal("Cache.KeyRequired", (await Assert.ThrowsAsync<InternalServerErrorException>(() => cache.RemoveAsync(chave!, cancellationToken: token).AsTask())).Message);
    Assert.Equal("Cache.TagRequired", (await Assert.ThrowsAsync<InternalServerErrorException>(() => cache.RemoveByTagAsync(chave!, cancellationToken: token).AsTask())).Message);
    Assert.Equal("Cache.TagRequired", (await Assert.ThrowsAsync<InternalServerErrorException>(() => cache.SetAsync("k", 1, new CacheEntryOptions { Tags = ["ok", chave!] }, token).AsTask())).Message);
  }

  // Testa se tempos não positivos na entrada falham na chamada, com a chave de mensagem
  [Theory]
  [InlineData(0, null, "Cache.Entry.DurationInvalid")]
  [InlineData(-1, null, "Cache.Entry.DurationInvalid")]
  [InlineData(null, 0, "Cache.Entry.NegativeDurationInvalid")]
  [InlineData(null, -5, "Cache.Entry.NegativeDurationInvalid")]
  public async Task Operations_ShouldRejectInvalidEntryDurations(int? segundos, int? negativos, string chave)
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();
    var opcoes = new CacheEntryOptions
    {
      Duration = segundos is null ? null : TimeSpan.FromSeconds(segundos.Value),
      NegativeDuration = negativos is null ? null : TimeSpan.FromSeconds(negativos.Value)
    };

    // Act
    var getOrSet = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.GetOrSetAsync("k", _ => Task.FromResult(1), opcoes, TestContext.Current.CancellationToken).AsTask());
    var gravacao = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.SetAsync("k", 1, opcoes, TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal(chave, getOrSet.Message);
    Assert.Equal(chave, gravacao.Message);
  }

  // Testa se um escopo que não existe falha com a chave de mensagem, em vez de cair num escopo qualquer
  [Fact]
  public async Task Operations_ShouldRejectUnknownScope()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(
      () => cache.TryGetAsync<int>("k", (ECacheScope)9, TestContext.Current.CancellationToken).AsTask());

    // Assert
    Assert.Equal("Cache.ScopeNotSupported;9", exception.Message);
    Assert.Throws<InternalServerErrorException>(() => cache.IsScopeAvailable((ECacheScope)9));
  }

  // Testa se o factory nulo é recusado
  [Fact]
  public async Task GetOrSetAsync_ShouldRejectNullFactory()
  {
    // Arrange
    using var provider = CacheTestHost.Create();
    using var scope = provider.CreateScope();
    var cache = scope.Cache();

    // Act & Assert
    await Assert.ThrowsAsync<ArgumentNullException>(() => cache.GetOrSetAsync<int>("k", (Func<CancellationToken, Task<int>>)null!, cancellationToken: TestContext.Current.CancellationToken).AsTask());
    await Assert.ThrowsAsync<ArgumentNullException>(() => cache.GetOrSetAsync<int>("k", (Func<CancellationToken, Task<CacheResult<int>>>)null!, cancellationToken: TestContext.Current.CancellationToken).AsTask());
  }
}

using Microsoft.Extensions.DependencyInjection;
using Tooark.Caching.Injections;
using Tooark.Exceptions;
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Behaviors;
using Tooark.Mediator.Caching.Behaviors;
using Tooark.Mediator.Caching.Injections;
using Tooark.Mediator.EntityFrameworkCore.Injections;
using Tooark.Mediator.Injections;

namespace Tooark.Tests.Mediator.Caching;

/// <summary>
/// Testes do cache das consultas no pipeline do Mediator.
/// </summary>
public class CachingBehaviorTests
{
  // Behavior que registra no log cada vez que roda, para conferir a ordem do pipeline num acerto do cache
  public sealed class MarcadorBehavior<TRequest, TResponse>(MediatorCachingLog log, string nome) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
  {
    public Task<TResponse> HandleAsync(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken = default)
    {
      log.Add($"behavior:{nome}");

      return next(cancellationToken);
    }
  }

  public sealed class AntesBehavior<TRequest, TResponse>(MediatorCachingLog log) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
  {
    public Task<TResponse> HandleAsync(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken = default) =>
      new MarcadorBehavior<TRequest, TResponse>(log, "antes").HandleAsync(request, next, cancellationToken);
  }

  public sealed class DepoisBehavior<TRequest, TResponse>(MediatorCachingLog log) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
  {
    public Task<TResponse> HandleAsync(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken = default) =>
      new MarcadorBehavior<TRequest, TResponse>(log, "depois").HandleAsync(request, next, cancellationToken);
  }

  // Testa se a segunda consulta com a mesma chave devolve a resposta guardada, sem chamar o handler
  [Fact]
  public async Task Query_ShouldRunHandlerOnce_WhenResponseIsCached()
  {
    // Arrange
    using var host = new MediatorCachingHost();
    var id = await host.SeedAsync("Caneta");

    // Act
    var primeiro = await host.SendAsync(new GetProductName(id));
    var segundo = await host.SendAsync(new GetProductName(id));

    // Assert
    Assert.Equal("Caneta", primeiro);
    Assert.Equal("Caneta", segundo);
    Assert.Equal(1, host.Log.Count("handler:GetProductName"));
  }

  // Testa se chaves diferentes são respostas diferentes
  [Fact]
  public async Task Query_ShouldRunHandlerPerKey()
  {
    // Arrange
    using var host = new MediatorCachingHost();
    var caneta = await host.SeedAsync("Caneta");
    var lapis = await host.SeedAsync("Lápis");

    // Act
    var primeiro = await host.SendAsync(new GetProductName(caneta));
    var segundo = await host.SendAsync(new GetProductName(lapis));

    // Assert
    Assert.Equal("Caneta", primeiro);
    Assert.Equal("Lápis", segundo);
    Assert.Equal(2, host.Log.Count("handler:GetProductName"));
  }

  // Testa se a resposta nula é guardada como "não existe": a consulta por um id inexistente não volta ao banco
  [Fact]
  public async Task Query_ShouldCacheNullResponseAsNotFound()
  {
    // Arrange
    using var host = new MediatorCachingHost();
    var id = Guid.NewGuid();

    // Act
    var primeiro = await host.SendAsync(new GetProductName(id));
    var segundo = await host.SendAsync(new GetProductName(id));

    // Assert
    Assert.Null(primeiro);
    Assert.Null(segundo);
    Assert.Equal(1, host.Log.Count("handler:GetProductName"));
  }

  // Testa se o handler que lança NotFoundException não guarda nada: a exceção chega a quem chamou a cada consulta
  [Fact]
  public async Task Query_ShouldNotCache_WhenHandlerThrows()
  {
    // Arrange
    using var host = new MediatorCachingHost();
    var id = Guid.NewGuid();

    // Act
    await Assert.ThrowsAsync<NotFoundException>(() => host.SendAsync(new FindMissingProduct(id)));
    await Assert.ThrowsAsync<NotFoundException>(() => host.SendAsync(new FindMissingProduct(id)));

    // Assert
    Assert.Equal(2, host.Log.Count("handler:FindMissingProduct"));
  }

  // Testa se a consulta sem opções e a que não informa a atualização antecipada chegam ao cache com ela desligada, e a
  // que pede a atualização chega com ela ligada: o handler usa o escopo da requisição
  [Fact]
  public async Task Query_ShouldTurnEagerRefreshOff_UnlessQueryAsksForIt()
  {
    // Arrange
    using var host = new MediatorCachingHost();

    // Act
    await host.SendAsync(new CountCachedProducts());
    await host.SendAsync(new EagerQuery(Eager: false));
    await host.SendAsync(new EagerQuery(Eager: true));

    // Assert
    Assert.Contains("eager:produtos:total:False", host.Log.Events);
    Assert.Contains("eager:eager:False:False", host.Log.Events);
    Assert.Contains("eager:eager:True:True", host.Log.Events);
  }

  // Testa a ordem do pipeline num acerto: o behavior registrado antes do cache roda, o registrado depois não (e o
  // handler também não). É por isso que a validação e a autorização vêm antes do cache
  [Fact]
  public async Task Hit_ShouldSkipBehaviorsRegisteredAfterCaching()
  {
    // Arrange
    using var host = new MediatorCachingHost(
      beforeCaching: services => services.AddTooarkMediatorBehavior(typeof(AntesBehavior<,>)),
      afterCaching: services => services.AddTooarkMediatorBehavior(typeof(DepoisBehavior<,>)));
    var id = await host.SeedAsync("Caneta");

    // Act
    await host.SendAsync(new GetProductName(id));
    await host.SendAsync(new GetProductName(id));

    // Assert
    Assert.Equal(2, host.Log.Count("behavior:antes"));
    Assert.Equal(1, host.Log.Count("behavior:depois"));
    Assert.Equal(1, host.Log.Count("handler:GetProductName"));
  }

  // Testa se o registro exige o cache, falha depois da unidade de trabalho e não empilha behaviors quando repetido
  [Fact]
  public void AddTooarkMediatorCaching_ShouldValidateRegistration()
  {
    // Arrange
    var semCache = new ServiceCollection();
    var comUnidadeDeTrabalho = new ServiceCollection();
    comUnidadeDeTrabalho.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    comUnidadeDeTrabalho.AddTooarkMediatorUnitOfWork<MediatorCachingDbContext>();
    var comTransacao = new ServiceCollection();
    comTransacao.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    comTransacao.AddTooarkMediatorUnitOfWork<MediatorCachingDbContext>(global::Tooark.Mediator.EntityFrameworkCore.Enums.EUnitOfWorkStrategy.Transaction);
    var repetido = new ServiceCollection();
    repetido.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    var repetidoDepois = new ServiceCollection();
    repetidoDepois.AddTooarkCache(options => options.DefaultDurationSeconds = 60);
    repetidoDepois.AddTooarkMediatorCaching();
    repetidoDepois.AddTooarkMediatorUnitOfWork<MediatorCachingDbContext>();

    // Act
    var exSemCache = Assert.Throws<InternalServerErrorException>(() => semCache.AddTooarkMediatorCaching());
    var exDepois = Assert.Throws<InternalServerErrorException>(() => comUnidadeDeTrabalho.AddTooarkMediatorCaching());
    var exTransacao = Assert.Throws<InternalServerErrorException>(() => comTransacao.AddTooarkMediatorCaching());
    var exNulo = Assert.Throws<InternalServerErrorException>(() => global::Tooark.Mediator.Caching.Injections.TooarkDependencyInjection.AddTooarkMediatorCaching(null!));
    repetido.AddTooarkMediatorCaching();
    repetido.AddTooarkMediatorCaching();
    var cacheAntes = repetidoDepois.Count(descriptor => descriptor.ImplementationType == typeof(CachingBehavior<,>));
    repetidoDepois.AddTooarkMediatorCaching();

    // Assert
    Assert.Equal("Cache.NotRegistered;AddTooarkMediatorCaching", exSemCache.Message);
    Assert.Equal("Mediator.Caching.RegisteredAfterUnitOfWork", exDepois.Message);
    Assert.Equal("Mediator.Caching.RegisteredAfterUnitOfWork", exTransacao.Message);
    Assert.Equal("Mediator.Null.Service", exNulo.Message);
    Assert.Equal(2, repetido.Count(descriptor => descriptor.ServiceType == typeof(IPipelineBehavior<,>)));

    // Repetida depois da unidade de trabalho, a chamada não falha nem empilha outro behavior
    Assert.Equal(1, cacheAntes);
    Assert.Equal(1, repetidoDepois.Count(descriptor => descriptor.ImplementationType == typeof(CachingBehavior<,>)));
  }
}

using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Tooark.AspNetCore.Injections;
using Tooark.Caching;
using Tooark.Caching.Enums;
using Tooark.Caching.Injections;
using Tooark.Caching.Interfaces;
using Tooark.Caching.Internal;
using Tooark.Exceptions;
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Caching;
using Tooark.Mediator.Caching.Injections;
using Tooark.Mediator.EntityFrameworkCore.Enums;
using Tooark.Mediator.EntityFrameworkCore.Injections;
using Tooark.Mediator.Handlers;

namespace Tooark.Tests.Mediator.Caching;

/// <summary>
/// Registro de eventos compartilhado pelo teste: commits do banco, remoções do cache e execuções dos handlers.
/// </summary>
public sealed class MediatorCachingLog
{
  private readonly List<string> _events = [];

  public IReadOnlyList<string> Events
  {
    get
    {
      lock (_events)
      {
        return [.. _events];
      }
    }
  }

  public void Add(string evento)
  {
    lock (_events)
    {
      _events.Add(evento);
    }
  }

  public int Count(string evento) => Events.Count(item => item == evento);
}

/// <summary>
/// Produto gravado no SQLite dos testes.
/// </summary>
public sealed class CachedProduct
{
  public Guid Id { get; set; }

  public string Name { get; set; } = string.Empty;
}

/// <summary>
/// Contexto dos testes do cache no mediator.
/// </summary>
public sealed class MediatorCachingDbContext(DbContextOptions<MediatorCachingDbContext> options) : DbContext(options)
{
  public DbSet<CachedProduct> Products => Set<CachedProduct>();
}

/// <summary>
/// Registra no log a gravação e o commit, que a invalidação precisa esperar.
/// </summary>
public sealed class CommitLogInterceptor(MediatorCachingLog log) : DbTransactionInterceptor, ISaveChangesInterceptor
{
  public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
  {
    log.Add("commit");

    return Task.CompletedTask;
  }

  public ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
  {
    log.Add("saved");

    return ValueTask.FromResult(result);
  }
}

/// <summary>
/// Cache que registra no log as remoções e as opções das leituras, delegando ao cache de verdade.
/// </summary>
public sealed class SpyCacheService(ICacheService inner, MediatorCachingLog log) : ICacheService
{
  public ValueTask<T> GetOrSetAsync<T>(string key, Func<CancellationToken, Task<T>> factory, CacheEntryOptions? options = null, CancellationToken cancellationToken = default) =>
    inner.GetOrSetAsync(key, factory, options, cancellationToken);

  public ValueTask<CacheResult<T>> GetOrSetAsync<T>(string key, Func<CancellationToken, Task<CacheResult<T>>> factory, CacheEntryOptions? options = null, CancellationToken cancellationToken = default)
  {
    log.Add($"eager:{key}:{options?.EagerRefresh}");

    return inner.GetOrSetAsync(key, factory, options, cancellationToken);
  }

  public ValueTask<CacheResult<T>> TryGetAsync<T>(string key, ECacheScope scope = ECacheScope.Tenant, CancellationToken cancellationToken = default) =>
    inner.TryGetAsync<T>(key, scope, cancellationToken);

  public ValueTask SetAsync<T>(string key, T value, CacheEntryOptions? options = null, CancellationToken cancellationToken = default) =>
    inner.SetAsync(key, value, options, cancellationToken);

  public ValueTask RemoveAsync(string key, ECacheScope scope = ECacheScope.Tenant, CancellationToken cancellationToken = default)
  {
    log.Add($"remove:{key}");

    return inner.RemoveAsync(key, scope, cancellationToken);
  }

  public ValueTask RemoveByTagAsync(string tag, ECacheScope scope = ECacheScope.Tenant, CancellationToken cancellationToken = default)
  {
    log.Add($"tag:{tag}");

    return inner.RemoveByTagAsync(tag, scope, cancellationToken);
  }

  public bool IsScopeAvailable(ECacheScope scope) => inner.IsScopeAvailable(scope);
}

// Consultas e comandos dos testes

public sealed record GetProductName(Guid Id) : ICachedQuery<string?>
{
  public string CacheKey => $"produto:{Id}";

  public CacheEntryOptions? CacheOptions => new() { Tags = ["produtos"] };
}

public sealed class GetProductNameHandler(MediatorCachingDbContext context, MediatorCachingLog log) : IRequestHandler<GetProductName, string?>
{
  public async Task<string?> HandleAsync(GetProductName request, CancellationToken cancellationToken = default)
  {
    log.Add("handler:GetProductName");

    // Consulta rastreada: dentro de um comando, o Entity Framework Core devolve a instância já alterada, com o valor
    // ainda não confirmado
    var product = await context.Products.SingleOrDefaultAsync(product => product.Id == request.Id, cancellationToken);

    return product?.Name;
  }
}

public sealed record CountCachedProducts : ICachedQuery<int>
{
  public string CacheKey => "produtos:total";
}

public sealed class CountCachedProductsHandler(MediatorCachingDbContext context, MediatorCachingLog log) : IRequestHandler<CountCachedProducts, int>
{
  public Task<int> HandleAsync(CountCachedProducts request, CancellationToken cancellationToken = default)
  {
    log.Add("handler:CountCachedProducts");

    return context.Products.CountAsync(cancellationToken);
  }
}

public sealed record FindMissingProduct(Guid Id) : ICachedQuery<string>
{
  public string CacheKey => $"produto:{Id}";
}

public sealed class FindMissingProductHandler(MediatorCachingLog log) : IRequestHandler<FindMissingProduct, string>
{
  public Task<string> HandleAsync(FindMissingProduct request, CancellationToken cancellationToken = default)
  {
    log.Add("handler:FindMissingProduct");

    throw new NotFoundException("NotFound.Record;Produto");
  }
}

public sealed record EagerQuery(bool Eager) : ICachedQuery<int>
{
  public string CacheKey => $"eager:{Eager}";

  public CacheEntryOptions? CacheOptions => Eager ? new() { EagerRefresh = true } : new() { Duration = TimeSpan.FromMinutes(1) };
}

public sealed class EagerQueryHandler : IRequestHandler<EagerQuery, int>
{
  public Task<int> HandleAsync(EagerQuery request, CancellationToken cancellationToken = default) => Task.FromResult(1);
}

public sealed record RenameProduct(Guid Id, string Name, bool Fail = false) : ICacheInvalidatingCommand
{
  public IReadOnlyCollection<string>? InvalidatedCacheKeys => [$"produto:{Id}"];
}

public sealed class RenameProductHandler(MediatorCachingDbContext context, MediatorCachingLog log) : IRequestHandler<RenameProduct, Unit>
{
  public async Task<Unit> HandleAsync(RenameProduct request, CancellationToken cancellationToken = default)
  {
    log.Add("handler:RenameProduct");

    var product = await context.Products.SingleAsync(product => product.Id == request.Id, cancellationToken);
    product.Name = request.Name;

    if (request.Fail)
    {
      throw new InvalidOperationException("falha depois de alterar");
    }

    return Unit.Value;
  }
}

public sealed record CreateCachedProduct(string Name) : ICacheInvalidatingCommand<Guid>
{
  public IReadOnlyCollection<string>? InvalidatedCacheKeys => ["produtos:total"];

  public IReadOnlyCollection<string>? InvalidatedCacheTags => ["produtos"];
}

public sealed class CreateCachedProductHandler(MediatorCachingDbContext context, MediatorCachingLog log) : IRequestHandler<CreateCachedProduct, Guid>
{
  public Task<Guid> HandleAsync(CreateCachedProduct request, CancellationToken cancellationToken = default)
  {
    log.Add("handler:CreateCachedProduct");

    var product = new CachedProduct { Id = Guid.NewGuid(), Name = request.Name };
    context.Products.Add(product);

    return Task.FromResult(product.Id);
  }
}

// Comando externo que despacha comandos e uma consulta, e pode falhar depois
public sealed record RenameTwice(Guid Id, string Name, bool FailAfter = false) : ICacheInvalidatingCommand
{
  public IReadOnlyCollection<string>? InvalidatedCacheTags => ["produtos"];
}

public sealed class RenameTwiceHandler(IMediator mediator, MediatorCachingLog log) : IRequestHandler<RenameTwice, Unit>
{
  public async Task<Unit> HandleAsync(RenameTwice request, CancellationToken cancellationToken = default)
  {
    log.Add("handler:RenameTwice");

    await mediator.SendAsync(new RenameProduct(request.Id, request.Name + " 1"), cancellationToken);
    await mediator.SendAsync(new RenameProduct(request.Id, request.Name), cancellationToken);

    // Consulta dentro do comando: enxerga a alteração ainda não confirmada e não pode guardá-la no cache
    var lido = await mediator.SendAsync(new GetProductName(request.Id), cancellationToken);
    log.Add($"lido:{lido}");

    if (request.FailAfter)
    {
      throw new InvalidOperationException("falha depois dos comandos aninhados");
    }

    return Unit.Value;
  }
}

// Comando externo que captura a falha do aninhado e termina bem: a unidade de trabalho ainda grava o que o aninhado
// alterou antes de falhar
public sealed record RenameCatchingFailure(Guid Id, string Name) : ICacheInvalidatingCommand;

public sealed class RenameCatchingFailureHandler(IMediator mediator) : IRequestHandler<RenameCatchingFailure, Unit>
{
  public async Task<Unit> HandleAsync(RenameCatchingFailure request, CancellationToken cancellationToken = default)
  {
    try
    {
      await mediator.SendAsync(new RenameProduct(request.Id, request.Name, Fail: true), cancellationToken);
    }
    catch (InvalidOperationException)
    {
      // A aplicação decidiu seguir sem o resultado do aninhado
    }

    return Unit.Value;
  }
}

public sealed record BlankKeyCommand : ICacheInvalidatingCommand
{
  public IReadOnlyCollection<string>? InvalidatedCacheKeys => ["ok", " "];
}

public sealed record BlankTagCommand : ICacheInvalidatingCommand
{
  public IReadOnlyCollection<string>? InvalidatedCacheTags => [""];
}

public sealed class BlankTagCommandHandler(MediatorCachingLog log) : IRequestHandler<BlankTagCommand, Unit>
{
  public Task<Unit> HandleAsync(BlankTagCommand request, CancellationToken cancellationToken = default)
  {
    log.Add("handler:BlankTagCommand");

    return Unit.Task;
  }
}

public sealed class BlankKeyCommandHandler(MediatorCachingLog log) : IRequestHandler<BlankKeyCommand, Unit>
{
  public Task<Unit> HandleAsync(BlankKeyCommand request, CancellationToken cancellationToken = default)
  {
    log.Add("handler:BlankKeyCommand");

    return Unit.Task;
  }
}

/// <summary>
/// Monta o contêiner com o SQLite em memória, o cache, o mediador e a unidade de trabalho.
/// </summary>
public sealed class MediatorCachingHost : IDisposable
{
  private readonly SqliteConnection _connection = new("DataSource=:memory:");

  public MediatorCachingHost(
    EUnitOfWorkStrategy strategy = EUnitOfWorkStrategy.SaveChanges,
    bool tenant = false,
    Action<IServiceCollection>? beforeCaching = null,
    Action<IServiceCollection>? afterCaching = null
  )
  {
    _connection.Open();

    var services = new ServiceCollection();

    services.AddSingleton(Log);
    services.AddSingleton<CommitLogInterceptor>();
    services.AddDbContext<MediatorCachingDbContext>((provider, options) => options
      .UseSqlite(_connection)
      .AddInterceptors(provider.GetRequiredService<CommitLogInterceptor>()));

    if (tenant)
    {
      services.AddTooarkTenant();
    }

    services.AddTooarkCache(options => options.DefaultDurationSeconds = 60);

    // O cache de verdade, observado pelo log
    services.AddScoped<ICacheService>(provider =>
      new SpyCacheService(ActivatorUtilities.CreateInstance<CacheService>(provider), provider.GetRequiredService<MediatorCachingLog>()));

    services.AddTransient<IMediator, global::Tooark.Mediator.Mediator>();
    services.AddTransient<IRequestHandler<GetProductName, string?>, GetProductNameHandler>();
    services.AddTransient<IRequestHandler<CountCachedProducts, int>, CountCachedProductsHandler>();
    services.AddTransient<IRequestHandler<FindMissingProduct, string>, FindMissingProductHandler>();
    services.AddTransient<IRequestHandler<EagerQuery, int>, EagerQueryHandler>();
    services.AddTransient<IRequestHandler<RenameProduct, Unit>, RenameProductHandler>();
    services.AddTransient<IRequestHandler<CreateCachedProduct, Guid>, CreateCachedProductHandler>();
    services.AddTransient<IRequestHandler<RenameTwice, Unit>, RenameTwiceHandler>();
    services.AddTransient<IRequestHandler<BlankKeyCommand, Unit>, BlankKeyCommandHandler>();
    services.AddTransient<IRequestHandler<RenameCatchingFailure, Unit>, RenameCatchingFailureHandler>();
    services.AddTransient<IRequestHandler<BlankTagCommand, Unit>, BlankTagCommandHandler>();

    beforeCaching?.Invoke(services);
    services.AddTooarkMediatorCaching();
    afterCaching?.Invoke(services);
    services.AddTooarkMediatorUnitOfWork<MediatorCachingDbContext>(strategy);

    Provider = services.BuildServiceProvider();

    using var scope = Provider.CreateScope();
    scope.ServiceProvider.GetRequiredService<MediatorCachingDbContext>().Database.EnsureCreated();
  }

  public MediatorCachingLog Log { get; } = new();

  public ServiceProvider Provider { get; }

  // Grava um produto direto no banco, fora do mediador
  public async Task<Guid> SeedAsync(string name)
  {
    using var scope = Provider.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<MediatorCachingDbContext>();
    var product = new CachedProduct { Id = Guid.NewGuid(), Name = name };

    context.Products.Add(product);
    await context.SaveChangesAsync(TestContext.Current.CancellationToken);

    return product.Id;
  }

  // Envia a requisição num escopo próprio, como uma requisição HTTP
  public async Task<TResponse> SendAsync<TResponse>(IRequest<TResponse> request, Guid? tenantId = null)
  {
    using var scope = Provider.CreateScope();

    if (tenantId is not null)
    {
      scope.ServiceProvider.GetRequiredService<global::Tooark.AspNetCore.Tenancy.TenantContext>().SetTenantId(tenantId);
    }

    return await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(request, TestContext.Current.CancellationToken);
  }

  public void Dispose()
  {
    Provider.Dispose();
    _connection.Dispose();
  }
}

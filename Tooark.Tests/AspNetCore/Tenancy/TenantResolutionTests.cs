using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.AspNetCore.Injections;
using Tooark.AspNetCore.Middlewares;
using Tooark.AspNetCore.Tenancy;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Injections;
using Tooark.Entities.Interfaces;
using Tooark.Exceptions;
using Tooark.Tests.Entities.EntityFrameworkCore;

namespace Tooark.Tests.AspNetCore.Tenancy;

/// <summary>
/// Testes da resolução do tenant por requisição: registro, middleware e resolvedores.
/// </summary>
public class TenantResolutionTests
{
  private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
  private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Resolvedor que mapeia as organizações do Auth0 e conta as chamadas
  private sealed class OrganizationResolver : ITenantResolver
  {
    public static readonly Dictionary<string, Guid> Organizations = new(StringComparer.Ordinal) { ["org_abc123"] = TenantB };

    public int Calls { get; private set; }

    public CancellationToken ReceivedToken { get; private set; }

    public ValueTask<Guid?> ResolveAsync(string externalTenantId, CancellationToken cancellationToken = default)
    {
      Calls++;
      ReceivedToken = cancellationToken;

      return ValueTask.FromResult<Guid?>(Organizations.TryGetValue(externalTenantId, out var tenantId) ? tenantId : null);
    }
  }

  // Resolvedor que devolve o Guid vazio
  private sealed class EmptyResolver : ITenantResolver
  {
    public ValueTask<Guid?> ResolveAsync(string externalTenantId, CancellationToken cancellationToken = default) =>
      ValueTask.FromResult<Guid?>(Guid.Empty);
  }

  // Tenant da aplicação, registrado antes do pacote
  private sealed class ApplicationTenantProvider : ITenantProvider
  {
    public Guid? TenantId => TenantA;
  }

  // Monta o container com a validação de escopos, como o host em desenvolvimento
  private static ServiceProvider Build(Action<IServiceCollection> configure)
  {
    var services = new ServiceCollection();

    configure(services);

    return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
  }

  // Usuário autenticado com as claims informadas
  private static ClaimsPrincipal Authenticated(params Claim[] claims) => new(new ClaimsIdentity(claims, "Bearer"));

  // Usuário anônimo: a identidade sem tipo de autenticação não está autenticada, mesmo com claims
  private static ClaimsPrincipal Anonymous(params Claim[] claims) => new(new ClaimsIdentity(claims));

  // Monta o pipeline com o middleware e um endpoint que lê o tenant da requisição
  private static RequestDelegate Pipeline(IServiceProvider provider, RequestDelegate? endpoint = null)
  {
    var app = new ApplicationBuilder(provider);

    app.UseTooarkTenant();
    app.Run(endpoint ?? (_ => Task.CompletedTask));

    return app.Build();
  }

  // Executa uma requisição em um escopo próprio e devolve o tenant que o endpoint enxergou
  private static async Task<Guid?> SendAsync(IServiceProvider provider, ClaimsPrincipal user, CancellationToken aborted)
  {
    Guid? seen = null;

    var pipeline = Pipeline(provider, context =>
    {
      seen = context.RequestServices.GetRequiredService<ITenantProvider>().TenantId;

      return Task.CompletedTask;
    });

    await using var scope = provider.CreateAsyncScope();

    var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, User = user, RequestAborted = aborted };

    await pipeline(context);

    return seen;
  }

  #region Registro

  // Testa se o registro traz as opções com o padrão, o contexto com escopo e o ITenantProvider como a mesma instância
  [Fact]
  public void AddTooarkTenant_ShouldRegisterDefaults()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    var returned = services.AddTooarkTenant();

    using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    using var scope = provider.CreateScope();

    // Assert
    Assert.Same(services, returned);
    Assert.Equal("tid", provider.GetRequiredService<IOptions<TooarkTenantOptions>>().Value.ClaimType);
    Assert.Equal(TooarkTenantOptions.DefaultClaimType, new TooarkTenantOptions().ClaimType);
    Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services, service => service.ServiceType == typeof(TenantContext)).Lifetime);
    Assert.Equal(ServiceLifetime.Scoped, Assert.Single(services, service => service.ServiceType == typeof(ITenantProvider)).Lifetime);
    Assert.Same(scope.ServiceProvider.GetRequiredService<TenantContext>(), scope.ServiceProvider.GetRequiredService<ITenantProvider>());
    Assert.IsType<GuidTenantResolver>(scope.ServiceProvider.GetRequiredService<ITenantResolver>());
  }

  // Testa se a ação de configuração altera a claim
  [Fact]
  public void AddTooarkTenant_ShouldApplyConfigure()
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant(options => options.ClaimType = "org_id"));

    // Act
    var options = provider.GetRequiredService<IOptions<TooarkTenantOptions>>().Value;

    // Assert
    Assert.Equal("org_id", options.ClaimType);
  }

  // Confere as opções como o host faz ao subir (ValidateOnStart)
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  // Testa se a claim vazia impede a aplicação de subir
  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("   ")]
  public void AddTooarkTenant_ShouldThrowOnStart_WhenClaimTypeIsEmpty(string? claimType)
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkTenant(options => options.ClaimType = claimType!);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Tenant.ClaimTypeRequired", exception.Message);
  }

  // Testa se a claim apagada num services.Configure à parte também impede a aplicação de subir: o middleware lê as
  // opções finais
  [Fact]
  public void AddTooarkTenant_WithClaimTypeClearedInASeparateConfigure_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkTenant();
    services.Configure<TooarkTenantOptions>(options => options.ClaimType = " ");

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Contains("Options.Tenant.ClaimTypeRequired", exception.Message);
  }

  // Testa se a claim informada só num PostConfigure à parte deixa a aplicação subir e chega às opções do middleware
  [Fact]
  public void AddTooarkTenant_WithClaimTypeFromAPostConfigure_ShouldStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkTenant(options => options.ClaimType = "");
    services.PostConfigure<TooarkTenantOptions>(options => options.ClaimType = "org_id");
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

    // Assert
    Assert.Null(exception);
    Assert.Equal("org_id", provider.GetRequiredService<IOptions<TooarkTenantOptions>>().Value.ClaimType);
  }

  // Testa se a versão genérica registra o resolvedor da aplicação com escopo
  [Fact]
  public void AddTooarkTenant_ShouldRegisterApplicationResolver_WhenTypeIsInformed()
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant<OrganizationResolver>(options => options.ClaimType = "org_id"));
    using var scope = provider.CreateScope();

    // Act
    var resolver = scope.ServiceProvider.GetRequiredService<ITenantResolver>();

    // Assert
    Assert.IsType<OrganizationResolver>(resolver);
    Assert.Same(resolver, scope.ServiceProvider.GetRequiredService<ITenantResolver>());
    Assert.Equal("org_id", provider.GetRequiredService<IOptions<TooarkTenantOptions>>().Value.ClaimType);
  }

  // Testa se os registros feitos pela aplicação prevalecem sobre os do pacote
  [Fact]
  public void AddTooarkTenant_ShouldKeepApplicationRegistrations()
  {
    // Arrange
    var services = new ServiceCollection();

    services.AddSingleton<ITenantProvider, ApplicationTenantProvider>();
    services.AddScoped<ITenantResolver, EmptyResolver>();

    // Act
    services.AddTooarkTenant<OrganizationResolver>();

    // Assert
    Assert.Equal(typeof(ApplicationTenantProvider), Assert.Single(services, service => service.ServiceType == typeof(ITenantProvider)).ImplementationType);
    Assert.Equal(typeof(EmptyResolver), Assert.Single(services, service => service.ServiceType == typeof(ITenantResolver)).ImplementationType);
    Assert.Single(services, service => service.ServiceType == typeof(TenantContext));
  }

  // Testa se os argumentos nulos são rejeitados
  [Fact]
  public void Registration_ShouldThrow_WhenArgumentIsNull()
  {
    // Act & Assert
    Assert.Throws<ArgumentNullException>(() => Tooark.AspNetCore.Injections.TooarkDependencyInjection.AddTooarkTenant(null!));
    Assert.Throws<ArgumentNullException>(() => Tooark.AspNetCore.Injections.TooarkDependencyInjection.AddTooarkTenant<OrganizationResolver>(null!));
    Assert.Throws<ArgumentNullException>(() => TooarkApplicationBuilderExtensions.UseTooarkTenant(null!));
  }

  // Testa se o middleware sem o registro falha no startup, com a chave própria
  [Fact]
  public void UseTooarkTenant_ShouldThrow_WhenResolutionIsNotRegistered()
  {
    // Arrange
    using var provider = Build(services => services.AddOptions());
    var app = new ApplicationBuilder(provider);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => app.UseTooarkTenant());

    // Assert
    Assert.Contains("Tenant.ResolutionNotRegistered", exception.Message);
  }

  // Testa a conferência na requisição, para o container que não diz de antemão o que está registrado
  [Fact]
  public async Task Middleware_ShouldThrow_WhenRequestServicesDoNotHaveTheResolution()
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant());
    using var other = Build(services => services.AddOptions());

    var pipeline = Pipeline(provider);
    var context = new DefaultHttpContext { RequestServices = other, User = Authenticated(new Claim("tid", TenantA.ToString())) };

    // Act
    var exception = await Assert.ThrowsAsync<InternalServerErrorException>(() => pipeline(context));

    // Assert
    Assert.Contains("Tenant.ResolutionNotRegistered", exception.Message);
  }

  #endregion

  #region Middleware

  // Testa a claim tid do Entra em GUID, com ou sem hífens e entre chaves
  [Theory]
  [InlineData("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")]
  [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
  [InlineData("{aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa}")]
  [InlineData(" aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa ")]
  public async Task Middleware_ShouldResolveTenant_WhenClaimIsGuid(string claim)
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant());

    // Act
    var tenant = await SendAsync(provider, Authenticated(new Claim("tid", claim), new Claim("sub", "usuario")), Token);

    // Assert
    Assert.Equal(TenantA, tenant);
  }

  // Testa a requisição anônima: sem tenant, e o resolvedor nem é chamado, mesmo com a claim numa identidade anônima
  [Fact]
  public async Task Middleware_ShouldLeaveNoTenant_WhenUserIsNotAuthenticated()
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant<OrganizationResolver>());

    var pipeline = Pipeline(provider);

    await using var scope = provider.CreateAsyncScope();

    var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, User = Anonymous(new Claim("tid", "org_abc123")) };
    var resolver = (OrganizationResolver)scope.ServiceProvider.GetRequiredService<ITenantResolver>();

    // Act
    await pipeline(context);

    // Assert
    Assert.Null(scope.ServiceProvider.GetRequiredService<TenantContext>().TenantId);
    Assert.Equal(0, resolver.Calls);
  }

  // Testa os usuários autenticados que ficam sem tenant: sem a claim, fora do GUID, com o GUID vazio ou com a claim vazia
  [Theory]
  [InlineData(null)]
  [InlineData("org_abc123")]
  [InlineData("00000000-0000-0000-0000-000000000000")]
  [InlineData("   ")]
  public async Task Middleware_ShouldLeaveNoTenant_WhenClaimIsMissingOrInvalid(string? claim)
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant());
    var user = claim is null ? Authenticated(new Claim("sub", "usuario")) : Authenticated(new Claim("tid", claim));

    // Act
    var tenant = await SendAsync(provider, user, Token);

    // Assert
    Assert.Null(tenant);
  }

  // Testa a claim com valores diferentes, que deixa o tenant ambíguo, e a claim repetida com o mesmo valor
  [Fact]
  public async Task Middleware_ShouldLeaveNoTenant_WhenClaimHasDifferentValues()
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant());

    var ambiguous = new ClaimsPrincipal([
      new ClaimsIdentity([new Claim("tid", TenantA.ToString())], "Bearer"),
      new ClaimsIdentity([new Claim("tid", TenantB.ToString())], "Cookies")
    ]);
    var repeated = Authenticated(new Claim("tid", TenantA.ToString()), new Claim("tid", TenantA.ToString()));

    // Act
    var fromAmbiguous = await SendAsync(provider, ambiguous, Token);
    var fromRepeated = await SendAsync(provider, repeated, Token);

    // Assert
    Assert.Null(fromAmbiguous);
    Assert.Equal(TenantA, fromRepeated);
  }

  // Testa o resolvedor da aplicação com a claim do Auth0: a organização conhecida vira o tenant interno, a outra não
  [Fact]
  public async Task Middleware_ShouldUseApplicationResolver_WhenClaimIsNotGuid()
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant<OrganizationResolver>(options => options.ClaimType = "org_id"));

    // Act
    var known = await SendAsync(provider, Authenticated(new Claim("org_id", "org_abc123")), Token);
    var unknown = await SendAsync(provider, Authenticated(new Claim("org_id", "org_zzz999")), Token);
    var wrongClaim = await SendAsync(provider, Authenticated(new Claim("tid", "org_abc123")), Token);

    // Assert
    Assert.Equal(TenantB, known);
    Assert.Null(unknown);
    Assert.Null(wrongClaim);
  }

  // Testa se o resolvedor recebe o token de cancelamento da requisição e é chamado uma vez por requisição
  [Fact]
  public async Task Middleware_ShouldCallResolverOnceWithRequestToken()
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant<OrganizationResolver>(options => options.ClaimType = "org_id"));
    using var aborted = new CancellationTokenSource();

    var pipeline = Pipeline(provider, context =>
    {
      // Ler o tenant várias vezes no endpoint não resolve de novo
      _ = context.RequestServices.GetRequiredService<ITenantProvider>().TenantId;
      _ = context.RequestServices.GetRequiredService<ITenantProvider>().TenantId;

      return Task.CompletedTask;
    });

    await using var scope = provider.CreateAsyncScope();

    var context = new DefaultHttpContext
    {
      RequestServices = scope.ServiceProvider,
      User = Authenticated(new Claim("org_id", "org_abc123")),
      RequestAborted = aborted.Token
    };

    // Act
    await pipeline(context);

    // Assert
    var resolver = (OrganizationResolver)scope.ServiceProvider.GetRequiredService<ITenantResolver>();

    Assert.Equal(1, resolver.Calls);
    Assert.Equal(aborted.Token, resolver.ReceivedToken);
  }

  // Testa se o Guid vazio devolvido pelo resolvedor conta como ausente
  [Fact]
  public async Task Middleware_ShouldLeaveNoTenant_WhenResolverReturnsEmpty()
  {
    // Arrange
    using var provider = Build(services => services.AddTooarkTenant<EmptyResolver>());

    // Act
    var tenant = await SendAsync(provider, Authenticated(new Claim("tid", "qualquer")), Token);

    // Assert
    Assert.Null(tenant);
  }

  #endregion

  #region Resolvedor padrão e contexto

  // Testa o resolvedor padrão diretamente
  [Theory]
  [InlineData("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", true)]
  [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", true)]
  [InlineData("(aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa)", true)]
  [InlineData("org_abc123", false)]
  [InlineData("00000000-0000-0000-0000-000000000000", false)]
  [InlineData("", false)]
  public async Task GuidTenantResolver_ShouldAcceptOnlyNonEmptyGuids(string value, bool valid)
  {
    // Act
    var tenant = await new GuidTenantResolver().ResolveAsync(value, Token);

    // Assert
    Assert.Equal(valid ? TenantA : null, tenant);
  }

  // Testa se o contexto do tenant trata o Guid vazio como ausente e aceita a troca feita pelo código em segundo plano
  [Fact]
  public void TenantContext_ShouldNormalizeEmptyTenant()
  {
    // Arrange
    var context = new TenantContext();

    // Act & Assert
    Assert.Null(context.TenantId);

    context.SetTenantId(TenantA);
    Assert.Equal(TenantA, context.TenantId);

    context.SetTenantId(Guid.Empty);
    Assert.Null(context.TenantId);
  }

  #endregion

  #region Com o Entity Framework Core

  // Testa o caminho completo: o middleware resolve o tenant, o DbContext da requisição filtra e o interceptor carimba
  [Fact]
  public async Task Middleware_ShouldIsolateTenantsInTheDbContext()
  {
    // Arrange
    using var connection = new SqliteConnection("DataSource=:memory:");
    connection.Open();

    using var provider = Build(services =>
    {
      services.AddTooarkTenant();
      services.AddTooarkEntityFrameworkCore(options => options.SystemUserId = Guid.NewGuid());
      services.AddDbContext<TenantDbContext>((sp, options) => options.UseSqlite(connection).AddTooarkInterceptors(sp));
    });

    await using (var scope = provider.CreateAsyncScope())
    {
      await scope.ServiceProvider.GetRequiredService<TenantDbContext>().Database.EnsureCreatedAsync(Token);
    }

    var titles = new List<string>();

    async Task Request(Guid tenant, Func<TenantDbContext, Task> action)
    {
      var pipeline = Pipeline(provider, context => action(context.RequestServices.GetRequiredService<TenantDbContext>()));

      await using var scope = provider.CreateAsyncScope();

      await pipeline(new DefaultHttpContext { RequestServices = scope.ServiceProvider, User = Authenticated(new Claim("tid", tenant.ToString())) });
    }

    // Act - cada tenant cria um chamado sem informar o tenant, e depois lista os chamados
    await Request(TenantA, async db =>
    {
      db.Tickets.Add(new Ticket { Title = "A" });
      await db.SaveChangesAsync(Token);
    });

    await Request(TenantB, async db =>
    {
      db.Tickets.Add(new Ticket { Title = "B" });
      await db.SaveChangesAsync(Token);
    });

    await Request(TenantA, async db => titles.AddRange(await db.Tickets.Select(ticket => ticket.Title).ToListAsync(Token)));

    // Assert
    Assert.Equal(["A"], titles);

    await using var verification = provider.CreateAsyncScope();

    var all = await verification.ServiceProvider.GetRequiredService<TenantDbContext>().Tickets
      .IgnoreQueryFilters([ModelBuilderExtensions.TenantFilterName])
      .ToListAsync(Token);

    Assert.Equal(TenantA, all.Single(ticket => ticket.Title == "A").TenantId);
    Assert.Equal(TenantB, all.Single(ticket => ticket.Title == "B").TenantId);
  }

  // Monta o container com a resolução do tenant, o Entity Framework Core e o banco em memória já criado
  private static async Task<ServiceProvider> BuildWithDbContextAsync(SqliteConnection connection)
  {
    var provider = Build(services =>
    {
      services.AddTooarkTenant();
      services.AddTooarkEntityFrameworkCore(options => options.SystemUserId = Guid.NewGuid());
      services.AddDbContext<TenantDbContext>((sp, options) => options.UseSqlite(connection).AddTooarkInterceptors(sp));
    });

    await using var scope = provider.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<TenantDbContext>().Database.EnsureCreatedAsync(Token);

    return provider;
  }

  // Executa uma requisição do usuário informado, com o middleware, e entrega ao endpoint o DbContext da requisição
  private static async Task RequestAsync(IServiceProvider provider, ClaimsPrincipal user, Func<TenantDbContext, Task> endpoint)
  {
    var pipeline = Pipeline(provider, context => endpoint(context.RequestServices.GetRequiredService<TenantDbContext>()));

    await using var scope = provider.CreateAsyncScope();

    await pipeline(new DefaultHttpContext { RequestServices = scope.ServiceProvider, User = user });
  }

  // Lê os chamados de todos os tenants, como o código administrativo
  private static async Task<List<Ticket>> AllTicketsAsync(IServiceProvider provider)
  {
    await using var scope = provider.CreateAsyncScope();

    return await scope.ServiceProvider.GetRequiredService<TenantDbContext>().Tickets
      .IgnoreQueryFilters([ModelBuilderExtensions.TenantFilterName])
      .ToListAsync(Token);
  }

  // Testa a gravação pelo caminho completo: a requisição de B não inclui no tenant A nem sobrescreve a linha de A pelo
  // identificador
  [Fact]
  public async Task Middleware_ShouldRefuseWritesToAnotherTenantInTheDbContext()
  {
    // Arrange
    using var connection = new SqliteConnection("DataSource=:memory:");
    connection.Open();

    using var provider = await BuildWithDbContextAsync(connection);

    var userA = Authenticated(new Claim("tid", TenantA.ToString()));
    var userB = Authenticated(new Claim("tid", TenantB.ToString()));
    var ticketOfA = new Ticket { Title = "A" };

    await RequestAsync(provider, userA, async db =>
    {
      db.Tickets.Add(ticketOfA);
      await db.SaveChangesAsync(Token);
    });

    // Act
    var insert = await Assert.ThrowsAsync<InternalServerErrorException>(() => RequestAsync(provider, userB, async db =>
    {
      db.Tickets.Add(new Ticket(TenantA) { Title = "Incluído por B" });
      await db.SaveChangesAsync(Token);
    }));

    // A entidade desconectada alega o tenant de B: o TenantId é token de concorrência, e o UPDATE não acha a linha
    await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => RequestAsync(provider, userB, async db =>
    {
      db.Tickets.Update(new Ticket(ticketOfA.Id, TenantB, Guid.NewGuid()) { Title = "Sobrescrito por B" });
      await db.SaveChangesAsync(Token);
    }));

    // Assert
    var stored = Assert.Single(await AllTicketsAsync(provider));

    Assert.Contains("Entities.Tenant.Mismatch;Ticket", insert.Message);
    Assert.Equal("A", stored.Title);
    Assert.Equal(TenantA, stored.TenantId);
  }

  // Testa a requisição sem tenant resolvido, anônima ou autenticada sem a claim: não lê nada e não inclui sem tenant, mas
  // aceita o tenant informado pela aplicação, como o job em segundo plano; o endpoint que grava precisa exigir um tenant
  // resolvido, e não só o usuário autenticado
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Middleware_ShouldAcceptInformedTenant_WhenRequestHasNoTenant(bool authenticated)
  {
    // Arrange
    using var connection = new SqliteConnection("DataSource=:memory:");
    connection.Open();

    using var provider = await BuildWithDbContextAsync(connection);

    var user = authenticated ? Authenticated(new Claim("sub", "usuario")) : Anonymous();
    var seen = new List<Ticket>();

    await RequestAsync(provider, Authenticated(new Claim("tid", TenantA.ToString())), async db =>
    {
      db.Tickets.Add(new Ticket { Title = "A" });
      await db.SaveChangesAsync(Token);
    });

    // Act
    await RequestAsync(provider, user, async db => seen.AddRange(await db.Tickets.ToListAsync(Token)));

    var withoutTenant = await Assert.ThrowsAsync<InternalServerErrorException>(() => RequestAsync(provider, user, async db =>
    {
      db.Tickets.Add(new Ticket { Title = "Sem tenant" });
      await db.SaveChangesAsync(Token);
    }));

    await RequestAsync(provider, user, async db =>
    {
      db.Tickets.Add(new Ticket(TenantB) { Title = "Informado" });
      await db.SaveChangesAsync(Token);
    });

    // Assert
    var all = await AllTicketsAsync(provider);

    Assert.Empty(seen);
    Assert.Contains("Entities.Tenant.NotResolved;Ticket", withoutTenant.Message);
    Assert.Equal(TenantB, all.Single(ticket => ticket.Title == "Informado").TenantId);
    Assert.Equal(2, all.Count);
  }

  #endregion
}

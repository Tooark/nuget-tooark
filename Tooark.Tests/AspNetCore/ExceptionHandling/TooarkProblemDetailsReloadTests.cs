using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tooark.AspNetCore.ExceptionHandling;
using Tooark.AspNetCore.Injections;
using Tooark.Exceptions;

namespace Tooark.Tests.AspNetCore.ExceptionHandling;

/// <summary>
/// Testes da recarga da configuração depois do início nas <see cref="TooarkProblemDetailsOptions"/>.
/// </summary>
/// <remarks>
/// Diferente das opções dos demais pacotes, que ficam congeladas no valor conferido no início, as do Problem Details
/// acompanham a recarga: cada valor novo passa pela leitura estrita da seção e pela conferência dos níveis, e o que falha
/// é descartado, com um aviso no log, e o último conferido continua valendo.
/// </remarks>
public class TooarkProblemDetailsReloadTests
{
  #region Helpers

  // Categoria do logger do manipulador
  private static readonly string HandlerCategory = typeof(TooarkExceptionHandler).FullName!;

  // Categoria do aviso da recarga recusada
  private static readonly string OptionsCategory = typeof(TooarkProblemDetailsOptions).FullName!;

  /// <summary>
  /// Monta a configuração com uma fonte em memória que o teste troca e recarrega, como um arquivo com
  /// <c>reloadOnChange</c>.
  /// </summary>
  /// <param name="values">Valores da configuração.</param>
  /// <returns>A configuração e a fonte em memória.</returns>
  private static (IConfigurationRoot Root, MemoryConfigurationProvider Source) Reloadable(params (string Key, string Value)[] values)
  {
    var root = new ConfigurationBuilder()
      .AddInMemoryCollection(values.ToDictionary(pair => pair.Key, pair => (string?)pair.Value))
      .Build();

    return (root, root.Providers.OfType<MemoryConfigurationProvider>().Single());
  }

  /// <summary>
  /// Monta o container com o log capturado e executa a conferência do início da aplicação, como o host faz.
  /// </summary>
  /// <param name="register">Registro do Problem Details e o que mais o teste precisar.</param>
  /// <param name="logging">Se o log é registrado.</param>
  /// <returns>O container e o log capturado.</returns>
  private static (ServiceProvider Provider, CapturingLoggerProvider Capture) Start(Action<IServiceCollection> register, bool logging = true)
  {
    var capture = new CapturingLoggerProvider();
    var services = new ServiceCollection();

    if (logging)
    {
      services.AddLogging(builder => builder.AddProvider(capture).SetMinimumLevel(LogLevel.Trace));
    }

    register(services);

    var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();

    return (provider, capture);
  }

  /// <summary>
  /// Responde um 404 do Tooark pelo manipulador e devolve o nível em que ele foi registrado no log.
  /// </summary>
  /// <param name="provider">O container.</param>
  /// <param name="capture">O log capturado.</param>
  /// <returns>O nível da entrada do manipulador.</returns>
  private static async Task<LogLevel> NotFoundLevelAsync(ServiceProvider provider, CapturingLoggerProvider capture)
  {
    var handler = provider.GetServices<IExceptionHandler>().OfType<TooarkExceptionHandler>().Single();
    var context = ProblemDetailsTestHelper.CreateContext(provider);
    var before = capture.Entries.Count(entry => entry.Category == HandlerCategory);

    await handler.TryHandleAsync(context, new NotFoundException("User.NotFound"), TestContext.Current.CancellationToken);

    var entries = capture.Entries.Where(entry => entry.Category == HandlerCategory).ToList();
    Assert.Equal(before + 1, entries.Count);

    return entries[^1].Level;
  }

  /// <summary>
  /// Os avisos de recarga recusada registrados no log.
  /// </summary>
  /// <param name="capture">O log capturado.</param>
  /// <returns>As entradas do aviso.</returns>
  private static List<CapturingLoggerProvider.Entry> Rejections(CapturingLoggerProvider capture) =>
    [.. capture.Entries.Where(entry => entry.Category == OptionsCategory)];

  /// <summary>
  /// Escreve um problema de validação pelo serviço de Problem Details e devolve o tipo do <c>errors</c> do corpo:
  /// lista quando convertido para o formato do Tooark, objeto no formato do ASP.NET Core.
  /// </summary>
  /// <param name="provider">O container.</param>
  /// <returns>O tipo do <c>errors</c>.</returns>
  private static async Task<JsonValueKind> ValidationErrorsKindAsync(ServiceProvider provider)
  {
    var context = ProblemDetailsTestHelper.CreateContext(provider, "/users");
    context.Response.StatusCode = StatusCodes.Status400BadRequest;

    await provider.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
    {
      HttpContext = context,
      ProblemDetails = new HttpValidationProblemDetails(new Dictionary<string, string[]>
      {
        ["Email"] = ["The Email field is required."]
      })
    });

    using var body = await ProblemDetailsTestHelper.ReadBodyAsync(context);

    return body.RootElement.GetProperty("errors").ValueKind;
  }

  #endregion

  #region Configuration overload

  // Testa se um nível novo, recarregado depois do início, chega ao log do manipulador sem aviso
  [Fact]
  public async Task AddTooarkProblemDetails_WithAValidReload_ShouldLogAtTheNewLevel()
  {
    // Arrange
    var (root, source) = Reloadable();
    var (provider, capture) = Start(services => services.AddTooarkProblemDetails(root));
    await using var _ = provider;
    var started = await NotFoundLevelAsync(provider, capture);

    // Act
    source.Set("ProblemDetails:ClientErrorLogLevel", "Warning");
    var reload = Record.Exception(root.Reload);
    var reloaded = await NotFoundLevelAsync(provider, capture);

    // Assert
    Assert.Null(reload);
    Assert.Equal(LogLevel.Information, started);
    Assert.Equal(LogLevel.Warning, reloaded);
    Assert.Empty(Rejections(capture));
  }

  // Testa se um valor novo inválido (nível fora do LogLevel, chave desconhecida ou valor que o binder não converte) não
  // lança a exceção dentro do aviso de mudança, é descartado com um aviso no log e mantém o nível conferido
  [Theory]
  [InlineData("ProblemDetails:ClientErrorLogLevel", "9", "Options.ProblemDetails.LogLevelInvalid;ClientErrorLogLevel;9")]
  [InlineData("ProblemDetails:StatusCodeLogLevels:404", "42", "Options.ProblemDetails.LogLevelInvalid;StatusCodeLogLevels:404;42")]
  [InlineData("ProblemDetails:Desconhecida", "1", "Options.Configuration.UnknownKey;ProblemDetails;Desconhecida")]
  [InlineData("ProblemDetails:ConvertValidationProblems", "talvez", "ProblemDetails:ConvertValidationProblems")]
  public async Task AddTooarkProblemDetails_WithAnInvalidReload_ShouldKeepTheCheckedValueAndWarn(string key, string value, string reason)
  {
    // Arrange
    var (root, source) = Reloadable(("ProblemDetails:ClientErrorLogLevel", "Warning"));
    var (provider, capture) = Start(services => services.AddTooarkProblemDetails(root));
    await using var _ = provider;

    // Act
    source.Set(key, value);
    var reload = Record.Exception(root.Reload);
    var level = await NotFoundLevelAsync(provider, capture);

    // Assert
    Assert.Null(reload);
    Assert.Equal(LogLevel.Warning, level);

    var rejection = Assert.Single(Rejections(capture));
    Assert.Equal(LogLevel.Warning, rejection.Level);
    Assert.NotNull(rejection.Exception);
    Assert.Contains(reason, rejection.Exception.Message);
    Assert.Contains(rejection.Exception.Message, rejection.Message);
  }

  // Testa se um valor válido recarregado depois de um recusado volta a valer, e se a mesma falha recarregada de novo não
  // repete o aviso
  [Fact]
  public async Task AddTooarkProblemDetails_WithAValidReloadAfterARejectedOne_ShouldApplyIt()
  {
    // Arrange
    var (root, source) = Reloadable();
    var (provider, capture) = Start(services => services.AddTooarkProblemDetails(root));
    await using var _ = provider;

    // Act
    source.Set("ProblemDetails:ClientErrorLogLevel", "9");
    root.Reload();
    root.Reload();
    var rejected = await NotFoundLevelAsync(provider, capture);
    source.Set("ProblemDetails:ClientErrorLogLevel", "Error");
    root.Reload();
    var applied = await NotFoundLevelAsync(provider, capture);

    // Assert
    Assert.Equal(LogLevel.Information, rejected);
    Assert.Equal(LogLevel.Error, applied);
    Assert.Single(Rejections(capture));
  }

  // Testa se a mesma falha avisada, depois de um valor que passa, é avisada de novo
  [Fact]
  public void AddTooarkProblemDetails_WithTheSameFailureAfterAValidReload_ShouldWarnAgain()
  {
    // Arrange
    var (root, source) = Reloadable();
    var (provider, capture) = Start(services => services.AddTooarkProblemDetails(root));
    using var _ = provider;

    // Act
    source.Set("ProblemDetails:ClientErrorLogLevel", "9");
    root.Reload();
    source.Set("ProblemDetails:ClientErrorLogLevel", "Debug");
    root.Reload();
    source.Set("ProblemDetails:ClientErrorLogLevel", "9");
    root.Reload();

    // Assert
    Assert.Equal(2, Rejections(capture).Count);
    Assert.Equal(LogLevel.Debug, provider.GetRequiredService<IOptionsMonitor<TooarkProblemDetailsOptions>>().CurrentValue.ClientErrorLogLevel);
  }

  // Testa se a conversão dos problemas de validação desligada por uma recarga deixa de converter, e volta quando
  // religada
  [Fact]
  public async Task AddTooarkProblemDetails_WhenAReloadTurnsTheConversionOff_ShouldStopConverting()
  {
    // Arrange
    var (root, source) = Reloadable();
    var (provider, _) = Start(services => services.AddTooarkProblemDetails(root));
    await using var __ = provider;
    var started = await ValidationErrorsKindAsync(provider);

    // Act
    source.Set("ProblemDetails:ConvertValidationProblems", "false");
    root.Reload();
    var off = await ValidationErrorsKindAsync(provider);
    source.Set("ProblemDetails:ConvertValidationProblems", "true");
    root.Reload();
    var on = await ValidationErrorsKindAsync(provider);

    // Assert
    Assert.Equal(JsonValueKind.Array, started);
    Assert.Equal(JsonValueKind.Object, off);
    Assert.Equal(JsonValueKind.Array, on);
  }

  // Testa se o IOptionsSnapshot, que monta as opções de novo a cada escopo, recebe o último valor conferido e não repete
  // o aviso a cada escopo
  [Fact]
  public void AddTooarkProblemDetails_WithAnInvalidValueInPlace_ShouldWarnOnceAcrossScopes()
  {
    // Arrange
    var (root, source) = Reloadable(("ProblemDetails:ClientErrorLogLevel", "Warning"));
    var (provider, capture) = Start(services => services.AddTooarkProblemDetails(root));
    using var _ = provider;

    // Act
    source.Set("ProblemDetails:ClientErrorLogLevel", "9");
    root.Reload();
    var levels = Enumerable.Range(0, 3).Select(_ =>
    {
      using var scope = provider.CreateScope();

      return scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<TooarkProblemDetailsOptions>>().Value.ClientErrorLogLevel;
    }).ToList();

    // Assert
    Assert.All(levels, level => Assert.Equal(LogLevel.Warning, level));
    Assert.Single(Rejections(capture));
  }

  // Testa se, sem log registrado, a recarga recusada não lança e mantém o valor conferido
  [Fact]
  public void AddTooarkProblemDetails_WithoutLogging_ShouldKeepTheCheckedValueWithoutThrowing()
  {
    // Arrange
    var (root, source) = Reloadable(("ProblemDetails:ServerErrorLogLevel", "Critical"));
    var (provider, _) = Start(services => services.AddTooarkProblemDetails(root), logging: false);
    using var __ = provider;
    var monitor = provider.GetRequiredService<IOptionsMonitor<TooarkProblemDetailsOptions>>();

    // Act
    source.Set("ProblemDetails:ServerErrorLogLevel", "7");
    var reload = Record.Exception(root.Reload);

    // Assert
    Assert.Null(reload);
    Assert.Equal(LogLevel.Critical, monitor.CurrentValue.ServerErrorLogLevel);
  }

  // Testa se a sobrecarga com a configuração chamada duas vezes, junto com o Configure da aplicação sobre a mesma seção,
  // avisa uma vez só a recarga recusada, mesmo com mais de um aviso de mudança
  [Fact]
  public void AddTooarkProblemDetails_WithTheOverloadAndTheApplicationConfigure_ShouldWarnOncePerRejectedReload()
  {
    // Arrange
    var (root, source) = Reloadable();
    var (provider, capture) = Start(services =>
    {
      services.AddTooarkProblemDetails(root);
      services.AddTooarkProblemDetails(root);
      services.Configure<TooarkProblemDetailsOptions>(root.GetSection(TooarkProblemDetailsOptions.Section));
    });
    using var _ = provider;

    // Act
    source.Set("ProblemDetails:ServerErrorLogLevel", "7");
    var reload = Record.Exception(root.Reload);

    // Assert
    // Uma fonte de aviso da sobrecarga, chamada duas vezes, e a do Configure da aplicação
    Assert.Null(reload);
    Assert.Single(Rejections(capture));
    Assert.Equal(2, provider.GetServices<IOptionsChangeTokenSource<TooarkProblemDetailsOptions>>().Count());
  }

  #endregion

  #region Application Configure

  // Testa se, sem a sobrecarga com a configuração, o Configure da aplicação sobre uma seção também faz as opções
  // acompanharem a recarga, com a mesma conferência
  [Fact]
  public async Task AddTooarkProblemDetails_WithTheApplicationConfigureOfASection_ShouldFollowTheReload()
  {
    // Arrange
    var (root, source) = Reloadable();
    var (provider, capture) = Start(services =>
    {
      services.AddTooarkProblemDetails();
      services.Configure<TooarkProblemDetailsOptions>(root.GetSection(TooarkProblemDetailsOptions.Section));
    });
    await using var _ = provider;

    // Act
    source.Set("ProblemDetails:ClientErrorLogLevel", "Warning");
    root.Reload();
    var applied = await NotFoundLevelAsync(provider, capture);
    source.Set("ProblemDetails:ClientErrorLogLevel", "9");
    var reload = Record.Exception(root.Reload);
    var kept = await NotFoundLevelAsync(provider, capture);

    // Assert
    Assert.Null(reload);
    Assert.Equal(LogLevel.Warning, applied);
    Assert.Equal(LogLevel.Warning, kept);
    Assert.Single(Rejections(capture));
  }

  #endregion

  #region Without host

  // Testa se, sem host e sem valor conferido, a falha segue a cada leitura em vez de ser descartada: não há valor
  // anterior para manter
  [Fact]
  public void AddTooarkProblemDetails_WithoutHostAndAnInvalidValue_ShouldThrowOnEveryRead()
  {
    // Arrange
    var (root, _) = Reloadable(("ProblemDetails:ClientErrorLogLevel", "9"));
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddTooarkProblemDetails(root);
    using var provider = services.BuildServiceProvider();
    var monitor = provider.GetRequiredService<IOptionsMonitor<TooarkProblemDetailsOptions>>();

    // Act
    var first = Assert.Throws<InternalServerErrorException>(() => monitor.CurrentValue);
    var second = Assert.Throws<InternalServerErrorException>(() => monitor.CurrentValue);

    // Assert
    Assert.Equal("Options.ProblemDetails.LogLevelInvalid;ClientErrorLogLevel;9", first.Message);
    Assert.Equal(first.Message, second.Message);
  }

  #endregion
}

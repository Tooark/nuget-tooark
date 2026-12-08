using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tooark.AspNetCore.ExceptionHandling;
using Tooark.AspNetCore.Injections;
using Tooark.Exceptions;

namespace Tooark.Tests.AspNetCore.Injections;

/// <summary>
/// Testes do registro do Problem Details pelo AddTooarkProblemDetails.
/// </summary>
public class ProblemDetailsInjectionTests
{
  // Testa se o registro traz o serviço de Problem Details do ASP.NET Core e o manipulador do Tooark
  [Fact]
  public void AddTooarkProblemDetails_ShouldRegisterServiceAndHandler()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddLogging();

    // Act
    services.AddTooarkProblemDetails();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.NotNull(provider.GetService<IProblemDetailsService>());
    Assert.Single(provider.GetServices<IExceptionHandler>().OfType<TooarkExceptionHandler>());
  }

  // Testa se chamar o registro duas vezes mantém um único manipulador: dois iguais responderiam a mesma exceção
  [Fact]
  public void AddTooarkProblemDetails_ShouldBeIdempotent()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddLogging();

    // Act
    services.AddTooarkProblemDetails();
    services.AddTooarkProblemDetails();

    // Assert
    Assert.Single(services, descriptor =>
      descriptor.ServiceType == typeof(IExceptionHandler) && descriptor.ImplementationType == typeof(TooarkExceptionHandler));
  }

  // Testa se a configuração das opções do ASP.NET Core chega ao container
  [Fact]
  public void AddTooarkProblemDetails_ShouldApplyConfigure()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddLogging();

    // Act
    services.AddTooarkProblemDetails(options => options.CustomizeProblemDetails = problem => problem.ProblemDetails.Title = "x");
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.NotNull(provider.GetRequiredService<IOptions<ProblemDetailsOptions>>().Value.CustomizeProblemDetails);
  }

  // Testa se o manipulador é construído sem o logging e sem o localizador no container: todos são opcionais
  [Fact]
  public void AddTooarkProblemDetails_ShouldResolveHandler_WithoutOptionalServices()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkProblemDetails();
    using var provider = services.BuildServiceProvider();

    // Act
    var handlers = provider.GetServices<IExceptionHandler>();

    // Assert
    Assert.Single(handlers.OfType<TooarkExceptionHandler>());
  }

  // Monta a configuração a partir dos pares informados
  private static IConfiguration Configuration(params (string Key, string? Value)[] values) =>
    new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(pair => pair.Key, pair => pair.Value)).Build();

  // Testa se a sobrecarga com IConfiguration lê a seção nas opções do container e registra o mesmo que a outra
  [Fact]
  public void AddTooarkProblemDetails_WithConfiguration_ShouldBindSectionAndRegisterHandler()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddLogging();
    var configuration = Configuration(
      ("ProblemDetails:ClientErrorLogLevel", "Warning"),
      ("ProblemDetails:ServerErrorLogLevel", "Critical"),
      ("ProblemDetails:StatusCodeLogLevels:404", "Debug"),
      ("ProblemDetails:StatusCodeLogLevels:401", "None"),
      ("ProblemDetails:ConvertValidationProblems", "false"));

    // Act
    services.AddTooarkProblemDetails(configuration);
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<TooarkProblemDetailsOptions>>().Value;

    // Assert
    Assert.Equal("ProblemDetails", TooarkProblemDetailsOptions.Section);
    Assert.Equal(LogLevel.Warning, options.ClientErrorLogLevel);
    Assert.Equal(LogLevel.Critical, options.ServerErrorLogLevel);
    Assert.Equal(LogLevel.Debug, options.StatusCodeLogLevels[404]);
    Assert.Equal(LogLevel.None, options.StatusCodeLogLevels[401]);
    Assert.False(options.ConvertValidationProblems);
    Assert.NotNull(provider.GetService<IProblemDetailsService>());
    Assert.Single(provider.GetServices<IExceptionHandler>().OfType<TooarkExceptionHandler>());
  }

  // Testa se, sem a seção, as opções ficam nos padrões
  [Fact]
  public void AddTooarkProblemDetails_WithConfiguration_ShouldKeepDefaults_WhenSectionIsMissing()
  {
    // Arrange
    var services = new ServiceCollection();
    var defaults = new TooarkProblemDetailsOptions();

    // Act
    services.AddTooarkProblemDetails(Configuration());
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<TooarkProblemDetailsOptions>>().Value;

    // Assert
    Assert.Equal(defaults.ClientErrorLogLevel, options.ClientErrorLogLevel);
    Assert.Equal(defaults.ServerErrorLogLevel, options.ServerErrorLogLevel);
    Assert.Empty(options.StatusCodeLogLevels);
    Assert.True(options.ConvertValidationProblems);
  }

  // Testa se a ação programática roda depois da seção, uma única vez sobre as opções do container
  [Fact]
  public void AddTooarkProblemDetails_WithConfiguration_ShouldApplyConfigureAfterSection()
  {
    // Arrange
    var services = new ServiceCollection();
    var calls = 0;
    var configuration = Configuration(
      ("ProblemDetails:ClientErrorLogLevel", "Warning"),
      ("ProblemDetails:StatusCodeLogLevels:404", "Debug"));

    // Act
    services.AddTooarkProblemDetails(configuration, options =>
    {
      calls++;
      options.ClientErrorLogLevel = LogLevel.Error;
      options.StatusCodeLogLevels[409] = LogLevel.Trace;
    });
    var callsAtRegistration = calls;
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<TooarkProblemDetailsOptions>>().Value;

    // Assert
    Assert.Equal(1, callsAtRegistration);
    Assert.Equal(2, calls);
    Assert.Equal(LogLevel.Error, options.ClientErrorLogLevel);
    Assert.Equal(LogLevel.Debug, options.StatusCodeLogLevels[404]);
    Assert.Equal(LogLevel.Trace, options.StatusCodeLogLevels[409]);
  }

  // Testa se um Configure das opções registrado pela aplicação continua valendo na ordem do registro: o de antes perde
  // para a seção, e o de depois vence
  [Fact]
  public void AddTooarkProblemDetails_WithConfiguration_ShouldKeepApplicationConfigureInRegistrationOrder()
  {
    // Arrange
    var services = new ServiceCollection();
    var configuration = Configuration(("ProblemDetails:ClientErrorLogLevel", "Warning"));

    // Act
    services.Configure<TooarkProblemDetailsOptions>(options =>
    {
      options.ClientErrorLogLevel = LogLevel.Debug;
      options.ServerErrorLogLevel = LogLevel.Critical;
    });
    services.AddTooarkProblemDetails(configuration);
    services.Configure<TooarkProblemDetailsOptions>(options => options.ConvertValidationProblems = false);
    using var provider = services.BuildServiceProvider();
    var options = provider.GetRequiredService<IOptions<TooarkProblemDetailsOptions>>().Value;

    // Assert
    Assert.Equal(LogLevel.Warning, options.ClientErrorLogLevel);
    Assert.Equal(LogLevel.Critical, options.ServerErrorLogLevel);
    Assert.False(options.ConvertValidationProblems);
  }

  // Confere as opções como o host faz ao subir (ValidateOnStart)
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  // Testa se um nível do log que não é um valor de LogLevel impede o início da aplicação
  [Theory]
  [InlineData("ProblemDetails:ClientErrorLogLevel", "99", "ClientErrorLogLevel;99")]
  [InlineData("ProblemDetails:ServerErrorLogLevel", "7", "ServerErrorLogLevel;7")]
  [InlineData("ProblemDetails:StatusCodeLogLevels:404", "42", "StatusCodeLogLevels:404;42")]
  public void AddTooarkProblemDetails_WithConfiguration_ShouldThrowOnStart_WhenLogLevelIsNotDefined(
    string key,
    string value,
    string parameters
  )
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkProblemDetails(Configuration((key, value)));

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal($"Options.ProblemDetails.LogLevelInvalid;{parameters}", exception.Message);
  }

  // Testa se o nível inválido informado pela ação programática também impede o início da aplicação
  [Fact]
  public void AddTooarkProblemDetails_WithConfiguration_ShouldThrowOnStart_WhenConfigureSetsUndefinedLogLevel()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkProblemDetails(Configuration(), options => options.ServerErrorLogLevel = (LogLevel)10);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.ProblemDetails.LogLevelInvalid;ServerErrorLogLevel;10", exception.Message);
  }

  // Testa se um nível inválido num services.Configure da aplicação, só por código e sem a seção, também impede o
  // início da aplicação: ele quebraria o log da exceção respondida
  [Fact]
  public void AddTooarkProblemDetails_WithUndefinedLogLevelFromASeparateConfigure_ShouldThrowOnStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkProblemDetails();
    services.Configure<TooarkProblemDetailsOptions>(options => options.StatusCodeLogLevels[409] = (LogLevel)42);

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(services));

    // Assert
    Assert.Equal("Options.ProblemDetails.LogLevelInvalid;StatusCodeLogLevels:409;42", exception.Message);
  }

  // Testa se um nível inválido da seção corrigido num PostConfigure à parte deixa a aplicação subir, com o nível final
  [Fact]
  public void AddTooarkProblemDetails_WithLogLevelFixedInAPostConfigure_ShouldStart()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddTooarkProblemDetails(Configuration(("ProblemDetails:ClientErrorLogLevel", "99")));
    services.PostConfigure<TooarkProblemDetailsOptions>(options => options.ClientErrorLogLevel = LogLevel.Warning);
    using var provider = services.BuildServiceProvider();

    // Act
    var exception = Record.Exception(provider.GetRequiredService<IStartupValidator>().Validate);

    // Assert
    Assert.Null(exception);
    Assert.Equal(LogLevel.Warning, provider.GetRequiredService<IOptions<TooarkProblemDetailsOptions>>().Value.ClientErrorLogLevel);
  }

  // Testa se chamar o registro mais de uma vez deixa uma só conferência das opções
  [Fact]
  public void AddTooarkProblemDetails_CalledTwice_ShouldRegisterASingleValidator()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkProblemDetails();
    services.AddTooarkProblemDetails(Configuration());

    // Assert
    Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IValidateOptions<TooarkProblemDetailsOptions>));
  }

  // Testa se a sobrecarga com IConfiguration recusa a coleção de serviços e a configuração nulas
  [Fact]
  public void AddTooarkProblemDetails_WithConfiguration_ShouldThrow_WhenArgumentsAreNull()
  {
    // Arrange
    IServiceCollection? services = null;

    // Act
    var withoutServices = Assert.Throws<ArgumentNullException>(() => services!.AddTooarkProblemDetails(Configuration()));
    var withoutConfiguration = Assert.Throws<ArgumentNullException>(
      () => new ServiceCollection().AddTooarkProblemDetails((IConfiguration)null!));

    // Assert
    Assert.Equal("services", withoutServices.ParamName);
    Assert.Equal("configuration", withoutConfiguration.ParamName);
  }
}

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Tooark.Extensions;
using Tooark.Extensions.Factories;
using Tooark.Extensions.Injections;

namespace Tooark.Tests.Extensions.Injections;

public class TooarkJsonStringLocalizerDependencyInjectionTests
{
  // Teste para verificar se o método AddJsonStringLocalizer adiciona os serviços corretamente.
  [Fact]
  public void AddJsonStringLocalizer_ShouldRegisterServices()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddJsonStringLocalizer();
    var serviceProvider = services.BuildServiceProvider();
    var localizerFactory = serviceProvider.GetService<IStringLocalizerFactory>();
    var localizer = serviceProvider.GetService<IStringLocalizer>();

    // Assert
    Assert.NotNull(localizerFactory);
    Assert.IsType<JsonStringLocalizerFactory>(localizerFactory);
    Assert.NotNull(localizer);
  }

  // Teste para verificar se o método AddJsonStringLocalizer adiciona os serviços corretamente sem nenhum registro previo.
  [Fact]
  public void AddJsonStringLocalizer_ShouldRegisterServices_WithMock()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddJsonStringLocalizer();
    var serviceProvider = services.BuildServiceProvider();
    var localizerFactory = serviceProvider.GetService<IStringLocalizerFactory>();
    var localizer = serviceProvider.GetService<IStringLocalizer>();

    // Assert
    Assert.NotNull(localizerFactory);
    Assert.IsType<JsonStringLocalizerFactory>(localizerFactory);
    Assert.NotNull(localizer);
  }

  // Testa que a coleção de serviços nula lança ArgumentNullException
  [Fact]
  public void AddJsonStringLocalizer_ShouldThrow_WhenServicesIsNull()
  {
    // Arrange
    IServiceCollection services = null!;

    // Act
    var exception = Assert.Throws<ArgumentNullException>(() => services.AddJsonStringLocalizer());

    // Assert
    Assert.Equal("services", exception.ParamName);
  }

  // Testa que chamar o registro várias vezes resolve a fábrica, o localizador e a pasta de recursos do Tooark
  [Fact]
  public void AddJsonStringLocalizer_ShouldResolveTooarkServices_WhenCalledRepeatedly()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddJsonStringLocalizer();
    services.AddJsonStringLocalizer();
    services.AddJsonStringLocalizer();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<JsonStringLocalizerFactory>(provider.GetRequiredService<IStringLocalizerFactory>());
    Assert.IsType<JsonStringLocalizerExtension>(provider.GetRequiredService<IStringLocalizer>());
    Assert.Equal("Resources", provider.GetRequiredService<IOptions<LocalizationOptions>>().Value.ResourcesPath);
  }

  // Testa que chamar o registro várias vezes deixa um descritor só de cada serviço do Tooark
  [Fact]
  public void AddJsonStringLocalizer_ShouldNotDuplicateDescriptors_WhenCalledRepeatedly()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddJsonStringLocalizer();
    services.AddJsonStringLocalizer();
    services.AddJsonStringLocalizer();

    // Assert
    Assert.Single(services, d => d.ServiceType == typeof(IStringLocalizerFactory) && d.ImplementationType == typeof(JsonStringLocalizerFactory));
    Assert.Single(services, d => d.ServiceType == typeof(IStringLocalizer));
    Assert.Single(services, d => d.ServiceType == typeof(IConfigureOptions<LocalizationOptions>));
  }

  // Testa que o AddTooarkExtensions repetido também deixa um descritor só de cada serviço do Tooark
  [Fact]
  public void AddTooarkExtensions_ShouldNotDuplicateDescriptors_WhenCalledRepeatedly()
  {
    // Arrange
    var services = new ServiceCollection();

    // Act
    services.AddTooarkExtensions();
    services.AddJsonStringLocalizer();
    services.AddTooarkExtensions();

    // Assert
    Assert.Single(services, d => d.ServiceType == typeof(IStringLocalizerFactory) && d.ImplementationType == typeof(JsonStringLocalizerFactory));
    Assert.Single(services, d => d.ServiceType == typeof(IStringLocalizer));
    Assert.Single(services, d => d.ServiceType == typeof(IConfigureOptions<LocalizationOptions>));
  }

  // Testa que a fábrica do Tooark vence quando a aplicação registrou a própria fábrica antes
  [Fact]
  public void AddJsonStringLocalizer_ShouldResolveTooarkFactory_WhenApplicationRegisteredFactoryBefore()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddSingleton<IStringLocalizerFactory, ApplicationStringLocalizerFactory>();

    // Act
    services.AddJsonStringLocalizer();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<JsonStringLocalizerFactory>(provider.GetRequiredService<IStringLocalizerFactory>());
  }

  // Testa que a fábrica da aplicação vence quando ela é registrada depois do Tooark
  [Fact]
  public void AddJsonStringLocalizer_ShouldResolveApplicationFactory_WhenApplicationRegisteredFactoryAfter()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddJsonStringLocalizer();

    // Act
    services.AddSingleton<IStringLocalizerFactory, ApplicationStringLocalizerFactory>();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<ApplicationStringLocalizerFactory>(provider.GetRequiredService<IStringLocalizerFactory>());
  }

  // Testa que um novo registro do Tooark depois da fábrica da aplicação volta a valer, como o último registro
  [Fact]
  public void AddJsonStringLocalizer_ShouldResolveTooarkFactory_WhenCalledAgainAfterApplicationFactory()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddJsonStringLocalizer();
    services.AddSingleton<IStringLocalizerFactory, ApplicationStringLocalizerFactory>();

    // Act
    services.AddJsonStringLocalizer();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<JsonStringLocalizerFactory>(provider.GetRequiredService<IStringLocalizerFactory>());
    Assert.Equal(typeof(JsonStringLocalizerFactory), services.Last(d => d.ServiceType == typeof(IStringLocalizerFactory)).ImplementationType);
    Assert.Contains(services, d => d.ServiceType == typeof(IStringLocalizerFactory) && d.ImplementationType == typeof(ApplicationStringLocalizerFactory));
  }

  // Testa que o localizador da aplicação vence quando ele é registrado depois do Tooark
  [Fact]
  public void AddJsonStringLocalizer_ShouldResolveApplicationLocalizer_WhenApplicationRegisteredLocalizerAfter()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddJsonStringLocalizer();

    // Act
    services.AddTransient<IStringLocalizer, ApplicationStringLocalizer>();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<ApplicationStringLocalizer>(provider.GetRequiredService<IStringLocalizer>());
  }

  // Testa que um novo registro do Tooark depois do localizador da aplicação volta a valer, como o último registro
  [Fact]
  public void AddJsonStringLocalizer_ShouldResolveTooarkLocalizer_WhenCalledAgainAfterApplicationLocalizer()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddJsonStringLocalizer();
    services.AddTransient<IStringLocalizer, ApplicationStringLocalizer>();

    // Act
    services.AddJsonStringLocalizer();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<JsonStringLocalizerExtension>(provider.GetRequiredService<IStringLocalizer>());
    Assert.Contains(provider.GetServices<IStringLocalizer>(), localizer => localizer is ApplicationStringLocalizer);
  }

  // Testa que a pasta de recursos configurada pela aplicação depois do Tooark vence
  [Fact]
  public void AddJsonStringLocalizer_ShouldKeepApplicationResourcesPath_WhenConfiguredAfter()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddJsonStringLocalizer();

    // Act
    services.Configure<LocalizationOptions>(options => options.ResourcesPath = "Application");
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal("Application", provider.GetRequiredService<IOptions<LocalizationOptions>>().Value.ResourcesPath);
  }

  // Testa que um novo registro do Tooark depois da configuração da aplicação volta a valer, como o último registro
  [Fact]
  public void AddJsonStringLocalizer_ShouldApplyTooarkResourcesPath_WhenCalledAgainAfterApplicationConfiguration()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddJsonStringLocalizer();
    services.Configure<LocalizationOptions>(options => options.ResourcesPath = "Application");

    // Act
    services.AddJsonStringLocalizer();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.Equal("Resources", provider.GetRequiredService<IOptions<LocalizationOptions>>().Value.ResourcesPath);
  }

  // Testa que um serviço com chave do mesmo tipo não atrapalha a busca pelos registros do Tooark
  [Fact]
  public void AddJsonStringLocalizer_ShouldKeepKeyedServices_WhenCalledRepeatedly()
  {
    // Arrange
    var services = new ServiceCollection();
    services.AddKeyedSingleton<IStringLocalizerFactory, ApplicationStringLocalizerFactory>("app");
    services.AddKeyedTransient<IStringLocalizer, ApplicationStringLocalizer>("app");
    services.AddKeyedSingleton<IConfigureOptions<LocalizationOptions>>("app", new ConfigureOptions<LocalizationOptions>(_ => { }));

    // Act
    services.AddJsonStringLocalizer();
    services.AddJsonStringLocalizer();
    using var provider = services.BuildServiceProvider();

    // Assert
    Assert.IsType<JsonStringLocalizerFactory>(provider.GetRequiredService<IStringLocalizerFactory>());
    Assert.IsType<ApplicationStringLocalizerFactory>(provider.GetRequiredKeyedService<IStringLocalizerFactory>("app"));
    Assert.IsType<ApplicationStringLocalizer>(provider.GetRequiredKeyedService<IStringLocalizer>("app"));
    Assert.Single(services, d => d.ServiceType == typeof(IStringLocalizer) && !d.IsKeyedService);
  }

  // Fábrica de localizadores registrada pela aplicação
  private sealed class ApplicationStringLocalizerFactory : IStringLocalizerFactory
  {
    public IStringLocalizer Create(Type resourceSource) => new ApplicationStringLocalizer();

    public IStringLocalizer Create(string baseName, string location) => new ApplicationStringLocalizer();
  }

  // Localizador registrado pela aplicação
  private sealed class ApplicationStringLocalizer : IStringLocalizer
  {
    public LocalizedString this[string name] => new(name, name, true);

    public LocalizedString this[string name, params object[] arguments] => new(name, name, true);

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
  }
}

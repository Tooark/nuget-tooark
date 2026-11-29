using StackExchange.Redis;
using Tooark.Caching.Distributed.Options;
using Tooark.Exceptions;

namespace Tooark.Tests.Caching.Distributed;

/// <summary>
/// Testes das opções do nível distribuído.
/// </summary>
public class DistributedCacheOptionsTests
{
  // Opções válidas mínimas
  private static DistributedCacheOptions Validas() => new() { ConnectionString = "localhost:6379", InstanceName = "pedidos" };

  // Testa os padrões documentados: a connection string e o nome da instância não têm padrão
  [Fact]
  public void Defaults_ShouldMatchDocumentation()
  {
    // Arrange & Act
    var options = new DistributedCacheOptions();

    // Assert
    Assert.Equal("Cache:Distributed", DistributedCacheOptions.Section);
    Assert.Null(options.ConnectionString);
    Assert.Null(options.InstanceName);
    Assert.True(options.Backplane);
    Assert.True(options.DistributedLock);
    Assert.Equal(1000, options.TimeoutMilliseconds);
    Assert.Equal(5000, options.LockTimeoutMilliseconds);
    Assert.Equal(5, options.CircuitBreakerSeconds);
  }

  // Testa se a connection string ausente falha apontando a chave
  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("  ")]
  public void Validate_ShouldRequireConnectionString(string? valor)
  {
    // Arrange
    var options = Validas();
    options.ConnectionString = valor;

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(options.Validate);

    // Assert
    Assert.Equal("Options.Cache.Distributed.ConnectionStringRequired", exception.Message);
  }

  // Testa se a connection string ilegível ou sem host falha sem levar o valor (que carrega a senha) para a mensagem
  [Theory]
  [InlineData("localhost:6379,password=segredo,chave=desconhecida")]
  [InlineData("password=segredo")]
  [InlineData("localhost:6379,ssl=talvez,password=segredo")]
  public void Validate_ShouldRejectInvalidConnectionStringWithoutEchoingIt(string valor)
  {
    // Arrange
    var options = Validas();
    options.ConnectionString = valor;

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(options.Validate);

    // Assert
    Assert.Equal("Options.Cache.Distributed.ConnectionStringInvalid", exception.Message);
    Assert.DoesNotContain("segredo", exception.ToString(), StringComparison.Ordinal);
    Assert.Null(exception.InnerException);
  }

  // Testa se o nome da instância ausente ou fora do formato falha com a chave de mensagem
  [Theory]
  [InlineData(null, "Options.Cache.Distributed.InstanceNameRequired")]
  [InlineData(" ", "Options.Cache.Distributed.InstanceNameRequired")]
  [InlineData("pedidos prod", "Options.Cache.Distributed.InstanceNameInvalid;pedidos prod")]
  [InlineData("pedidos:", "Options.Cache.Distributed.InstanceNameInvalid;pedidos:")]
  [InlineData("-pedidos", "Options.Cache.Distributed.InstanceNameInvalid;-pedidos")]
  [InlineData("pedidos/prod", "Options.Cache.Distributed.InstanceNameInvalid;pedidos/prod")]
  public void Validate_ShouldRejectInvalidInstanceName(string? valor, string chave)
  {
    // Arrange
    var options = Validas();
    options.InstanceName = valor;

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(options.Validate);

    // Assert
    Assert.Equal(chave, exception.Message);
  }

  // Testa os nomes de instância aceitos, inclusive no limite de 64 caracteres
  [Theory]
  [InlineData("p")]
  [InlineData("pedidos-prod")]
  [InlineData("tooark:pedidos.v2_hml")]
  public void Validate_ShouldAcceptInstanceNames(string valor)
  {
    // Arrange
    var options = Validas();
    options.InstanceName = valor;
    var maximo = Validas();
    maximo.InstanceName = new string('a', 64);
    var acima = Validas();
    acima.InstanceName = new string('a', 65);

    // Act & Assert
    options.Validate();
    maximo.Validate();
    Assert.Throws<InternalServerErrorException>(acima.Validate);
  }

  // Testa as faixas dos tempos e do circuito, com a chave de mensagem e os limites
  [Theory]
  [InlineData("TimeoutMilliseconds", 99, "Options.Cache.Distributed.TimeoutInvalid;100;60000")]
  [InlineData("TimeoutMilliseconds", 60_001, "Options.Cache.Distributed.TimeoutInvalid;100;60000")]
  [InlineData("LockTimeoutMilliseconds", 99, "Options.Cache.Distributed.LockTimeoutInvalid;100;60000")]
  [InlineData("LockTimeoutMilliseconds", 60_001, "Options.Cache.Distributed.LockTimeoutInvalid;100;60000")]
  [InlineData("CircuitBreakerSeconds", -1, "Options.Cache.Distributed.CircuitBreakerInvalid;0;3600")]
  [InlineData("CircuitBreakerSeconds", 3_601, "Options.Cache.Distributed.CircuitBreakerInvalid;0;3600")]
  public void Validate_ShouldRejectValuesOutOfRange(string opcao, int valor, string chave)
  {
    // Arrange
    var options = Validas();

    switch (opcao)
    {
      case "TimeoutMilliseconds": options.TimeoutMilliseconds = valor; break;
      case "LockTimeoutMilliseconds": options.LockTimeoutMilliseconds = valor; break;
      case "CircuitBreakerSeconds": options.CircuitBreakerSeconds = valor; break;
    }

    // Act
    var exception = Assert.Throws<InternalServerErrorException>(options.Validate);

    // Assert
    Assert.Equal(chave, exception.Message);
  }

  // Testa se o circuito zero (desligado) e os limites dos tempos são aceitos
  [Fact]
  public void Validate_ShouldAcceptBoundaries()
  {
    // Arrange
    var options = Validas();
    options.CircuitBreakerSeconds = 0;
    options.TimeoutMilliseconds = DistributedCacheOptions.MinimumTimeoutMilliseconds;
    options.LockTimeoutMilliseconds = DistributedCacheOptions.MaximumTimeoutMilliseconds;

    // Act
    var exception = Record.Exception(options.Validate);

    // Assert
    Assert.Null(exception);
  }

  // Testa os padrões do Tooark para a conexão: sobe com o servidor fora do ar e falha na hora com a conexão caída
  [Fact]
  public void CreateConfiguration_ShouldApplyTooarkConnectionDefaults()
  {
    // Arrange
    var options = Validas();
    options.ConnectionString = "redis-1:6379,redis-2:6380,password=segredo,ssl=true";

    // Act
    var configuration = options.CreateConfiguration();

    // Assert
    Assert.False(configuration.AbortOnConnectFail);
    Assert.Same(BacklogPolicy.FailFast, configuration.BacklogPolicy);
    Assert.Equal(2, configuration.EndPoints.Count);
    Assert.True(configuration.Ssl);
    Assert.Equal("segredo", configuration.Password);
  }

  // Testa se o abortConnect informado na connection string prevalece sobre o padrão do Tooark
  [Fact]
  public void CreateConfiguration_ShouldKeepAbortConnectFromConnectionString()
  {
    // Arrange
    var options = Validas();
    options.ConnectionString = "localhost:6379,abortConnect=true";

    // Act
    var configuration = options.CreateConfiguration();

    // Assert
    Assert.True(configuration.AbortOnConnectFail);
  }
}

using Tooark.Securities.Options;

#pragma warning disable CS0618 // CryptographyOptions.Secret é obsoleto: os testes garantem que continua funcionando até a v5

namespace Tooark.Tests.Securities.Options;

public class CryptographyOptionsTests
{
  // Teste para verificar se o algoritmo é mapeado corretamente; na 4.x, um valor desconhecido (inclusive com espaços
  // nas pontas ou o antigo nome interno CBCZeroIv) continua valendo GCM sem erro
  [Theory]
  [InlineData("CBC", "CBC")]
  [InlineData("GCM", "GCM")]
  [InlineData("CBCUnsafe", "CBCUnsafe")]
  [InlineData("invalid", "GCM")]
  [InlineData("CBC ", "GCM")]
  [InlineData("CBCZeroIv", "GCM")]
  [InlineData(null, "GCM")]
  public void Algorithm_SetValue_MapsToExpectedAlgorithm(string? input, string expected)
  {
    // Arrange & Act
    var options = new CryptographyOptions
    {
      Algorithm = input!
    };

    // Assert
    Assert.Equal(expected, options.Algorithm);
  }

  // Testa se o valor lido sem nenhuma atribuição é o padrão, e não nulo
  [Fact]
  public void Algorithm_NotSet_ReturnsGcm()
  {
    // Arrange & Act
    var options = new CryptographyOptions();

    // Assert
    Assert.Equal("GCM", options.Algorithm);
  }

  // Testa se o valor lido pode ser atribuído de volta sem mudar o modo: copiar as opções preserva o algoritmo,
  // inclusive o CBCUnsafe, que antes era lido como CBCZeroIv
  [Theory]
  [InlineData(null)]
  [InlineData("GCM")]
  [InlineData("CBC")]
  [InlineData("CBCUnsafe")]
  [InlineData("cbcunsafe")]
  public void Algorithm_ReadValue_ShouldRoundTrip(string? input)
  {
    // Arrange
    var source = new CryptographyOptions();

    if (input is not null)
    {
      source.Algorithm = input;
    }

    // Act
    var copy = new CryptographyOptions { Algorithm = source.Algorithm };

    // Assert
    Assert.Equal(source.Algorithm, copy.Algorithm);
  }

  // Teste para verificar secret
  [Fact]
  public void Secret_SetAndGet_ReturnsSameValue()
  {
    // Arrange & Act
    var options = new CryptographyOptions
    {
      Secret = "mysecret-crypto"
    };

    // Assert
    Assert.Equal("mysecret-crypto", options.Secret);
  }

  // Testa se o Secret carrega o ObsoleteAttribute com a orientação de migração para a v5
  [Fact]
  public void Secret_ShouldBeMarkedObsolete()
  {
    // Arrange
    var property = typeof(CryptographyOptions).GetProperty(nameof(CryptographyOptions.Secret));

    // Act
    var attribute = property?.GetCustomAttributes(typeof(ObsoleteAttribute), false).OfType<ObsoleteAttribute>().SingleOrDefault();

    // Assert
    Assert.NotNull(attribute);
    Assert.Contains("SecretBase64", attribute.Message);
    Assert.Contains("v5", attribute.Message);
  }
}

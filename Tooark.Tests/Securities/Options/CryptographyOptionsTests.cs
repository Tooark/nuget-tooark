using Tooark.Exceptions;
using Tooark.Securities.Options;

namespace Tooark.Tests.Securities.Options;

public class CryptographyOptionsTests
{
  // Teste para verificar se o algoritmo é mapeado corretamente
  [Theory]
  [InlineData("CBC", "CBC")]
  [InlineData("GCM", "GCM")]
  [InlineData("CBCUnsafe", "CBCUnsafe")]
  [InlineData("cbcunsafe", "CBCUnsafe")]
  [InlineData(" gcm ", "GCM")]
  [InlineData("", "GCM")]
  [InlineData("   ", "GCM")]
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

  // Testa se um algoritmo desconhecido falha, em vez de cair em GCM em silêncio como na linha 4.x
  [Theory]
  [InlineData("invalid")]
  [InlineData("GMC")]
  [InlineData("CBCZeroIv")]
  public void Algorithm_SetUnknownValue_ShouldThrowInternalServerError(string input)
  {
    // Act
    var exception = Assert.Throws<InternalServerErrorException>(() => new CryptographyOptions { Algorithm = input });

    // Assert
    Assert.Equal($"Options.Cryptography.AlgorithmNotSupported;{input}", exception.Message);
  }

  // Teste para verificar a chave em Base64
  [Fact]
  public void SecretBase64_SetAndGet_ReturnsSameValue()
  {
    // Arrange
    var key = CryptographyTestKeys.FromText("mysecret-crypto");

    // Act
    var options = new CryptographyOptions
    {
      SecretBase64 = key
    };

    // Assert
    Assert.Equal(key, options.SecretBase64);
  }
}

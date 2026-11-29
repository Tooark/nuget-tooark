using Tooark.Exceptions;
using Tooark.Storage.Options;

namespace Tooark.Tests.Storage;

/// <summary>
/// Testes dos padrões e da validação das opções comuns do storage.
/// </summary>
public class StorageOptionsTests
{
  // Testa os padrões do Tooark para o upload
  [Fact]
  public void StorageOptions_ShouldHaveTooarkDefaults()
  {
    // Arrange & Act
    var opcoes = new StorageOptions();

    // Assert
    Assert.Equal(16, opcoes.UploadPartSizeMegabytes);
    Assert.Equal(5120, opcoes.MaxUploadSizeMegabytes);
    Assert.Equal(60, opcoes.UploadSessionExpirationMinutes);
    Assert.Null(opcoes.CacheControl);
    opcoes.Validate();
  }

  // Testa se os limites do intervalo de cada opção são aceitos
  [Theory]
  [InlineData(5, 1, 1, "no-store")]
  [InlineData(1024, 5242880, 10080, "public, max-age=31536000, immutable")]
  [InlineData(16, 5120, 60, "   ")]
  public void StorageOptions_Validate_ShouldAcceptValuesInRange(int parte, int maximo, int sessao, string cacheControl)
  {
    // Arrange
    var opcoes = new StorageOptions
    {
      UploadPartSizeMegabytes = parte,
      MaxUploadSizeMegabytes = maximo,
      UploadSessionExpirationMinutes = sessao,
      CacheControl = cacheControl
    };

    // Act & Assert
    opcoes.Validate();
  }

  // Testa se o tamanho da parte fora do intervalo impede a aplicação de subir
  [Theory]
  [InlineData(4)]
  [InlineData(1025)]
  public void StorageOptions_Validate_ShouldThrow_WhenPartSizeIsOutOfRange(int megabytes)
  {
    // Arrange
    var opcoes = new StorageOptions { UploadPartSizeMegabytes = megabytes };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(opcoes.Validate);

    // Assert
    Assert.Contains("Options.Storage.UploadPartSizeInvalid;5;1024", ex.GetErrorMessages());
  }

  // Testa se o limite de upload fora do intervalo impede a aplicação de subir
  [Theory]
  [InlineData(0)]
  [InlineData(5242881)]
  public void StorageOptions_Validate_ShouldThrow_WhenMaxUploadSizeIsOutOfRange(int megabytes)
  {
    // Arrange
    var opcoes = new StorageOptions { MaxUploadSizeMegabytes = megabytes };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(opcoes.Validate);

    // Assert
    Assert.Contains("Options.Storage.MaxUploadSizeInvalid;5242880", ex.GetErrorMessages());
  }

  // Testa se a validade da sessão fora do intervalo impede a aplicação de subir
  [Theory]
  [InlineData(0)]
  [InlineData(10081)]
  public void StorageOptions_Validate_ShouldThrow_WhenSessionExpirationIsOutOfRange(int minutos)
  {
    // Arrange
    var opcoes = new StorageOptions { UploadSessionExpirationMinutes = minutos };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(opcoes.Validate);

    // Assert
    Assert.Contains("Options.Storage.UploadSessionExpirationInvalid;10080", ex.GetErrorMessages());
  }

  // Testa se o Cache-Control inválido impede a aplicação de subir
  [Theory]
  [InlineData("max-age=abc")]
  [InlineData("no-cache\r\nX-Injetado: 1")]
  public void StorageOptions_Validate_ShouldThrow_WhenCacheControlIsInvalid(string cacheControl)
  {
    // Arrange
    var opcoes = new StorageOptions { CacheControl = cacheControl };

    // Act
    var ex = Assert.Throws<InternalServerErrorException>(opcoes.Validate);

    // Assert
    Assert.Contains("Options.Storage.CacheControlInvalid", ex.GetErrorMessages());
  }
}

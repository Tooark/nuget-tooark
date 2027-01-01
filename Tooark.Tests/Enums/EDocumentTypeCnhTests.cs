using Tooark.Attributes;
using Tooark.Enums;
using Tooark.ValueObjects;

namespace Tooark.Tests.Enums;

/// <summary>
/// Testes do segundo dígito da CNH quando o resto do primeiro chega a 10.
/// </summary>
public class EDocumentTypeCnhTests
{
  // A conta escrita de outro jeito, com os pesos usuais do módulo 11: de 2 a 10 sobre a base e, na segunda rodada, de 3 a 11
  // sobre a base mais 2 sobre o primeiro dígito, já reduzido
  private static string InTwoRounds(string number)
  {
    // O complemento do resto, com o 10 reduzido a zero
    static int Digit(int sum) => (11 - (sum % 11)) % 11 % 10;

    var first = Digit(number.Select((digit, index) => (digit - '0') * (2 + index)).Sum());
    var second = Digit(number.Select((digit, index) => (digit - '0') * (3 + index)).Sum() + (first * 2));

    return $"{number}{first}{second}";
  }

  // Uma em cada onze CNHs tem resto 10 no primeiro dígito, e todas elas eram recusadas: faltava descontar 2 no segundo
  [Theory]
  [InlineData("10764125809")]
  [InlineData("04375701302")]
  [InlineData("04375700501")]
  [InlineData("03247061306")]
  [InlineData("03375637504")]
  public void Cnh_ShouldAccept_WhenTheFirstRemainderIsTen(string number)
  {
    // Act
    var type = EDocumentType.CNH.IsValid(number);
    var valueObject = new Cnh(number);
    var attribute = new DocumentValidationAttribute(EDocumentType.CNH).IsValid(number);

    // Assert
    Assert.True(type);
    Assert.True(valueObject.IsValid);
    Assert.Equal(number, valueObject.Number);
    Assert.True(attribute);
  }

  // Sem o desconto, o dígito errado era o aceito
  [Fact]
  public void Cnh_ShouldReject_WhenTheSecondDigitIgnoresTheReduction()
  {
    // Arrange
    var number = "10764125800";

    // Act
    var type = EDocumentType.CNH.IsValid(number);
    var valueObject = new Cnh(number);
    var attribute = new DocumentValidationAttribute(EDocumentType.CNH).IsValid(number);

    // Assert
    Assert.False(type);
    Assert.False(valueObject.IsValid);
    Assert.False(attribute);
  }

  // Para cada base, só um par de dígitos é aceito, e é o da conta em duas rodadas
  [Fact]
  public void Cnh_ShouldMatchTheTwoRoundCalculation()
  {
    // Arrange
    var random = new Random(20_261_225);
    var numbers = Enumerable.Range(0, 5_000).Select(_ => random.Next(1, 1_000_000_000).ToString("D9")).ToList();

    foreach (var number in numbers)
    {
      // Act
      var accepted = Enumerable.Range(0, 100).Select(digits => $"{number}{digits:D2}").Where(EDocumentType.CNH.IsValid).ToList();

      // Assert
      Assert.Equal(InTwoRounds(number), Assert.Single(accepted));
    }
  }
}

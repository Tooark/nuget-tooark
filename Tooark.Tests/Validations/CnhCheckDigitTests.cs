using Tooark.Attributes;
using Tooark.Validations;
using Tooark.Validations.Documents;
using Tooark.ValueObjects;

namespace Tooark.Tests.Validations;

/// <summary>
/// Testes do segundo dígito da CNH quando o resto do primeiro chega a 10.
/// </summary>
public class CnhCheckDigitTests
{
  // A conta escrita de outro jeito, com os pesos usuais do módulo 11: de 2 a 10 sobre a base e, na segunda rodada, de 3 a 11
  // sobre a base mais 2 sobre o primeiro dígito, já reduzido
  private static string EmDuasRodadas(string numero)
  {
    // O complemento do resto, com o 10 reduzido a zero
    static int Digito(int soma) => (11 - (soma % 11)) % 11 % 10;

    var primeiro = Digito(numero.Select((digito, indice) => (digito - '0') * (2 + indice)).Sum());
    var segundo = Digito(numero.Select((digito, indice) => (digito - '0') * (3 + indice)).Sum() + (primeiro * 2));

    return $"{numero}{primeiro}{segundo}";
  }

  // Uma em cada onze CNHs tem resto 10 no primeiro dígito, e todas elas eram recusadas: faltava descontar 2 no segundo. São os
  // números que os testes de outras bibliotecas dão como válidos
  [Theory]
  [InlineData("10764125809")]
  [InlineData("04375701302")]
  [InlineData("04375700501")]
  [InlineData("03247061306")]
  [InlineData("03375637504")]
  public void IsCnh_ShouldAccept_WhenTheFirstRemainderIsTen(string numero)
  {
    // Act
    var validacao = new Validation().IsCnh(numero, "Document");
    var atributo = new DocumentValidationAttribute("CNH").IsValid(numero);

    // Assert
    Assert.True(DocumentDigit.IsCnh(numero));
    Assert.True(validacao.IsValid);
    Assert.True(new Cnh(numero).IsValid);
    Assert.True(atributo);
  }

  // Sem o desconto, o dígito errado era o aceito
  [Fact]
  public void IsCnh_ShouldReject_WhenTheSecondDigitIgnoresTheReduction()
  {
    // Act & Assert
    Assert.False(DocumentDigit.IsCnh("10764125800"));
    Assert.False(new Cnh("10764125800").IsValid);
  }

  // Para cada base, só um par de dígitos é aceito, e é o da conta em duas rodadas
  [Fact]
  public void IsCnh_ShouldMatchTheTwoRoundCalculation()
  {
    // Arrange
    var sorteio = new Random(20_261_224);
    var numeros = Enumerable.Range(0, 5_000).Select(_ => sorteio.Next(1, 1_000_000_000).ToString("D9")).ToList();

    foreach (var numero in numeros)
    {
      // Act
      var aceitos = Enumerable.Range(0, 100).Select(digitos => $"{numero}{digitos:D2}").Where(DocumentDigit.IsCnh);

      // Assert
      Assert.Equal([EmDuasRodadas(numero)], aceitos);
    }
  }
}

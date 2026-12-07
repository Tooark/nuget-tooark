using System.Text.RegularExpressions;
using Tooark.Validations;

namespace Tooark.Tests.Validations;

public class RegexValidationTests
{
  // Teste para validar se o valor corresponde ao padrão e cria notificação, com valor que não corresponde
  [Fact]
  public void Match_ShouldAddNotification_WhenValueNotMatchPattern()
  {
    // Arrange
    var property = "TestProperty";
    var validation = new Validation();
    string value = "abc";
    string pattern = @"^[0-9]*$";

    // Act
    validation.Match(value, pattern, property);

    // Assert
    Assert.Single(validation.Notifications);
    Assert.Equal(property, validation.Notifications.First().Key);
  }

  // Teste para validar se o valor corresponde ao padrão e não cria notificação, com valor que corresponde
  [Fact]
  public void Match_ShouldNotAddNotification_WhenValueMatchPattern()
  {
    // Arrange
    var property = "TestProperty";
    var validation = new Validation();
    string value = "abc";
    string pattern = @"^[a-z]*$";

    // Act
    validation.Match(value, pattern, property);

    // Assert
    Assert.Empty(validation.Notifications);
  }

  // Teste para validar se o valor não corresponde ao padrão e cria notificação, com valor que corresponde
  [Fact]
  public void NotMatch_ShouldAddNotification_WhenValueMatchPattern()
  {
    // Arrange
    var property = "TestProperty";
    var validation = new Validation();
    string value = "abc";
    string pattern = @"^[a-z]*$";

    // Act
    validation.NotMatch(value, pattern, property);

    // Assert
    Assert.Single(validation.Notifications);
    Assert.Equal(property, validation.Notifications.First().Key);
  }

  // Teste para validar se o valor não corresponde ao padrão e não cria notificação, com valor que não corresponde
  [Fact]
  public void NotMatch_ShouldNotAddNotification_WhenValueNotMatchPattern()
  {
    // Arrange
    var property = "TestProperty";
    var validation = new Validation();
    string value = "abc";
    string pattern = @"^[0-9]*$";

    // Act
    validation.NotMatch(value, pattern, property);

    // Assert
    Assert.Empty(validation.Notifications);
  }

  // Teste para validar se o valor corresponde ao padrão e cria notificação, com valor que não corresponde
  [Fact]
  public void Match_ShouldAddNotification_WhenValueNotMatchPattern_WithCaseSensitive()
  {
    // Arrange
    var property = "TestProperty";
    var validation = new Validation();
    string value = "abc";
    string pattern = @"^[0-9]*$";
    RegexOptions options = RegexOptions.IgnoreCase;

    // Act
    validation.Match(value, pattern, property, options);

    // Assert
    Assert.Single(validation.Notifications);
    Assert.Equal(property, validation.Notifications.First().Key);
  }

  // Teste para validar se o valor corresponde ao padrão e não cria notificação, com valor que corresponde
  [Fact]
  public void Match_ShouldNotAddNotification_WhenValueMatchPattern_WithCaseSensitive()
  {
    // Arrange
    var property = "TestProperty";
    var validation = new Validation();
    string valueLower = "abc";
    string valueUpper = "ABC";
    string pattern = @"^[a-z]*$";
    RegexOptions options = RegexOptions.IgnoreCase;

    // Act
    validation
      .Match(valueLower, pattern, property, options)
      .Match(valueUpper, pattern, property, options);

    // Assert
    Assert.Empty(validation.Notifications);
  }

  // Teste para validar se o valor não corresponde ao padrão e cria notificação, com valor que corresponde
  [Fact]
  public void NotMatch_ShouldAddNotification_WhenValueMatchPattern_WithCaseSensitive()
  {
    // Arrange
    var property = "TestProperty";
    var validation = new Validation();
    string valueLower = "abc";
    string valueUpper = "ABC";
    string pattern = @"^[a-z]*$";
    RegexOptions options = RegexOptions.IgnoreCase;

    // Act
    validation
      .NotMatch(valueLower, pattern, property, options)
      .NotMatch(valueUpper, pattern, property, options);

    // Assert
    Assert.Equal(2, validation.Notifications.Count);
    Assert.Equal(property, validation.Notifications.First().Key);
  }

  // Teste para validar se o valor não corresponde ao padrão e não cria notificação, com valor que não corresponde
  [Fact]
  public void NotMatch_ShouldNotAddNotification_WhenValueNotMatchPattern_WithCaseSensitive()
  {
    // Arrange
    var property = "TestProperty";
    var validation = new Validation();
    string value = "abc";
    string pattern = @"^[0-9]*$";
    RegexOptions options = RegexOptions.IgnoreCase;

    // Act
    validation.NotMatch(value, pattern, property, options);

    // Assert
    Assert.Empty(validation.Notifications);
  }

  // Com o tempo esgotado não há resposta, e as duas validações reprovam: o NotMatch não aprova uma entrada patológica
  [Fact]
  public void MatchAndNotMatch_ShouldReject_WhenTheTimeRunsOut()
  {
    // Arrange: um padrão com backtracking catastrófico e uma entrada que não termina a tempo
    var valor = new string('a', 40) + "!";
    var match = new Validation();
    var notMatch = new Validation();

    // Act
    match.Match(valor, @"^(a+)+$", "P", "Validation.Mensagem", RegexOptions.None, 1);
    notMatch.NotMatch(valor, @"^(a+)+$", "P", "Validation.Mensagem", RegexOptions.None, 1);

    // Assert
    Assert.Single(match.Notifications);
    Assert.Single(notMatch.Notifications);
  }

  // A mensagem padrão leva só a propriedade: nem o padrão nem o valor digitado, que um ponto e vírgula cortaria
  [Fact]
  public void DefaultMessages_ShouldCarryOnlyTheProperty()
  {
    // Arrange
    var match = new Validation();
    var notMatch = new Validation();

    // Act
    match.Match("a;b", @"^[0-9;]*$", "Codigo");
    notMatch.NotMatch("1;2", @"^[0-9;]*$", "Codigo");

    // Assert
    Assert.Equal("Validation.NotMatch;Codigo", match.Notifications.First().Message);
    Assert.Equal("Validation.Match;Codigo", notMatch.Notifications.First().Message);
  }

  // Teste se a constante pública do tempo limite padrão está disponível para consulta externa com o valor esperado
  [Fact]
  public void DefaultTimeout_ShouldBePubliclyConsultable()
  {
    // Assert
    Assert.Equal(300, Validation.DefaultTimeout);
  }

  // Testa que a constante pública do limite do cache de expressões regulares tem o valor esperado
  [Fact]
  public void RegexCacheLimit_ShouldBePubliclyConsultable()
  {
    // Assert
    Assert.Equal(256, Validation.RegexCacheLimit);
  }

  // Testa que padrões além do limite do cache continuam validando certo, na primeira vez e nas seguintes
  [Fact]
  public void Match_ShouldKeepValidating_WhenPatternsExceedCacheLimit()
  {
    // Arrange
    var prefix = Guid.NewGuid().ToString("N");
    var patterns = Enumerable.Range(0, Validation.RegexCacheLimit + 20).Select(index => $"^{prefix}-{index}$").ToList();

    // Act
    var firstRound = patterns.Select((pattern, index) => Validate($"{prefix}-{index}", $"{prefix}-{index}x", pattern)).ToList();
    var secondRound = patterns.Select((pattern, index) => Validate($"{prefix}-{index}", $"{prefix}-{index}x", pattern)).ToList();

    // Assert
    Assert.All(firstRound, result => Assert.Equal((0, 1, 1, 0), result));
    Assert.All(secondRound, result => Assert.Equal((0, 1, 1, 0), result));
  }

  // Testa que o IsMatch devolve verdadeiro quando o valor corresponde ao padrão e falso quando não corresponde
  [Theory]
  [InlineData("12345-678", true)]
  [InlineData("12345678", false)]
  [InlineData("", false)]
  [InlineData(null, false)]
  public void IsMatch_ShouldReturnWhetherValueMatches(string? valor, bool esperado)
  {
    // Arrange
    var padrao = @"^\d{5}-\d{3}$";

    // Act
    var resultado = Validation.IsMatch(valor, padrao);

    // Assert
    Assert.Equal(esperado, resultado);
  }

  // Testa que o IsMatch trata o valor nulo como texto vazio
  [Fact]
  public void IsMatch_ShouldTreatNullAsEmpty()
  {
    // Arrange
    var padrao = "^$";

    // Act
    var resultado = Validation.IsMatch(null, padrao);

    // Assert
    Assert.True(resultado);
  }

  // Testa que o IsMatch devolve falso, sem exceção, quando o tempo limite padrão acaba
  [Fact]
  public void IsMatch_ShouldReturnFalse_WhenTheTimeRunsOut()
  {
    // Arrange: um padrão com backtracking catastrófico e uma entrada que não termina a tempo
    var valor = new string('a', 40) + "!";

    // Act
    var resultado = Validation.IsMatch(valor, @"^(a+)+$");

    // Assert
    Assert.False(resultado);
  }

  // Testa que o IsMatch lança ArgumentNullException quando o padrão é nulo
  [Fact]
  public void IsMatch_ShouldThrow_WhenPatternIsNull()
  {
    // Arrange
    string padrao = null!;

    // Act
    var exception = Assert.Throws<ArgumentNullException>(() => Validation.IsMatch("valor", padrao));

    // Assert
    Assert.Equal("pattern", exception.ParamName);
  }

  // Valida um valor que corresponde e outro que não corresponde ao padrão, com Match e NotMatch
  private static (int MatchValid, int MatchInvalid, int NotMatchValid, int NotMatchInvalid) Validate(string matching, string other, string pattern) =>
  (
    new Validation().Match(matching, pattern, "Codigo").Notifications.Count,
    new Validation().Match(other, pattern, "Codigo").Notifications.Count,
    new Validation().NotMatch(matching, pattern, "Codigo").Notifications.Count,
    new Validation().NotMatch(other, pattern, "Codigo").Notifications.Count
  );
}

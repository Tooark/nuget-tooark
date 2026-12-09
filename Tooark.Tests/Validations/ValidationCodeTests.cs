using Tooark.Validations;

namespace Tooark.Tests.Validations;

public class ValidationCodeTests
{
  // Propriedade usada em todas as validações
  private const string Property = "Valor";

  // Testa que cada comparação de int que falha usa o código T.VLD.INT1, e cada comparação com lista, o T.VLD.INT2
  [Fact]
  public void IntValidation_ShouldUseTypeCodes()
  {
    // Arrange
    var validation = new Validation();
    var list = new[] { 2, 3 };

    // Act
    validation
      .IsGreater(1, 1, Property).IsGreaterOrEquals(1, 2, Property).IsLower(1, 1, Property).IsLowerOrEquals(2, 1, Property)
      .IsBetween(5, 1, 3, Property).IsNotBetween(2, 1, 3, Property)
      .IsMin(0, Property).IsNotMin(int.MinValue, Property).IsMax(0, Property).IsNotMax(int.MaxValue, Property)
      .AreEquals(1, 2, Property).AreNotEquals(1, 1, Property)
      .Contains(1, list, Property).NotContains(2, list, Property).All(2, list, Property).NotAll(2, new[] { 2, 2 }, Property);

    // Assert
    AssertCodes(validation, "T.VLD.INT1", 12, "T.VLD.INT2", 4);
  }

  // Testa que cada comparação de long que falha usa o código T.VLD.LNG1, e cada comparação com lista, o T.VLD.LNG2
  [Fact]
  public void LongValidation_ShouldUseTypeCodes()
  {
    // Arrange
    var validation = new Validation();
    var list = new[] { 2L, 3L };

    // Act
    validation
      .IsGreater(1L, 1, Property).IsGreaterOrEquals(1L, 2, Property).IsLower(1L, 1, Property).IsLowerOrEquals(2L, 1, Property)
      .IsBetween(5L, 1, 3, Property).IsNotBetween(2L, 1, 3, Property)
      .IsMin(0L, Property).IsNotMin(long.MinValue, Property).IsMax(0L, Property).IsNotMax(long.MaxValue, Property)
      .AreEquals(1L, 2, Property).AreNotEquals(1L, 1, Property)
      .Contains(1L, list, Property).NotContains(2L, list, Property).All(2L, list, Property).NotAll(2L, new[] { 2L, 2L }, Property);

    // Assert
    AssertCodes(validation, "T.VLD.LNG1", 12, "T.VLD.LNG2", 4);
  }

  // Testa que cada comparação de decimal que falha usa o código T.VLD.DEC1, e cada comparação com lista, o T.VLD.DEC2
  [Fact]
  public void DecimalValidation_ShouldUseTypeCodes()
  {
    // Arrange
    var validation = new Validation();
    var list = new[] { 2m, 3m };

    // Act
    validation
      .IsGreater(1m, 1, Property).IsGreaterOrEquals(1m, 2, Property).IsLower(1m, 1, Property).IsLowerOrEquals(2m, 1, Property)
      .IsBetween(5m, 1, 3, Property).IsNotBetween(2m, 1, 3, Property)
      .IsMin(0m, Property).IsNotMin(decimal.MinValue, Property).IsMax(0m, Property).IsNotMax(decimal.MaxValue, Property)
      .AreEquals(1m, 2, Property).AreNotEquals(1m, 1, Property)
      .Contains(1m, list, Property).NotContains(2m, list, Property).All(2m, list, Property).NotAll(2m, new[] { 2m, 2m }, Property);

    // Assert
    AssertCodes(validation, "T.VLD.DEC1", 12, "T.VLD.DEC2", 4);
  }

  // Testa que cada comparação de double que falha usa o código T.VLD.DBL1, e cada comparação com lista, o T.VLD.DBL2
  [Fact]
  public void DoubleValidation_ShouldUseTypeCodes()
  {
    // Arrange
    var validation = new Validation();
    var list = new[] { 2d, 3d };

    // Act
    validation
      .IsGreater(1d, 1, Property).IsGreaterOrEquals(1d, 2, Property).IsLower(1d, 1, Property).IsLowerOrEquals(2d, 1, Property)
      .IsBetween(5d, 1, 3, Property).IsNotBetween(2d, 1, 3, Property)
      .IsMin(0d, Property).IsNotMin(double.MinValue, Property).IsMax(0d, Property).IsNotMax(double.MaxValue, Property)
      .AreEquals(1d, 2, Property).AreNotEquals(1d, 1, Property)
      .Contains(1d, list, Property).NotContains(2d, list, Property).All(2d, list, Property).NotAll(2d, new[] { 2d, 2d }, Property);

    // Assert
    AssertCodes(validation, "T.VLD.DBL1", 12, "T.VLD.DBL2", 4);
  }

  // Testa que cada comparação de float que falha usa o código T.VLD.FLT1, e cada comparação com lista, o T.VLD.FLT2
  [Fact]
  public void FloatValidation_ShouldUseTypeCodes()
  {
    // Arrange
    var validation = new Validation();
    var list = new[] { 2f, 3f };

    // Act
    validation
      .IsGreater(1f, 1, Property).IsGreaterOrEquals(1f, 2, Property).IsLower(1f, 1, Property).IsLowerOrEquals(2f, 1, Property)
      .IsBetween(5f, 1, 3, Property).IsNotBetween(2f, 1, 3, Property)
      .IsMin(0f, Property).IsNotMin(float.MinValue, Property).IsMax(0f, Property).IsNotMax(float.MaxValue, Property)
      .AreEquals(1f, 2, Property).AreNotEquals(1f, 1, Property)
      .Contains(1f, list, Property).NotContains(2f, list, Property).All(2f, list, Property).NotAll(2f, new[] { 2f, 2f }, Property);

    // Assert
    AssertCodes(validation, "T.VLD.FLT1", 12, "T.VLD.FLT2", 4);
  }

  // Testa que cada comparação de DateTime que falha usa o código T.VLD.DTT1, e cada comparação com lista, o T.VLD.DTT2
  [Fact]
  public void DateTimeValidation_ShouldUseTypeCodes()
  {
    // Arrange
    var validation = new Validation();
    var day1 = new DateTime(2026, 1, 1);
    var day2 = new DateTime(2026, 1, 2);
    var day3 = new DateTime(2026, 1, 3);
    var day5 = new DateTime(2026, 1, 5);
    var list = new[] { day2, day3 };

    // Act
    validation
      .IsGreater(day1, day1, Property).IsGreaterOrEquals(day1, day2, Property).IsLower(day1, day1, Property).IsLowerOrEquals(day2, day1, Property)
      .IsBetween(day5, day1, day3, Property).IsNotBetween(day2, day1, day3, Property)
      .IsMin(day1, Property).IsNotMin(DateTime.MinValue, Property).IsMax(day1, Property).IsNotMax(DateTime.MaxValue, Property)
      .AreEquals(day1, day2, Property).AreNotEquals(day1, day1, Property)
      .Contains(day1, list, Property).NotContains(day2, list, Property).All(day2, list, Property).NotAll(day2, new[] { day2, day2 }, Property);

    // Assert
    AssertCodes(validation, "T.VLD.DTT1", 12, "T.VLD.DTT2", 4);
  }

  // Testa que cada comparação de TimeSpan que falha usa o código T.VLD.TMS1, e cada comparação com lista, o T.VLD.TMS2
  [Fact]
  public void TimeSpanValidation_ShouldUseTypeCodes()
  {
    // Arrange
    var validation = new Validation();
    var one = TimeSpan.FromHours(1);
    var two = TimeSpan.FromHours(2);
    var three = TimeSpan.FromHours(3);
    var five = TimeSpan.FromHours(5);
    var list = new[] { two, three };

    // Act
    validation
      .IsGreater(one, one, Property).IsGreaterOrEquals(one, two, Property).IsLower(one, one, Property).IsLowerOrEquals(two, one, Property)
      .IsBetween(five, one, three, Property).IsNotBetween(two, one, three, Property)
      .IsMin(one, Property).IsNotMin(TimeSpan.MinValue, Property).IsMax(one, Property).IsNotMax(TimeSpan.MaxValue, Property)
      .AreEquals(one, two, Property).AreNotEquals(one, one, Property)
      .Contains(one, list, Property).NotContains(two, list, Property).All(two, list, Property).NotAll(two, new[] { two, two }, Property);

    // Assert
    AssertCodes(validation, "T.VLD.TMS1", 12, "T.VLD.TMS2", 4);
  }

  // Confere a quantidade de notificações com cada código, na ordem em que as validações foram feitas
  private static void AssertCodes(Validation validation, string comparisonCode, int comparisons, string listCode, int lists)
  {
    var expected = Enumerable.Repeat(comparisonCode, comparisons).Concat(Enumerable.Repeat(listCode, lists));

    Assert.Equal(expected, validation.Codes);
    Assert.All(validation.Keys, key => Assert.Equal(Property, key));
  }
}

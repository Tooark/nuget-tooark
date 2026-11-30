using Tooark.ValueObjects;

namespace Tooark.Tests.ValueObjects;

public class AuditValueObjectsToStringTests
{
  // Os objetos de auditoria devolvem o Guid em texto, e o Guid vazio quando são inválidos, nunca o nome do tipo
  [Fact]
  public void ToString_ShouldReturnTheGuid_OrTheEmptyGuidWhenInvalid()
  {
    // Arrange
    var id = Guid.NewGuid();

    // Act & Assert
    Assert.Equal(id.ToString(), new CreatedBy(id).ToString());
    Assert.Equal(id.ToString(), new UpdatedBy(id).ToString());
    Assert.Equal(id.ToString(), new DeletedBy(id).ToString());
    Assert.Equal(id.ToString(), new RestoredBy(id).ToString());
    Assert.Equal(Guid.Empty.ToString(), new CreatedBy(Guid.Empty).ToString());
    Assert.Equal(Guid.Empty.ToString(), new UpdatedBy(Guid.Empty).ToString());
    Assert.Equal(Guid.Empty.ToString(), new DeletedBy(Guid.Empty).ToString());
    Assert.Equal(Guid.Empty.ToString(), new RestoredBy(Guid.Empty).ToString());
    Assert.Equal($"por {id}", $"por {new CreatedBy(id)}");
  }
}

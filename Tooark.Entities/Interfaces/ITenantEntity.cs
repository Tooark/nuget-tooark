namespace Tooark.Entities.Interfaces;

/// <summary>
/// Interface das entidades que pertencem a um tenant.
/// </summary>
/// <remarks>
/// <para>
/// A entidade declara a propriedade <c>public Guid TenantId { get; private set; }</c>: o setter privado impede que o
/// código da aplicação troque o dono de uma linha, e o Entity Framework Core continua conseguindo preenchê-la. O
/// identificador é o <see cref="Guid"/> interno do tenant, como o <c>Id</c> das entidades do Tooark, e não o
/// identificador externo do provedor de identidade.
/// </para>
/// <para>
/// A interface só marca a entidade. Quem preenche o tenant na inclusão, recusa a gravação em outro tenant e filtra as
/// consultas é o <c>Tooark.Entities.EntityFrameworkCore</c>, com o tenant informado pelo <see cref="ITenantProvider"/>.
/// </para>
/// </remarks>
public interface ITenantEntity
{
  /// <summary>
  /// Identificador do tenant dono da entidade.
  /// </summary>
  /// <value>
  /// O identificador interno do tenant, ou <see cref="Guid.Empty"/> enquanto a entidade nova ainda não recebeu um.
  /// </value>
  Guid TenantId { get; }
}

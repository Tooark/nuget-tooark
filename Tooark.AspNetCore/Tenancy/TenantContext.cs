using Tooark.Entities.Interfaces;

namespace Tooark.AspNetCore.Tenancy;

/// <summary>
/// Tenant corrente do escopo, resolvido pelo middleware do <c>UseTooarkTenant</c> uma vez por requisição.
/// </summary>
/// <remarks>
/// <para>
/// Registrado com escopo pelo <c>AddTooarkTenant</c>, que também registra o <see cref="ITenantProvider"/> como esta
/// mesma instância. O <c>DbContext</c> que recebe o <see cref="ITenantProvider"/> no construtor lê o tenant daqui a cada
/// consulta, então enxerga o valor resolvido mesmo quando foi criado antes do middleware.
/// </para>
/// <para>
/// Fora de uma requisição, o código em segundo plano que cria o próprio escopo pode informar o tenant com
/// <see cref="SetTenantId(Guid?)"/> antes de usar o contexto, para processar o trabalho de um tenant com o filtro e o
/// carimbo valendo. Sem essa chamada, o escopo fica sem tenant.
/// </para>
/// </remarks>
public sealed class TenantContext : ITenantProvider
{
  /// <summary>
  /// Identificador interno do tenant corrente.
  /// </summary>
  /// <value>
  /// O tenant resolvido para a requisição, ou <c>null</c> quando não há tenant: requisição sem usuário autenticado,
  /// usuário sem a claim do tenant, ou identificador que o <see cref="ITenantResolver"/> não reconheceu.
  /// </value>
  public Guid? TenantId { get; private set; }

  /// <summary>
  /// Define o tenant corrente do escopo.
  /// </summary>
  /// <param name="tenantId">O identificador interno do tenant, ou <c>null</c> para ficar sem tenant.</param>
  public void SetTenantId(Guid? tenantId) => TenantId = tenantId == Guid.Empty ? null : tenantId;
}

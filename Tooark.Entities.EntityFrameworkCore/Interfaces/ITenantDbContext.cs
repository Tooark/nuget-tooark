using Tooark.Entities.Interfaces;

namespace Tooark.Entities.EntityFrameworkCore.Interfaces;

/// <summary>
/// Interface do contexto que informa o tenant corrente ao filtro de consulta e ao interceptor.
/// </summary>
/// <remarks>
/// <para>
/// O modelo do Entity Framework Core é montado uma vez por tipo de contexto, e o filtro de tenant precisa ler o tenant
/// a cada consulta. O Entity Framework Core troca, em cada consulta, a referência ao contexto capturada no filtro pela
/// instância que está consultando: por isso o filtro lê o tenant deste membro do próprio contexto, e não de um valor
/// guardado na montagem do modelo.
/// </para>
/// <para>
/// A implementação comum repassa o <see cref="ITenantProvider"/> recebido no construtor do contexto:
/// <c>public Guid? CurrentTenantId =&gt; tenantProvider.TenantId;</c>. O contexto que implementa esta interface passa a
/// ser também a fonte do tenant do interceptor, para que consultas e gravações vejam o mesmo tenant.
/// </para>
/// </remarks>
public interface ITenantDbContext
{
  /// <summary>
  /// Identificador do tenant corrente.
  /// </summary>
  /// <value>
  /// O identificador interno do tenant, ou <c>null</c> quando não há tenant. Sem tenant, as consultas às entidades com
  /// tenant não devolvem nada. <see cref="Guid.Empty"/> conta como ausente.
  /// </value>
  Guid? CurrentTenantId { get; }
}

namespace Tooark.Entities.Interfaces;

/// <summary>
/// Interface que informa o tenant corrente.
/// </summary>
/// <remarks>
/// <para>
/// A origem do tenant depende do host: em uma API ele vem do usuário autenticado (a claim <c>tid</c> do Entra, a
/// <c>org_id</c> do Auth0), mapeado para o identificador interno; em um worker, do job que está sendo processado. O
/// <c>Tooark.AspNetCore</c> traz uma implementação que resolve o tenant uma vez por requisição; fora dele, a
/// implementação é da aplicação.
/// </para>
/// <para>
/// O contrato fica neste pacote, que não depende do Entity Framework Core nem do ASP.NET Core, para que os pacotes que
/// leem o tenant (o <c>Tooark.Entities.EntityFrameworkCore</c>, o <c>Tooark.AspNetCore</c>, o <c>Tooark.Caching</c>) usem a
/// mesma interface.
/// </para>
/// </remarks>
public interface ITenantProvider
{
  /// <summary>
  /// Identificador do tenant corrente.
  /// </summary>
  /// <value>
  /// O identificador interno do tenant, ou <c>null</c> quando não há tenant: requisição sem usuário autenticado,
  /// identificador que não corresponde a nenhum tenant, código administrativo ou em segundo plano. Sem tenant, as
  /// consultas filtradas por tenant não devolvem nada. <see cref="Guid.Empty"/> conta como ausente.
  /// </value>
  Guid? TenantId { get; }
}

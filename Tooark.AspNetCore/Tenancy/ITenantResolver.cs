namespace Tooark.AspNetCore.Tenancy;

/// <summary>
/// Interface que mapeia o identificador externo do tenant, vindo do provedor de identidade, para o identificador
/// interno da aplicação.
/// </summary>
/// <remarks>
/// <para>
/// O padrão é o <see cref="GuidTenantResolver"/>, que aceita o valor da claim quando ele já é um GUID, como a
/// <c>tid</c> do Microsoft Entra ID. Implemente esta interface quando o identificador externo não é o interno: a
/// organização <c>org_abc123</c> do Auth0, ou um GUID do Entra que a aplicação guarda numa tabela de tenants com
/// identificador próprio. Registre a implementação com <c>AddTooarkTenant&lt;TResolver&gt;()</c>.
/// </para>
/// <para>
/// O resolvedor é registrado com escopo e chamado no máximo uma vez por requisição, pelo middleware do
/// <c>UseTooarkTenant</c>, só quando o usuário autenticado traz um único valor da claim: pode depender do
/// <c>DbContext</c> da aplicação. Quando a consulta tem custo, mantenha um
/// cache dentro do resolvedor. A configuração de cada tenant continua na aplicação: o resolvedor só devolve o
/// identificador.
/// </para>
/// </remarks>
public interface ITenantResolver
{
  /// <summary>
  /// Mapeia o identificador externo do tenant para o identificador interno.
  /// </summary>
  /// <param name="externalTenantId">O valor da claim do tenant, sem os espaços das extremidades e nunca vazio.</param>
  /// <param name="cancellationToken">O token de cancelamento da requisição.</param>
  /// <returns>
  /// O identificador interno do tenant, ou <c>null</c> quando o identificador externo não corresponde a nenhum tenant.
  /// Sem tenant, as consultas filtradas por tenant não devolvem nada. <see cref="Guid.Empty"/> conta como ausente.
  /// </returns>
  ValueTask<Guid?> ResolveAsync(string externalTenantId, CancellationToken cancellationToken = default);
}

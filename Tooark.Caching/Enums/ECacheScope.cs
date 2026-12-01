namespace Tooark.Caching.Enums;

/// <summary>
/// Escopo de uma entrada do cache: do tenant corrente ou compartilhada por todos os tenants.
/// </summary>
/// <remarks>
/// O escopo entra na chave que vai para o cache, então a mesma chave da aplicação em escopos diferentes são duas
/// entradas que não se enxergam. Sem isolamento por tenant (nenhum <c>ITenantProvider</c> registrado, ou
/// <c>Cache:TenantScope</c> desligado), os dois escopos são o mesmo.
/// </remarks>
public enum ECacheScope
{
  /// <summary>
  /// A entrada pertence ao tenant corrente. Padrão.
  /// </summary>
  /// <remarks>
  /// Com isolamento por tenant, cada tenant tem a sua cópia da entrada, e um tenant nunca lê a de outro. Sem tenant
  /// corrente, a entrada não é lida nem gravada: o factory roda a cada chamada, e a remoção falha com
  /// <c>Cache.Tenant.NotResolved</c>.
  /// </remarks>
  Tenant = 0,

  /// <summary>
  /// A entrada é compartilhada por todos os tenants e também vale sem tenant corrente.
  /// </summary>
  /// <remarks>
  /// Use para o que não pertence a nenhum tenant: tabelas de referência, configuração global, o mapeamento do
  /// identificador externo do tenant para o interno. Um dado de tenant guardado neste escopo fica visível para todos
  /// os tenants.
  /// </remarks>
  Shared = 1
}

namespace Tooark.Entities.EntityFrameworkCore.Options;

/// <summary>
/// Opções das convenções aplicadas ao modelo pelo <c>ApplyTooarkConventions</c>.
/// </summary>
/// <remarks>
/// Só podem ser definidas por código, pela <c>Action&lt;EntityConventionOptions&gt;</c> da sobrecarga
/// <c>ApplyTooarkConventions(this, options =&gt; ...)</c>, chamada no <c>OnModelCreating</c>: não há seção de
/// configuração. O modelo é montado uma vez por tipo de contexto, então o valor vale para todas as instâncias do
/// contexto.
/// </remarks>
public sealed class EntityConventionOptions
{
  #region Properties

  /// <summary>
  /// Inclui o tenant nas chaves estrangeiras entre entidades com tenant. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, toda chave estrangeira de uma entidade que implementa <c>ITenantEntity</c> para outra que também
  /// implementa passa a ser composta pelo tenant: <c>(TenantId, ProjectId)</c> aponta para <c>(TenantId, Id)</c> do
  /// principal, que ganha uma chave alternativa com esse par. O banco só aceita a referência quando a linha apontada é
  /// do mesmo tenant da linha que aponta, por qualquer caminho de gravação: <c>SaveChanges</c>, <c>ExecuteUpdate</c> e
  /// SQL enviado direto. A exclusão em cascata também fica dentro do tenant.
  /// </para>
  /// <para>
  /// Liga uma mudança de esquema: a aplicação precisa gerar uma migração, e a migração falha quando o banco já tem
  /// referências entre tenants. A montagem do modelo falha, com a relação na mensagem, quando uma chave estrangeira
  /// não pode ser convertida: a de uma entidade sem tenant para uma com tenant, inclusive a tabela de junção que o
  /// Entity Framework Core cria sozinho numa relação muitos-para-muitos
  /// (<c>Entities.Conventions.TenantForeignKeyWithoutTenant</c>), a com <c>DeleteBehavior.SetNull</c>, em que o banco
  /// anularia também o tenant (<c>Entities.Conventions.TenantForeignKeySetNull</c>), e a que já inclui o
  /// <c>TenantId</c> em outra posição (<c>Entities.Conventions.TenantForeignKeyNotSupported</c>).
  /// </para>
  /// <para>
  /// Com o valor ligado, o <c>TenantId</c> do principal passa a fazer parte de uma chave, e o Entity Framework Core
  /// recusa, com a própria exceção, a troca do tenant de uma entidade principal já gravada, antes do interceptor. O
  /// índice que a convenção criaria no <c>TenantId</c> do principal não é criado, porque a chave alternativa começa
  /// por ele.
  /// </para>
  /// <para>
  /// A partir da v6, o padrão passa a ser true.
  /// </para>
  /// </remarks>
  public bool TenantForeignKeys { get; set; }

  #endregion
}

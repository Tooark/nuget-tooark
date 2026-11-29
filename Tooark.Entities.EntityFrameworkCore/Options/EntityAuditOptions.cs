using Tooark.Entities.EntityFrameworkCore.Interfaces;

namespace Tooark.Entities.EntityFrameworkCore.Options;

/// <summary>
/// Opções da auditoria e da exclusão lógica aplicadas pelo interceptor das entidades.
/// </summary>
/// <remarks>
/// Só podem ser definidas por código, pela <c>Action&lt;EntityAuditOptions&gt;</c> do
/// <c>AddTooarkEntityFrameworkCore</c>: não há seção de configuração. Valem só para o contexto que recebe o
/// interceptor com <c>AddTooarkInterceptors</c>. Com <see cref="StampAudit"/> e <see cref="SoftDelete"/> desligados,
/// o interceptor não carimba nada e não resolve o usuário. As regras de tenant das entidades que implementam
/// <c>ITenantEntity</c> não dependem destas opções e valem com qualquer combinação delas.
/// </remarks>
public class EntityAuditOptions
{
  #region Properties

  /// <summary>
  /// Autor das gravações quando não há usuário atual. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Vale quando <see cref="ICurrentUser.Id"/> é nulo ou <c>Guid.Empty</c>, ou quando nenhum
  /// <see cref="ICurrentUser"/> está registrado: jobs em segundo plano, seeders e workers. Numa aplicação com os
  /// dois, o usuário atual prevalece quando tem identificador, e este valor cobre o trabalho feito fora de uma
  /// requisição.
  /// </para>
  /// <para>
  /// Sem usuário atual e sem este valor, a gravação que precisa de um autor (criar, atualizar ou excluir logicamente
  /// uma entidade com auditoria) lança <c>Entities.Audit.CurrentUserRequired</c> e nada é gravado; a que só mexe em
  /// entidades sem auditoria não precisa de autor. <c>Guid.Empty</c> aqui conta como ausente. Com chave estrangeira
  /// para a tabela de usuários, use um identificador que exista nela.
  /// </para>
  /// </remarks>
  public Guid? SystemUserId { get; set; }

  /// <summary>
  /// Preenche, na gravação, os campos de criação e de atualização das entidades com auditoria. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, a entidade adicionada recebe o autor e a data de criação quando <c>CreatedById</c> ainda é vazio, e a
  /// modificada recebe o autor e a data de atualização, com a <c>Version</c> incrementada nas entidades versionadas,
  /// quando a aplicação ainda não a carimbou nesta unidade de trabalho. O que a aplicação já preencheu fica como está.
  /// </para>
  /// <para>
  /// Com false, a aplicação volta a ser responsável por chamar <c>SetCreatedBy</c> e <c>SetUpdatedBy</c>: sem a
  /// chamada, os campos ficam vazios e a <c>Version</c> não sobe, e o controle de concorrência deixa de detectar o
  /// conflito. A exclusão lógica continua registrando o autor, porque é ela quem chama <c>SetDeleted</c>.
  /// </para>
  /// </remarks>
  public bool StampAudit { get; set; } = true;

  /// <summary>
  /// Converte o <c>Remove()</c> em exclusão lógica nas entidades que a suportam. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, o <c>Remove()</c> de uma <c>SoftDeletableEntity</c> ou de uma <c>AuditableEntity</c> vira um
  /// <c>UPDATE</c>: a linha fica no banco com <c>Deleted = true</c> e o autor da exclusão. As demais entidades são
  /// apagadas de verdade, inclusive os dependentes carregados sem exclusão lógica removidos em cascata, e também a
  /// linha que já estava excluída logicamente no banco: um segundo <c>Remove()</c> a apaga.
  /// </para>
  /// <para>
  /// Com false, o <c>Remove()</c> apaga a linha também nas entidades que suportam exclusão lógica. O filtro de
  /// consulta do <c>ApplyTooarkConventions</c> não depende desta opção: as linhas já excluídas logicamente continuam
  /// fora das consultas.
  /// </para>
  /// </remarks>
  public bool SoftDelete { get; set; } = true;

  #endregion
}

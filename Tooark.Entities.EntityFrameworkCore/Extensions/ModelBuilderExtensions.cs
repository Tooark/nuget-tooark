using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Tooark.Entities.EntityFrameworkCore.Interfaces;
using Tooark.Entities.Interfaces;
using Tooark.Exceptions;

namespace Tooark.Entities.EntityFrameworkCore.Extensions;

/// <summary>
/// Classe com as extensões que aplicam as convenções das entidades do Tooark ao modelo.
/// </summary>
public static class ModelBuilderExtensions
{
  #region Constants

  /// <summary>
  /// Nome do filtro de excluídos quando a entidade usa filtros nomeados.
  /// </summary>
  /// <remarks>
  /// Filtros nomeados existem a partir do Entity Framework Core 10, que não aceita um filtro sem nome na
  /// mesma entidade. Só nesse caso o filtro de excluídos recebe este nome, e pode ser desligado sozinho com
  /// <c>IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilterName])</c>. Toda entidade com tenant está nesse
  /// caso, porque o filtro de tenant é sempre nomeado.
  /// </remarks>
  public const string SoftDeleteFilterName = "Tooark.SoftDelete";

  /// <summary>
  /// Nome do filtro de tenant, aplicado às entidades que implementam <see cref="ITenantEntity"/>.
  /// </summary>
  /// <remarks>
  /// O filtro é sempre nomeado, para que o código administrativo ou em segundo plano o desligue sozinho com
  /// <c>IgnoreQueryFilters([ModelBuilderExtensions.TenantFilterName])</c>, mantendo o de excluídos. O
  /// <c>IgnoreQueryFilters()</c> sem argumentos desliga os dois.
  /// </remarks>
  public const string TenantFilterName = "Tooark.Tenant";

  #endregion

  #region Private Fields

  /// <summary>
  /// Nome da propriedade que marca a exclusão lógica, igual nas duas classes base que a declaram.
  /// </summary>
  private const string DeletedProperty = nameof(SoftDeletableEntity.Deleted);

  /// <summary>
  /// Nome da propriedade de versão, igual nas duas classes base que a declaram.
  /// </summary>
  private const string VersionProperty = nameof(VersionedEntity.Version);

  /// <summary>
  /// Nome da propriedade com o tenant da entidade.
  /// </summary>
  private const string TenantProperty = nameof(ITenantEntity.TenantId);

  /// <summary>
  /// Propriedade do contexto lida pelo filtro de tenant. Vem da interface, para valer também quando o contexto a
  /// implementa de forma explícita.
  /// </summary>
  private static readonly PropertyInfo CurrentTenantIdProperty =
    typeof(ITenantDbContext).GetProperty(nameof(ITenantDbContext.CurrentTenantId))!;

  /// <summary>
  /// Método que trata o tenant vazio como ausente dentro do filtro.
  /// </summary>
  private static readonly MethodInfo NormalizeTenantMethod =
    typeof(ModelBuilderExtensions).GetMethod(nameof(NormalizeTenant), BindingFlags.NonPublic | BindingFlags.Static)!;

  #endregion

  #region Methods

  /// <summary>
  /// Aplica o filtro de excluídos e o token de concorrência às entidades do Tooark que já estão no modelo.
  /// </summary>
  /// <remarks>
  /// Chame por último no <c>OnModelCreating</c>: o método só enxerga as entidades já adicionadas ao modelo, e
  /// um <c>HasQueryFilter</c> chamado depois substitui o filtro de excluídos. O filtro que a entidade já tem
  /// é preservado e combinado com o de excluídos.
  /// O filtro vale para as descendentes de <see cref="SoftDeletableEntity"/> e de
  /// <see cref="AuditableEntity"/>, e o token de concorrência para as de <see cref="VersionedEntity"/> e de
  /// <see cref="AuditableEntity"/>. Tipos owned ficam de fora, e tipos sem chave recebem só o filtro.
  /// <para>
  /// Esta sobrecarga não aplica o filtro de tenant, que precisa do contexto para ler o tenant a cada consulta. Um
  /// modelo com entidades que implementam <see cref="ITenantEntity"/> falha na montagem com
  /// <c>Entities.Conventions.TenantContextRequired</c>, para que os dados de um tenant nunca fiquem sem filtro: use a
  /// sobrecarga que recebe o contexto.
  /// </para>
  /// </remarks>
  /// <param name="modelBuilder">O construtor do modelo.</param>
  /// <returns>O construtor do modelo, com as convenções aplicadas.</returns>
  /// <exception cref="ArgumentNullException">Quando o construtor do modelo é nulo.</exception>
  /// <exception cref="InternalServerErrorException">
  /// Quando uma entidade com exclusão lógica faz parte de uma hierarquia cuja raiz não a suporta, ou quando o modelo
  /// tem entidades com tenant.
  /// </exception>
  public static ModelBuilder ApplyTooarkConventions(this ModelBuilder modelBuilder)
  {
    ArgumentNullException.ThrowIfNull(modelBuilder);

    return Apply(modelBuilder, null);
  }

  /// <summary>
  /// Aplica o filtro de tenant, o filtro de excluídos e o token de concorrência às entidades do Tooark que já estão
  /// no modelo.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Faz o mesmo que <see cref="ApplyTooarkConventions(ModelBuilder)"/> e, nas raízes de hierarquia que implementam
  /// <see cref="ITenantEntity"/>, acrescenta:
  /// </para>
  /// <list type="bullet">
  /// <item><description>
  /// o filtro nomeado <see cref="TenantFilterName"/>, <c>entity.TenantId == context.CurrentTenantId</c>, lido a cada
  /// consulta: sem tenant corrente (nulo ou <see cref="Guid.Empty"/>), a consulta não devolve nada;
  /// </description></item>
  /// <item><description>
  /// o filtro de excluídos com o nome <see cref="SoftDeleteFilterName"/>, porque o Entity Framework Core 10 não aceita
  /// filtro nomeado e filtro sem nome na mesma entidade;
  /// </description></item>
  /// <item><description>
  /// o <c>TenantId</c> como token de concorrência, nas entidades com chave: todo <c>UPDATE</c> e <c>DELETE</c> leva
  /// <c>WHERE tenant = valor lido</c>, e uma entidade desconectada que alega outro tenant não altera a linha;
  /// </description></item>
  /// <item><description>
  /// um índice no <c>TenantId</c>, nas entidades com chave, quando a aplicação ainda não declarou um índice que comece
  /// por ele: toda consulta à entidade passa a filtrar pelo tenant.
  /// </description></item>
  /// </list>
  /// <para>
  /// Chame <c>modelBuilder.ApplyTooarkConventions(this)</c> por último no <c>OnModelCreating</c> do contexto. O
  /// Entity Framework Core troca, a cada consulta, a referência ao contexto guardada no filtro pela instância que está
  /// consultando, e é assim que o tenant é lido por consulta, embora o modelo seja montado uma vez só. Um filtro sem
  /// nome declarado pela aplicação em uma entidade com tenant falha com
  /// <c>Entities.Conventions.TenantAnonymousFilter</c>: declare-o com nome, em
  /// <c>HasQueryFilter("Nome", ...)</c>. Num modelo sem entidades com tenant, o resultado é o mesmo da outra
  /// sobrecarga.
  /// </para>
  /// </remarks>
  /// <typeparam name="TContext">O tipo do contexto, que informa o tenant corrente.</typeparam>
  /// <param name="modelBuilder">O construtor do modelo.</param>
  /// <param name="context">O contexto que está montando o modelo (<c>this</c>).</param>
  /// <returns>O construtor do modelo, com as convenções aplicadas.</returns>
  /// <exception cref="ArgumentNullException">Quando o construtor do modelo ou o contexto é nulo.</exception>
  /// <exception cref="InternalServerErrorException">
  /// Quando uma hierarquia tem entidades com exclusão lógica ou com tenant abaixo de uma raiz que não as suporta,
  /// quando o <c>TenantId</c> não está mapeado como <see cref="Guid"/>, ou quando a entidade com tenant já tem um
  /// filtro sem nome.
  /// </exception>
  public static ModelBuilder ApplyTooarkConventions<TContext>(this ModelBuilder modelBuilder, TContext context)
    where TContext : DbContext, ITenantDbContext
  {
    ArgumentNullException.ThrowIfNull(modelBuilder);
    ArgumentNullException.ThrowIfNull(context);

    // A constante tem o tipo do contexto: é por esse tipo que o Entity Framework Core a reconhece e a troca, em cada
    // consulta, pela instância que está consultando. O tenant vazio vira nulo na mesma expressão, que é avaliada como
    // um único parâmetro.
    var currentTenant = Expression.Call(
      NormalizeTenantMethod,
      Expression.Property(Expression.Constant(context, typeof(TContext)), CurrentTenantIdProperty)
    );

    return Apply(modelBuilder, currentTenant);
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Percorre as entidades do modelo e aplica as convenções.
  /// </summary>
  /// <param name="modelBuilder">O construtor do modelo.</param>
  /// <param name="currentTenant">A expressão que lê o tenant corrente do contexto, ou nulo sem contexto.</param>
  /// <returns>O construtor do modelo, com as convenções aplicadas.</returns>
  private static ModelBuilder Apply(ModelBuilder modelBuilder, Expression? currentTenant)
  {
    // Os filtros pertencem à raiz da hierarquia, que é visitada uma vez para cada tipo derivado
    var filteredRoots = new HashSet<IMutableEntityType>();
    var tenantRoots = new HashSet<IMutableEntityType>();

    // A lista é copiada porque alterar o modelo durante a enumeração não é seguro
    foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
    {
      // Um tipo owned não tem filtro próprio nem concorrência própria: ele segue o dono
      if (entityType.IsOwned())
      {
        continue;
      }

      var clrType = entityType.ClrType;

      // O token só faz sentido onde há linha a atualizar, o que exclui os tipos sem chave
      if (IsVersioned(clrType) && entityType.FindPrimaryKey() is not null && entityType.FindProperty(VersionProperty) is { } version)
      {
        version.IsConcurrencyToken = true;
      }

      // O tenant vem antes da exclusão lógica: com o filtro de tenant, que é nomeado, já na raiz, o de excluídos
      // também entra nomeado, e o Entity Framework Core não chega a ver os dois tipos de filtro misturados
      if (IsTenant(clrType))
      {
        ApplyTenantFilter(entityType, tenantRoots, currentTenant);
      }

      if (IsSoftDeletable(clrType))
      {
        ApplySoftDeleteFilter(entityType, filteredRoots);
      }
    }

    return modelBuilder;
  }

  /// <summary>
  /// Verifica se o tipo descende de uma classe base com exclusão lógica.
  /// </summary>
  /// <param name="type">O tipo CLR da entidade.</param>
  /// <returns><c>true</c> quando o tipo suporta exclusão lógica.</returns>
  private static bool IsSoftDeletable(Type type) =>
    typeof(SoftDeletableEntity).IsAssignableFrom(type) || typeof(AuditableEntity).IsAssignableFrom(type);

  /// <summary>
  /// Verifica se o tipo descende de uma classe base com versão.
  /// </summary>
  /// <param name="type">O tipo CLR da entidade.</param>
  /// <returns><c>true</c> quando o tipo tem versão.</returns>
  private static bool IsVersioned(Type type) =>
    typeof(VersionedEntity).IsAssignableFrom(type) || typeof(AuditableEntity).IsAssignableFrom(type);

  /// <summary>
  /// Verifica se o tipo pertence a um tenant.
  /// </summary>
  /// <param name="type">O tipo CLR da entidade.</param>
  /// <returns><c>true</c> quando o tipo implementa <see cref="ITenantEntity"/>.</returns>
  private static bool IsTenant(Type type) => typeof(ITenantEntity).IsAssignableFrom(type);

  /// <summary>
  /// Trata o tenant vazio como ausente.
  /// </summary>
  /// <remarks>
  /// Chamado dentro do filtro de tenant, a cada consulta, sobre o valor lido do contexto. Sem isso, um tenant corrente
  /// vazio enxergaria as linhas gravadas sem tenant por fora do interceptor.
  /// </remarks>
  /// <param name="tenantId">O tenant informado pelo contexto.</param>
  /// <returns>O tenant, ou <c>null</c> quando ele é nulo ou vazio.</returns>
  private static Guid? NormalizeTenant(Guid? tenantId) => tenantId == Guid.Empty ? null : tenantId;

  /// <summary>
  /// Aplica o filtro de tenant, o token de concorrência e o índice na raiz da hierarquia da entidade.
  /// </summary>
  /// <param name="entityType">A entidade com tenant.</param>
  /// <param name="tenantRoots">As raízes que já receberam o filtro.</param>
  /// <param name="currentTenant">A expressão que lê o tenant corrente do contexto, ou nulo sem contexto.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando a raiz não tem tenant, quando não há contexto, quando o <c>TenantId</c> não está mapeado como
  /// <see cref="Guid"/>, ou quando a raiz tem um filtro sem nome.
  /// </exception>
  private static void ApplyTenantFilter(IMutableEntityType entityType, HashSet<IMutableEntityType> tenantRoots, Expression? currentTenant)
  {
    var root = entityType.GetRootType();

    // O filtro só pode ficar na raiz. Uma raiz sem tenant deixaria as linhas do tipo derivado visíveis a todos os
    // tenants, então a montagem falha.
    if (!IsTenant(root.ClrType))
    {
      throw new InternalServerErrorException(
        $"Entities.Conventions.TenantRootNotSupported;{entityType.DisplayName()};{root.DisplayName()}");
    }

    if (!tenantRoots.Add(root))
    {
      return;
    }

    // Sem o contexto o filtro não teria de onde ler o tenant a cada consulta, e seguir sem filtro exporia os dados de
    // todos os tenants
    if (currentTenant is null)
    {
      throw new InternalServerErrorException($"Entities.Conventions.TenantContextRequired;{root.DisplayName()}");
    }

    // O filtro e o interceptor leem a propriedade da entidade, que precisa estar mapeada e ser um Guid
    if (root.FindProperty(TenantProperty) is not { } tenantId || tenantId.IsShadowProperty() || tenantId.ClrType != typeof(Guid))
    {
      throw new InternalServerErrorException($"Entities.Conventions.TenantPropertyNotMapped;{root.DisplayName()}");
    }

    // O Entity Framework Core 10 recusaria a mistura com um erro que não diz o que fazer; a mensagem aponta a saída,
    // que é dar nome ao filtro da aplicação
    if (root.GetDeclaredQueryFilters().Any(filter => filter.IsAnonymous))
    {
      throw new InternalServerErrorException($"Entities.Conventions.TenantAnonymousFilter;{root.DisplayName()}");
    }

    // A propriedade fora da sombra tem o membro CLR: a propriedade da entidade ou, no mapeamento só pelo campo, o campo
    var parameter = Expression.Parameter(root.ClrType, "entity");
    var tenantOfEntity = Expression.Convert(
      Expression.MakeMemberAccess(parameter, tenantId.PropertyInfo ?? (MemberInfo)tenantId.FieldInfo!),
      typeof(Guid?)
    );

    root.SetQueryFilter(TenantFilterName, Expression.Lambda(Expression.Equal(tenantOfEntity, currentTenant), parameter));

    // Sem chave não há linha a atualizar nem tabela a indexar: os tipos sem chave costumam ser views e consultas
    if (root.FindPrimaryKey() is null)
    {
      return;
    }

    // O tenant entra no WHERE de todo UPDATE e DELETE: a linha de outro tenant não é alterada nem por uma entidade
    // desconectada que alega o tenant corrente
    tenantId.IsConcurrencyToken = true;

    // Toda consulta filtra pelo tenant, e um índice da aplicação que comece por ele já atende o filtro
    if (!root.GetIndexes().Any(index => index.Properties[0] == tenantId))
    {
      root.AddIndex(tenantId);
    }
  }

  /// <summary>
  /// Aplica o filtro de excluídos na raiz da hierarquia da entidade.
  /// </summary>
  /// <param name="entityType">A entidade com exclusão lógica.</param>
  /// <param name="filteredRoots">As raízes que já receberam o filtro.</param>
  /// <exception cref="InternalServerErrorException">Quando a raiz da hierarquia não suporta exclusão lógica.</exception>
  private static void ApplySoftDeleteFilter(IMutableEntityType entityType, HashSet<IMutableEntityType> filteredRoots)
  {
    var root = entityType.GetRootType();

    // O Entity Framework só aceita filtro na raiz da hierarquia. Quando a raiz não tem o campo de exclusão,
    // não há onde aplicá-lo, e seguir em silêncio devolveria as linhas excluídas nas consultas.
    if (!IsSoftDeletable(root.ClrType))
    {
      throw new InternalServerErrorException(
        $"Entities.Conventions.SoftDeleteRootNotSupported;{entityType.DisplayName()};{root.DisplayName()}");
    }

    // A raiz já filtrada cobre os tipos derivados, e sem o campo mapeado não há o que filtrar
    if (!filteredRoots.Add(root) || root.FindProperty(DeletedProperty) is null)
    {
      return;
    }

    var parameter = Expression.Parameter(root.ClrType, "entity");
    var notDeleted = Expression.Not(Expression.Property(parameter, DeletedProperty));

    var declared = root.GetDeclaredQueryFilters();

    // O Entity Framework Core 10 não aceita filtro nomeado e filtro sem nome na mesma entidade: quando a
    // aplicação usa filtros nomeados, ou quando a entidade tem o filtro de tenant, o de excluídos entra como mais
    // um deles.
    if (declared.Any(filter => !filter.IsAnonymous))
    {
      root.SetQueryFilter(SoftDeleteFilterName, Expression.Lambda(notDeleted, parameter));

      return;
    }

    var existing = declared.FirstOrDefault(filter => filter.IsAnonymous)?.Expression;

    // Uma entidade tem um único filtro sem nome: definir outro apagaria o da aplicação, então os dois são
    // combinados em uma só expressão.
    var body = existing is null
      ? (Expression)notDeleted
      : Expression.AndAlso(new ParameterReplacer(existing.Parameters[0], parameter).Visit(existing.Body), notDeleted);

    root.SetQueryFilter(Expression.Lambda(body, parameter));
  }

  /// <summary>
  /// Troca o parâmetro de uma expressão, para que dois filtros usem o mesmo parâmetro ao serem combinados.
  /// </summary>
  /// <param name="source">O parâmetro a ser trocado.</param>
  /// <param name="target">O parâmetro que entra no lugar.</param>
  private sealed class ParameterReplacer(ParameterExpression source, ParameterExpression target) : ExpressionVisitor
  {
    /// <summary>
    /// Devolve o parâmetro novo no lugar do antigo.
    /// </summary>
    /// <param name="node">O parâmetro visitado.</param>
    /// <returns>O parâmetro novo, ou o próprio parâmetro quando não é o que deve ser trocado.</returns>
    protected override Expression VisitParameter(ParameterExpression node) => node == source ? target : base.VisitParameter(node);
  }

  #endregion
}

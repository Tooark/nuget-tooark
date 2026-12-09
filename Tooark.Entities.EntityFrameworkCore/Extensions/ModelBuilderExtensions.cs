using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Tooark.Entities.EntityFrameworkCore.Interfaces;
using Tooark.Entities.EntityFrameworkCore.Options;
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
  /// Nome da propriedade que marca a exclusão lógica.
  /// </summary>
  private const string DeletedProperty = nameof(ISoftDeletable.Deleted);

  /// <summary>
  /// Nome da propriedade de versão.
  /// </summary>
  private const string VersionProperty = nameof(IVersioned.Version);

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
  /// O filtro vale para as entidades que implementam <see cref="ISoftDeletable"/> (as descendentes de
  /// <see cref="SoftDeletableEntity"/> e de <see cref="AuditableEntity"/>), e o token de concorrência para as que
  /// implementam <see cref="IVersioned"/> (as de <see cref="VersionedEntity"/> e de <see cref="AuditableEntity"/>).
  /// Tipos owned ficam de fora, e tipos sem chave recebem só o filtro.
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
  /// Quando uma entidade com exclusão lógica faz parte de uma hierarquia cuja raiz não a suporta, quando o
  /// <c>Deleted</c> dela não está mapeado como <see cref="bool"/>, ou quando o modelo tem entidades com tenant.
  /// </exception>
  public static ModelBuilder ApplyTooarkConventions(this ModelBuilder modelBuilder)
  {
    ArgumentNullException.ThrowIfNull(modelBuilder);

    return Apply(modelBuilder, null, null);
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
  /// quando o <c>Deleted</c> não está mapeado como <see cref="bool"/> ou o <c>TenantId</c> como <see cref="Guid"/>, ou
  /// quando a entidade com tenant já tem um filtro sem nome.
  /// </exception>
  public static ModelBuilder ApplyTooarkConventions<TContext>(this ModelBuilder modelBuilder, TContext context)
    where TContext : DbContext, ITenantDbContext
  {
    ArgumentNullException.ThrowIfNull(modelBuilder);
    ArgumentNullException.ThrowIfNull(context);

    return Apply(modelBuilder, CurrentTenant(context), null);
  }

  /// <summary>
  /// Aplica as convenções da sobrecarga com o contexto e as opções informadas pela aplicação.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Faz o mesmo que <see cref="ApplyTooarkConventions{TContext}(ModelBuilder, TContext)"/> e acrescenta o que as
  /// opções ligarem. Com <see cref="EntityConventionOptions.TenantForeignKeys"/>, as chaves estrangeiras entre
  /// entidades com tenant passam a incluir o tenant, e o banco recusa a referência a uma linha de outro tenant:
  /// </para>
  /// <code>
  /// modelBuilder.ApplyTooarkConventions(this, options =&gt; options.TenantForeignKeys = true);
  /// </code>
  /// <para>
  /// Chame por último no <c>OnModelCreating</c>, como a outra sobrecarga.
  /// </para>
  /// </remarks>
  /// <typeparam name="TContext">O tipo do contexto, que informa o tenant corrente.</typeparam>
  /// <param name="modelBuilder">O construtor do modelo.</param>
  /// <param name="context">O contexto que está montando o modelo (<c>this</c>).</param>
  /// <param name="configure">A ação que define as opções das convenções.</param>
  /// <returns>O construtor do modelo, com as convenções aplicadas.</returns>
  /// <exception cref="ArgumentNullException">Quando o construtor do modelo, o contexto ou a ação é nulo.</exception>
  /// <exception cref="InternalServerErrorException">
  /// Nos mesmos casos da outra sobrecarga e, com <see cref="EntityConventionOptions.TenantForeignKeys"/> ligado,
  /// quando uma chave estrangeira para uma entidade com tenant não pode incluir o tenant.
  /// </exception>
  public static ModelBuilder ApplyTooarkConventions<TContext>(
    this ModelBuilder modelBuilder,
    TContext context,
    Action<EntityConventionOptions> configure
  )
    where TContext : DbContext, ITenantDbContext
  {
    ArgumentNullException.ThrowIfNull(modelBuilder);
    ArgumentNullException.ThrowIfNull(context);
    ArgumentNullException.ThrowIfNull(configure);

    var options = new EntityConventionOptions();

    configure(options);

    return Apply(modelBuilder, CurrentTenant(context), options);
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Monta a expressão que lê o tenant corrente do contexto, a cada consulta.
  /// </summary>
  /// <typeparam name="TContext">O tipo do contexto.</typeparam>
  /// <param name="context">O contexto que está montando o modelo.</param>
  /// <returns>A expressão do tenant corrente, com o tenant vazio tratado como ausente.</returns>
  private static Expression CurrentTenant<TContext>(TContext context) where TContext : DbContext, ITenantDbContext =>
    // A constante tem o tipo do contexto: é por esse tipo que o Entity Framework Core a reconhece e a troca, em cada
    // consulta, pela instância que está consultando. O tenant vazio vira nulo na mesma expressão, que é avaliada como
    // um único parâmetro.
    Expression.Call(
      NormalizeTenantMethod,
      Expression.Property(Expression.Constant(context, typeof(TContext)), CurrentTenantIdProperty)
    );

  /// <summary>
  /// Percorre as entidades do modelo e aplica as convenções.
  /// </summary>
  /// <param name="modelBuilder">O construtor do modelo.</param>
  /// <param name="currentTenant">A expressão que lê o tenant corrente do contexto, ou nulo sem contexto.</param>
  /// <param name="options">As opções das convenções, ou nulo nas sobrecargas sem opções.</param>
  /// <returns>O construtor do modelo, com as convenções aplicadas.</returns>
  private static ModelBuilder Apply(ModelBuilder modelBuilder, Expression? currentTenant, EntityConventionOptions? options)
  {
    // Os filtros pertencem à raiz da hierarquia, que é visitada uma vez para cada tipo derivado
    var filteredRoots = new HashSet<IMutableEntityType>();
    var tenantRoots = new Dictionary<IMutableEntityType, IMutableIndex?>();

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

    // As chaves estrangeiras são convertidas depois do laço, quando o TenantId de toda entidade com tenant já foi
    // conferido
    if (options?.TenantForeignKeys == true)
    {
      ApplyTenantForeignKeys(modelBuilder.Model, tenantRoots);
    }

    return modelBuilder;
  }

  /// <summary>
  /// Verifica se o tipo suporta exclusão lógica.
  /// </summary>
  /// <param name="type">O tipo CLR da entidade.</param>
  /// <returns><c>true</c> quando o tipo implementa <see cref="ISoftDeletable"/>.</returns>
  private static bool IsSoftDeletable(Type type) => typeof(ISoftDeletable).IsAssignableFrom(type);

  /// <summary>
  /// Encontra o campo de exclusão lógica da entidade, quando ele está mapeado como as convenções e o interceptor o leem.
  /// </summary>
  /// <remarks>
  /// O campo precisa estar mapeado, fora da sombra e como <see cref="bool"/>, a mesma regra do <c>TenantId</c>. Uma
  /// implementação explícita de <see cref="ISoftDeletable"/>, um <c>[NotMapped]</c>, um <c>Ignore</c> ou uma
  /// propriedade só com getter calculado deixam a entidade sem o campo.
  /// </remarks>
  /// <param name="entityType">A entidade.</param>
  /// <returns>O campo mapeado, ou <c>null</c> quando a entidade não o tem.</returns>
  internal static IReadOnlyProperty? FindSoftDeleteProperty(IReadOnlyEntityType entityType) =>
    entityType.FindProperty(DeletedProperty) is { } deleted && !deleted.IsShadowProperty() && deleted.ClrType == typeof(bool)
      ? deleted
      : null;

  /// <summary>
  /// Verifica se o tipo tem versão.
  /// </summary>
  /// <param name="type">O tipo CLR da entidade.</param>
  /// <returns><c>true</c> quando o tipo implementa <see cref="IVersioned"/>.</returns>
  private static bool IsVersioned(Type type) => typeof(IVersioned).IsAssignableFrom(type);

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
  /// <param name="tenantRoots">
  /// As raízes que já receberam o filtro, com o índice no <c>TenantId</c> criado pela convenção, quando houve.
  /// </param>
  /// <param name="currentTenant">A expressão que lê o tenant corrente do contexto, ou nulo sem contexto.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando a raiz não tem tenant, quando não há contexto, quando o <c>TenantId</c> não está mapeado como
  /// <see cref="Guid"/>, ou quando a raiz tem um filtro sem nome.
  /// </exception>
  private static void ApplyTenantFilter(
    IMutableEntityType entityType,
    Dictionary<IMutableEntityType, IMutableIndex?> tenantRoots,
    Expression? currentTenant
  )
  {
    var root = entityType.GetRootType();

    // O filtro só pode ficar na raiz. Uma raiz sem tenant deixaria as linhas do tipo derivado visíveis a todos os
    // tenants, então a montagem falha.
    if (!IsTenant(root.ClrType))
    {
      throw new InternalServerErrorException(
        $"Entities.Conventions.TenantRootNotSupported;{entityType.DisplayName()};{root.DisplayName()}");
    }

    if (!tenantRoots.TryAdd(root, null))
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

    // Toda consulta filtra pelo tenant, e um índice da aplicação que comece por ele já atende o filtro. O índice
    // criado aqui é guardado para sair do modelo se uma chave alternativa passar a começar pelo tenant.
    if (!root.GetIndexes().Any(index => index.Properties[0] == tenantId))
    {
      tenantRoots[root] = root.AddIndex(tenantId);
    }
  }

  /// <summary>
  /// Inclui o tenant nas chaves estrangeiras entre entidades com tenant.
  /// </summary>
  /// <remarks>
  /// Chamado só com <see cref="EntityConventionOptions.TenantForeignKeys"/> ligado, depois de o filtro de tenant
  /// conferir o <c>TenantId</c> de cada entidade com tenant. As relações de posse (tipos owned) e as que apontam para
  /// uma entidade sem tenant ficam como estão; a dependente sem chave não grava, e também fica como está.
  /// </remarks>
  /// <param name="model">O modelo em montagem.</param>
  /// <param name="tenantRoots">As raízes com tenant e o índice no <c>TenantId</c> criado pela convenção.</param>
  /// <exception cref="InternalServerErrorException">Quando uma chave estrangeira não pode incluir o tenant.</exception>
  private static void ApplyTenantForeignKeys(IMutableModel model, Dictionary<IMutableEntityType, IMutableIndex?> tenantRoots)
  {
    // A lista é copiada porque converter uma chave altera o modelo
    foreach (var dependent in model.GetEntityTypes().ToList())
    {
      foreach (var foreignKey in dependent.GetDeclaredForeignKeys().ToList())
      {
        if (foreignKey.IsOwnership || !IsTenant(foreignKey.PrincipalEntityType.ClrType) || dependent.FindPrimaryKey() is null)
        {
          continue;
        }

        // Sem o tenant na dependente não há com o que compor a chave, e a referência ficaria sem a garantia que a
        // aplicação ligou: inclui a junção implícita de uma relação muitos-para-muitos e o tipo owned
        if (!IsTenant(dependent.ClrType))
        {
          throw new InternalServerErrorException(
            $"Entities.Conventions.TenantForeignKeyWithoutTenant;{dependent.DisplayName()};{foreignKey.PrincipalEntityType.DisplayName()}");
        }

        ConvertTenantForeignKey(dependent, foreignKey);
      }
    }

    // A chave alternativa do principal e o índice da chave estrangeira da dependente passam a começar pelo tenant e já
    // atendem o filtro: o índice criado pela convenção ficaria duplicado
    foreach (var (root, index) in tenantRoots)
    {
      if (index is null)
      {
        continue;
      }

      var tenantId = index.Properties[0];

      if (root.GetKeys().Any(key => key.Properties[0] == tenantId) ||
        root.GetIndexes().Any(other => other != index && other.Properties[0] == tenantId))
      {
        root.RemoveIndex(index);
      }
    }
  }

  /// <summary>
  /// Troca as propriedades de uma chave estrangeira entre entidades com tenant pelas mesmas, precedidas do tenant.
  /// </summary>
  /// <remarks>
  /// A chave estrangeira mantém as navegações, a obrigatoriedade e o comportamento de exclusão; só as propriedades e a
  /// chave do principal mudam. O principal ganha a chave alternativa <c>(TenantId, ...)</c> com as propriedades da
  /// chave que era referenciada, quando ainda não a tem.
  /// </remarks>
  /// <param name="dependent">A entidade que declara a chave estrangeira.</param>
  /// <param name="foreignKey">A chave estrangeira para uma entidade com tenant.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando a chave já usa o tenant em outra posição ou quando a exclusão anularia o tenant no banco.
  /// </exception>
  private static void ConvertTenantForeignKey(IMutableEntityType dependent, IMutableForeignKey foreignKey)
  {
    var principalKey = foreignKey.PrincipalKey;
    var principalRoot = principalKey.DeclaringEntityType;
    var dependentTenant = dependent.FindProperty(TenantProperty)!;
    var principalTenant = principalRoot.FindProperty(TenantProperty)!;
    var relation = $"{dependent.DisplayName()};{foreignKey.PrincipalEntityType.DisplayName()}";

    var position = IndexOf(foreignKey.Properties, dependentTenant);

    // A chave composta pela aplicação, com o tenant dos dois lados na mesma posição, já tem a garantia
    if (position >= 0 && principalKey.Properties[position] == principalTenant)
    {
      return;
    }

    // O tenant de um só lado, ou em posições diferentes, não liga o tenant da dependente ao do principal
    if (position >= 0 || IndexOf(principalKey.Properties, principalTenant) >= 0)
    {
      throw new InternalServerErrorException($"Entities.Conventions.TenantForeignKeyNotSupported;{relation}");
    }

    // O banco anula todas as colunas da chave estrangeira, inclusive o tenant, que não aceita nulo
    if (foreignKey.DeleteBehavior == DeleteBehavior.SetNull)
    {
      throw new InternalServerErrorException($"Entities.Conventions.TenantForeignKeySetNull;{relation}");
    }

    var keyProperties = new List<IMutableProperty>(principalKey.Properties.Count + 1) { principalTenant };
    keyProperties.AddRange(principalKey.Properties);

    var foreignKeyProperties = new List<IMutableProperty>(foreignKey.Properties.Count + 1) { dependentTenant };
    foreignKeyProperties.AddRange(foreignKey.Properties);

    var key = principalRoot.FindKey(keyProperties) ?? principalRoot.AddKey(keyProperties);

    foreignKey.SetProperties(foreignKeyProperties, key);
  }

  /// <summary>
  /// Devolve a posição de uma propriedade em uma lista de propriedades de chave.
  /// </summary>
  /// <param name="properties">As propriedades da chave.</param>
  /// <param name="property">A propriedade procurada.</param>
  /// <returns>A posição da propriedade, ou -1 quando ela não está na lista.</returns>
  private static int IndexOf(IReadOnlyList<IMutableProperty> properties, IMutableProperty property)
  {
    for (var i = 0; i < properties.Count; i++)
    {
      if (properties[i] == property)
      {
        return i;
      }
    }

    return -1;
  }

  /// <summary>
  /// Aplica o filtro de excluídos na raiz da hierarquia da entidade.
  /// </summary>
  /// <param name="entityType">A entidade com exclusão lógica.</param>
  /// <param name="filteredRoots">As raízes que já receberam o filtro.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando a raiz da hierarquia não suporta exclusão lógica, ou quando o campo <c>Deleted</c> da raiz não está mapeado
  /// como <see cref="bool"/>, fora da sombra.
  /// </exception>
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

    // A raiz já filtrada cobre os tipos derivados
    if (!filteredRoots.Add(root))
    {
      return;
    }

    // O filtro e o interceptor leem o campo da entidade. Sem ele mapeado, as consultas devolveriam as linhas excluídas
    // e o Remove() apagaria a linha de verdade, sem aviso
    if (FindSoftDeleteProperty(root) is not { } deleted)
    {
      throw new InternalServerErrorException($"Entities.Conventions.SoftDeletePropertyNotMapped;{root.DisplayName()}");
    }

    // A propriedade fora da sombra tem o membro CLR: a propriedade da entidade ou, no mapeamento só pelo campo, o campo
    var parameter = Expression.Parameter(root.ClrType, "entity");
    var notDeleted = Expression.Not(
      Expression.MakeMemberAccess(parameter, deleted.PropertyInfo ?? (MemberInfo)deleted.FieldInfo!));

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

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Interfaces;
using Tooark.Entities.EntityFrameworkCore.Options;
using Tooark.Entities.Interfaces;
using Tooark.Exceptions;
using Tooark.ValueObjects;

namespace Tooark.Entities.EntityFrameworkCore.Interceptors;

/// <summary>
/// Interceptor que preenche os campos de auditoria e o tenant, recusa a gravação em outro tenant e converte a remoção
/// em exclusão lógica ao salvar.
/// </summary>
/// <remarks>
/// <para>
/// O interceptor não guarda estado entre gravações: o usuário e o tenant são resolvidos a cada <c>SaveChanges</c>, no
/// provedor de serviços em que o interceptor foi criado. Por isso a mesma instância pode atender todos os
/// contextos de um pool.
/// A decisão de carimbar parte do rastreamento de alterações: a entidade que a aplicação já carimbou nesta
/// unidade de trabalho não é carimbada de novo, o que evita o incremento duplo da versão.
/// </para>
/// <para>
/// Nas entidades que implementam <see cref="ITenantEntity"/>, as regras de tenant valem sempre, independentes das
/// <see cref="EntityAuditOptions"/>, e são conferidas antes de qualquer outra alteração da gravação:
/// </para>
/// <list type="bullet">
/// <item><description>
/// a entidade adicionada com <c>TenantId</c> vazio recebe o tenant corrente; sem tenant corrente, a gravação falha
/// com <c>Entities.Tenant.NotResolved</c>;
/// </description></item>
/// <item><description>
/// com tenant corrente, a entidade de outro tenant (o informado na inclusão, ou o valor lido do banco na alteração e
/// na remoção) falha com <c>Entities.Tenant.Mismatch</c>;
/// </description></item>
/// <item><description>
/// a troca do <c>TenantId</c> de uma linha existente falha sempre, com <c>Entities.Tenant.Changed</c>;
/// </description></item>
/// <item><description>
/// sem tenant corrente (jobs em segundo plano, código administrativo), o <c>TenantId</c> informado pela aplicação é
/// aceito.
/// </description></item>
/// </list>
/// <para>
/// O tenant corrente é o <see cref="ITenantDbContext.CurrentTenantId"/> quando o contexto implementa a interface, o
/// mesmo que o filtro de consulta lê; nos demais contextos, o <see cref="ITenantProvider"/> do provedor de serviços.
/// </para>
/// </remarks>
/// <param name="serviceProvider">O provedor de serviços de onde o usuário atual e o tenant são resolvidos a cada gravação.</param>
/// <param name="options">As opções da auditoria e da exclusão lógica.</param>
public sealed class TooarkEntityInterceptor(IServiceProvider serviceProvider, IOptions<EntityAuditOptions> options) : SaveChangesInterceptor
{
  #region Private Fields

  /// <summary>
  /// Nome da propriedade que marca a exclusão lógica.
  /// </summary>
  private const string DeletedProperty = nameof(ISoftDeletable.Deleted);

  /// <summary>
  /// Nome da propriedade com o tenant da entidade.
  /// </summary>
  private const string TenantProperty = nameof(ITenantEntity.TenantId);

  /// <summary>
  /// Propriedades que o <c>SetUpdatedBy</c> altera, usadas para reconhecer a entidade já carimbada.
  /// </summary>
  private static readonly string[] StampProperties =
  [
    nameof(DetailedEntity.UpdatedAt),
    nameof(DetailedEntity.UpdatedById),
    nameof(IVersioned.Version)
  ];

  #endregion

  #region Methods

  /// <summary>
  /// Aplica o tenant, a auditoria e a exclusão lógica antes da gravação síncrona.
  /// </summary>
  /// <param name="eventData">Os dados do evento, com o contexto que está sendo salvo.</param>
  /// <param name="result">O resultado da interceptação recebido dos interceptores anteriores.</param>
  /// <returns>O resultado da interceptação, sem alteração.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando a gravação precisa de um autor e não há usuário atual nem usuário de sistema, quando o usuário
  /// atual ou o tenant não pode ser resolvido, quando a gravação viola uma regra de tenant, ou quando uma entidade
  /// removida implementa <see cref="ISoftDeletable"/> sem o <c>Deleted</c> mapeado, com a exclusão lógica ligada.
  /// </exception>
  public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
  {
    Apply(eventData.Context);

    return base.SavingChanges(eventData, result);
  }

  /// <summary>
  /// Aplica o tenant, a auditoria e a exclusão lógica antes da gravação assíncrona.
  /// </summary>
  /// <param name="eventData">Os dados do evento, com o contexto que está sendo salvo.</param>
  /// <param name="result">O resultado da interceptação recebido dos interceptores anteriores.</param>
  /// <param name="cancellationToken">O token de cancelamento.</param>
  /// <returns>O resultado da interceptação, sem alteração.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando a gravação precisa de um autor e não há usuário atual nem usuário de sistema, quando o usuário
  /// atual ou o tenant não pode ser resolvido, quando a gravação viola uma regra de tenant, ou quando uma entidade
  /// removida implementa <see cref="ISoftDeletable"/> sem o <c>Deleted</c> mapeado, com a exclusão lógica ligada.
  /// </exception>
  public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
    DbContextEventData eventData,
    InterceptionResult<int> result,
    CancellationToken cancellationToken = default
  )
  {
    Apply(eventData.Context);

    return base.SavingChangesAsync(eventData, result, cancellationToken);
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Percorre as entradas rastreadas e aplica o tenant, a exclusão lógica e os carimbos de auditoria.
  /// </summary>
  /// <param name="context">O contexto que está sendo salvo.</param>
  private void Apply(DbContext? context)
  {
    // Sem contexto não há o que fazer
    if (context is null)
    {
      return;
    }

    var settings = options.Value;

    // Lida antes da cascata e da detecção de alterações, que marcam para remoção também o que a aplicação não removeu
    var removed = settings.SoftDelete ? ReadRemoved(context.ChangeTracker) : [];

    // O SaveChanges aplica a cascata logo depois do interceptor, qualquer que seja o momento configurado no
    // contexto. Antecipá-la mostra ao interceptor os dependentes e os órfãos que seriam removidos, que de
    // outro modo passariam por ele ainda sem marca quando a cascata é adiada.
    if (settings.SoftDelete)
    {
      context.ChangeTracker.CascadeChanges();
    }

    // O interceptor roda antes da detecção de alterações do SaveChanges. Entries() dispara a detecção quando
    // ela é automática, e a lista é materializada porque o laço troca o estado das entradas.
    var tracked = context.ChangeTracker.Entries();
    var entries = tracked
      .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
      .ToList();

    // Toda remoção com exclusão lógica é conferida antes de qualquer alteração, para que a falha não deixe parte das
    // entradas alterada
    if (settings.SoftDelete)
    {
      EnsureSoftDeleteMapped(entries);
    }

    // As regras de tenant não dependem das opções e rodam antes da exclusão lógica, que troca o estado das entradas
    // removidas: a conferência vê o que a aplicação pediu
    ApplyTenant(context, entries);

    // Com os dois recursos desligados não há mais o que fazer, nem usuário a resolver
    if (!settings.StampAudit && !settings.SoftDelete)
    {
      return;
    }

    // A decisão vem antes do laço, que troca o estado dos principais: depois dele não se sabe quem arrastou a linha
    if (settings.SoftDelete)
    {
      KeepDragged(tracked, removed, entries);
    }

    // O usuário é resolvido uma vez por gravação e só quando alguma entrada precisa dele: salvar o que não
    // tem auditoria não exige usuário.
    Guid? resolved = null;
    Guid UserId() => resolved ??= ResolveUserId();

    foreach (var entry in entries)
    {
      // O estado é lido de novo a cada entrada: a conversão de um dono devolve as partes dele ao rastreio
      switch (entry.State)
      {
        case EntityState.Deleted when settings.SoftDelete:
          SoftDelete(entry, UserId);
          break;

        case EntityState.Added when settings.StampAudit:
          StampCreated(entry, UserId);
          break;

        case EntityState.Modified when settings.StampAudit:
          StampUpdated(entry, UserId);
          break;
      }
    }
  }

  /// <summary>
  /// Confere se cada entidade removida que implementa <see cref="ISoftDeletable"/> tem o campo de exclusão mapeado.
  /// </summary>
  /// <remarks>
  /// Sem o campo, a remoção apagaria a linha de verdade, sem aviso. Com as convenções aplicadas, o modelo já recusa a
  /// entidade na montagem; a conferência aqui cobre o contexto que usa o interceptor sem elas. Tipos owned ficam de fora:
  /// seguem o dono, como nas convenções.
  /// </remarks>
  /// <param name="entries">As entradas adicionadas, modificadas e removidas.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando uma entidade removida implementa <see cref="ISoftDeletable"/> e o <c>Deleted</c> dela não está mapeado como
  /// <see cref="bool"/>, fora da sombra.
  /// </exception>
  private static void EnsureSoftDeleteMapped(List<EntityEntry> entries)
  {
    foreach (var entry in entries)
    {
      if (entry.State == EntityState.Deleted
        && entry.Entity is ISoftDeletable
        && !entry.Metadata.IsOwned()
        && ModelBuilderExtensions.FindSoftDeleteProperty(entry.Metadata) is null)
      {
        throw new InternalServerErrorException($"Entities.SoftDelete.PropertyNotMapped;{entry.Metadata.DisplayName()}");
      }
    }
  }

  /// <summary>
  /// Confere as regras de tenant das entradas e carimba o tenant das entidades adicionadas sem um.
  /// </summary>
  /// <remarks>
  /// Todas as entradas são conferidas antes de qualquer carimbo, para que uma falha não deixe parte das entidades
  /// alterada. O tenant é resolvido uma vez por gravação e só quando há entidade com tenant: salvar o que não tem
  /// tenant não exige tenant.
  /// </remarks>
  /// <param name="context">O contexto que está sendo salvo.</param>
  /// <param name="entries">As entradas adicionadas, modificadas e removidas.</param>
  /// <exception cref="InternalServerErrorException">
  /// Quando o tenant não pode ser resolvido, ou quando uma entrada viola uma regra de tenant.
  /// </exception>
  private void ApplyTenant(DbContext context, List<EntityEntry> entries)
  {
    var resolved = false;
    Guid? current = null;

    Guid? CurrentTenant()
    {
      if (!resolved)
      {
        current = ResolveTenantId(context);
        resolved = true;
      }

      return current;
    }

    var pending = new List<PropertyEntry>();

    foreach (var entry in entries)
    {
      // Só as entidades com o tenant mapeado como Guid têm o que conferir; as convenções recusam as demais no modelo
      if (entry.Entity is not ITenantEntity || entry.Metadata.FindProperty(TenantProperty) is not { } metadata || metadata.ClrType != typeof(Guid))
      {
        continue;
      }

      var property = entry.Property(TenantProperty);

      if (entry.State == EntityState.Added)
      {
        var informed = (Guid)property.CurrentValue!;

        if (informed == Guid.Empty)
        {
          // A linha sem tenant não pertenceria a ninguém e ficaria invisível para todos os tenants
          if (CurrentTenant() is null)
          {
            throw new InternalServerErrorException($"Entities.Tenant.NotResolved;{entry.Metadata.DisplayName()}");
          }

          pending.Add(property);
        }
        else if (CurrentTenant() is { } tenant && informed != tenant)
        {
          throw new InternalServerErrorException($"Entities.Tenant.Mismatch;{entry.Metadata.DisplayName()}");
        }

        continue;
      }

      // Na alteração e na remoção, o dono da linha é o valor original, lido do banco
      var owner = (Guid)property.OriginalValue!;

      // Trocar o dono moveria a linha para outro tenant, com ou sem tenant corrente
      if ((Guid)property.CurrentValue! != owner)
      {
        throw new InternalServerErrorException($"Entities.Tenant.Changed;{entry.Metadata.DisplayName()}");
      }

      if (CurrentTenant() is { } currentTenant && owner != currentTenant)
      {
        throw new InternalServerErrorException($"Entities.Tenant.Mismatch;{entry.Metadata.DisplayName()}");
      }
    }

    // A linha inserida recebe os valores atuais da entidade, sem depender de nova detecção
    foreach (var property in pending)
    {
      property.CurrentValue = current!.Value;
    }
  }

  /// <summary>
  /// Resolve o tenant corrente da gravação.
  /// </summary>
  /// <param name="context">O contexto que está sendo salvo.</param>
  /// <returns>O tenant corrente, ou <c>null</c> quando não há tenant.</returns>
  /// <exception cref="InternalServerErrorException">Quando o <see cref="ITenantProvider"/> não pode ser resolvido.</exception>
  private Guid? ResolveTenantId(DbContext context)
  {
    // O contexto que informa o tenant ao filtro é a mesma fonte das gravações: consultas e gravações veem o mesmo
    // tenant, também num contexto de pool que recebe o tenant por outro caminho
    if (context is ITenantDbContext tenantContext)
    {
      return Normalize(tenantContext.CurrentTenantId);
    }

    ITenantProvider? provider;

    try
    {
      // O registro é opcional: sem ele não há tenant corrente, como em um worker
      provider = serviceProvider.GetService<ITenantProvider>();
    }
    catch (InvalidOperationException exception)
    {
      // O caso comum é o tenant com escopo pedido ao provedor raiz, que é o que o AddDbContextPool e as opções
      // singleton entregam ao interceptor. A exceção original segue como causa.
      throw new InternalServerErrorException("Entities.Tenant.ProviderNotResolved", exception);
    }

    return Normalize(provider?.TenantId);
  }

  /// <summary>
  /// Lê as entidades já marcadas para remoção, sem disparar a detecção de alterações.
  /// </summary>
  /// <param name="tracker">O rastreio do contexto.</param>
  /// <returns>As entidades marcadas para remoção até aqui.</returns>
  private static HashSet<object> ReadRemoved(ChangeTracker tracker)
  {
    var automatic = tracker.AutoDetectChangesEnabled;
    tracker.AutoDetectChangesEnabled = false;

    try
    {
      return tracker.Entries()
        .Where(entry => entry.State == EntityState.Deleted)
        .Select(entry => entry.Entity)
        .ToHashSet(ReferenceEqualityComparer.Instance);
    }
    finally
    {
      tracker.AutoDetectChangesEnabled = automatic;
    }
  }

  /// <summary>
  /// Devolve ao rastreio a linha já excluída que o Entity Framework marcou para remoção sem a aplicação pedir.
  /// </summary>
  /// <remarks>
  /// O <c>Remove()</c> de uma linha já excluída é o expurgo dela, mas a entrada também chega marcada para remoção pela
  /// cascata do principal e por ter saído da coleção dele. Nesses dois casos o principal continua no banco, e apagar a
  /// linha perderia o registro dela e, pela cascata do banco, os dependentes que ninguém carregou.
  /// </remarks>
  /// <param name="tracked">Todas as entradas do contexto.</param>
  /// <param name="removed">As entidades que já estavam marcadas para remoção antes da detecção de alterações.</param>
  /// <param name="entries">As entradas adicionadas, modificadas e removidas.</param>
  private static void KeepDragged(IEnumerable<EntityEntry> tracked, HashSet<object> removed, List<EntityEntry> entries)
  {
    var excluded = entries.FindAll(entry => entry.State == EntityState.Deleted && IsSoftDeletable(entry) && IsAlreadyDeleted(entry));

    // É o caso de quase toda gravação, e o que vem abaixo percorre tudo o que está rastreado
    if (excluded.Count == 0)
    {
      return;
    }

    var finder = new DraggedEntryFinder(tracked, removed, IsSoftDeletable, IsAlreadyDeleted);

    // A lista é montada inteira antes da primeira troca de estado, que mudaria a resposta das entradas seguintes
    foreach (var entry in excluded.FindAll(finder.IsDragged))
    {
      entry.State = EntityState.Unchanged;

      RestoreOwned(entry);

      // Recupera as alterações que a aplicação fez na entidade antes da remoção
      entry.DetectChanges();
    }
  }

  /// <summary>
  /// Verifica se a entidade tem o campo de exclusão mapeado e, por isso, pode ser excluída logicamente.
  /// </summary>
  /// <param name="entry">A entrada da entidade.</param>
  /// <returns><c>true</c> quando a remoção da entidade é convertida em exclusão lógica.</returns>
  private static bool IsSoftDeletable(EntityEntry entry) =>
    entry.Entity is ISoftDeletable && entry.Metadata.FindProperty(DeletedProperty) is not null;

  /// <summary>
  /// Verifica se a linha já está excluída logicamente no banco.
  /// </summary>
  /// <param name="entry">A entrada de uma entidade com o campo de exclusão mapeado.</param>
  /// <returns><c>true</c> quando o valor lido do banco marca a linha como excluída.</returns>
  private static bool IsAlreadyDeleted(EntityEntry entry) => entry.Property(DeletedProperty).OriginalValue is true;

  /// <summary>
  /// Converte a remoção em exclusão lógica quando a entidade a suporta.
  /// </summary>
  /// <remarks>
  /// As duas classes base do Tooark são marcadas pelo <c>SetDeleted</c> delas, com o autor. A entidade da aplicação
  /// que implementa <see cref="ISoftDeletable"/> por conta própria não tem esse método, e recebe só
  /// <c>Deleted = true</c>, sem autor.
  /// </remarks>
  /// <param name="entry">A entrada marcada para remoção.</param>
  /// <param name="userId">A função que resolve o autor.</param>
  private static void SoftDelete(EntityEntry entry, Func<Guid> userId)
  {
    // Só as entidades com o campo de exclusão mapeado podem ser excluídas logicamente. A entidade sem ele já foi recusada
    // pelo EnsureSoftDeleteMapped; o tipo owned sem o campo segue o dono e é removido junto
    if (!IsSoftDeletable(entry))
    {
      return;
    }

    // A linha que já está excluída no banco é removida de verdade; a que foi só arrastada pelo principal já voltou ao
    // rastreio no KeepDragged. O valor original é o que decide: a entidade que a aplicação marcou com SetDeleted nesta
    // unidade de trabalho ainda não foi gravada como excluída, e removê-la aqui apagaria a linha.
    if (IsAlreadyDeleted(entry))
    {
      return;
    }

    // Resolve o autor antes de mexer no rastreio, para que a falha não deixe a entrada pela metade. Cada classe base
    // recebe o autor em um objeto de valor diferente, e as duas ignoram a chamada quando a entidade já está marcada,
    // então a versão sobe uma única vez.
    Action? markDeleted = null;

    switch (entry.Entity)
    {
      case SoftDeletableEntity softDeletable:
        var updatedBy = new UpdatedBy(userId());
        markDeleted = () => softDeletable.SetDeleted(updatedBy);
        break;

      case AuditableEntity auditable:
        var deletedBy = new DeletedBy(userId());
        markDeleted = () => auditable.SetDeleted(deletedBy);
        break;
    }

    // Voltar para Unchanged, e não para Modified, mantém o UPDATE restrito ao que mudou de fato: a detecção
    // logo abaixo compara os valores atuais com os originais, que a remoção não descartou.
    entry.State = EntityState.Unchanged;

    // O Remove() do dono também marcou as partes dele (owned types) para remoção
    RestoreOwned(entry);

    if (markDeleted is null)
    {
      entry.Property(DeletedProperty).CurrentValue = true;

      return;
    }

    markDeleted();

    // Os métodos da entidade alteram as propriedades depois da detecção já ter rodado
    entry.DetectChanges();
  }

  /// <summary>
  /// Devolve ao rastreio as partes (owned types) que o Entity Framework marcou para remoção junto com o dono.
  /// </summary>
  /// <remarks>
  /// Sem isso, a exclusão lógica do dono gravaria nulo nas colunas das partes que dividem a tabela com ele,
  /// ou apagaria as linhas das partes que têm tabela própria.
  /// </remarks>
  /// <param name="owner">A entrada do dono que voltou ao rastreio.</param>
  private static void RestoreOwned(EntityEntry owner)
  {
    foreach (var navigation in owner.Navigations)
    {
      // Só interessam as navegações do dono para as partes dele
      if (navigation.Metadata is not INavigation { IsOnDependent: false, ForeignKey.IsOwnership: true })
      {
        continue;
      }

      switch (navigation)
      {
        case ReferenceEntry { TargetEntry: { } target }:
          RestoreOwnedEntry(target);
          break;

        case CollectionEntry { CurrentValue: { } items } collection:
          foreach (var item in items)
          {
            if (collection.FindEntry(item) is { } target)
            {
              RestoreOwnedEntry(target);
            }
          }

          break;
      }
    }
  }

  /// <summary>
  /// Devolve uma parte ao rastreio, junto com as partes aninhadas nela.
  /// </summary>
  /// <param name="owned">A entrada da parte.</param>
  private static void RestoreOwnedEntry(EntityEntry owned)
  {
    // A parte que não foi marcada para remoção não precisa de ajuste
    if (owned.State != EntityState.Deleted)
    {
      return;
    }

    owned.State = EntityState.Unchanged;

    RestoreOwned(owned);

    // Recupera as alterações que a aplicação fez na parte antes de remover o dono
    owned.DetectChanges();
  }

  /// <summary>
  /// Registra o autor da criação quando a aplicação ainda não o informou.
  /// </summary>
  /// <param name="entry">A entrada adicionada.</param>
  /// <param name="userId">A função que resolve o autor.</param>
  private static void StampCreated(EntityEntry entry, Func<Guid> userId)
  {
    // O SetCreatedBy lança quando a criação já foi registrada, então só é chamado com o autor ainda vazio.
    // A linha inserida recebe os valores atuais da entidade, sem depender de nova detecção.
    if (entry.Entity is InitialEntity { CreatedById: var createdById } initial && createdById == Guid.Empty)
    {
      initial.SetCreatedBy(new CreatedBy(userId()));
    }
  }

  /// <summary>
  /// Registra o autor da atualização quando a aplicação ainda não o fez nesta unidade de trabalho.
  /// </summary>
  /// <param name="entry">A entrada modificada.</param>
  /// <param name="userId">A função que resolve o autor.</param>
  private static void StampUpdated(EntityEntry entry, Func<Guid> userId)
  {
    // O SetUpdatedBy das entidades versionadas incrementa a versão: carimbar o que a aplicação já carimbou
    // contaria a mesma alteração duas vezes.
    if (entry.Entity is not DetailedEntity detailed || IsAlreadyStamped(entry))
    {
      return;
    }

    detailed.SetUpdatedBy(new UpdatedBy(userId()));

    // Os métodos da entidade alteram as propriedades depois da detecção já ter rodado
    entry.DetectChanges();
  }

  /// <summary>
  /// Verifica se a entidade já recebeu o carimbo de atualização desde que foi carregada ou salva.
  /// </summary>
  /// <remarks>
  /// A comparação é entre o valor atual e o original, e não pelo indicador de propriedade modificada: o
  /// <c>Update()</c> de uma entidade desconectada marca todas as propriedades como modificadas sem que a
  /// aplicação tenha carimbado nada.
  /// </remarks>
  /// <param name="entry">A entrada modificada.</param>
  /// <returns><c>true</c> quando algum campo do carimbo difere do valor original.</returns>
  private static bool IsAlreadyStamped(EntityEntry entry)
  {
    foreach (var name in StampProperties)
    {
      // A versão só existe em parte das entidades, e a aplicação pode ter tirado um campo do modelo
      if (entry.Metadata.FindProperty(name) is null)
      {
        continue;
      }

      var property = entry.Property(name);

      if (!Equals(property.CurrentValue, property.OriginalValue))
      {
        return true;
      }
    }

    return false;
  }

  /// <summary>
  /// Resolve o identificador do autor da gravação.
  /// </summary>
  /// <returns>O identificador do usuário atual ou, na falta dele, o do usuário de sistema.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando o usuário atual não pode ser resolvido, ou quando não há usuário atual nem usuário de sistema.
  /// </exception>
  private Guid ResolveUserId()
  {
    ICurrentUser? currentUser;

    try
    {
      // O registro é opcional: um worker pode trabalhar só com o usuário de sistema
      currentUser = serviceProvider.GetService<ICurrentUser>();
    }
    catch (InvalidOperationException exception)
    {
      // O caso comum é o usuário com escopo pedido ao provedor raiz, que é o que o AddDbContextPool e as
      // opções singleton entregam ao interceptor. A exceção original segue como causa.
      throw new InternalServerErrorException("Entities.Audit.CurrentUserNotResolved", exception);
    }

    var id = Normalize(currentUser?.Id) ?? Normalize(options.Value.SystemUserId);

    // Gravar a linha com autor vazio em silêncio é pior do que falhar
    return id ?? throw new InternalServerErrorException("Entities.Audit.CurrentUserRequired");
  }

  /// <summary>
  /// Trata o identificador vazio como ausente.
  /// </summary>
  /// <param name="id">O identificador informado.</param>
  /// <returns>O identificador, ou <c>null</c> quando ele é nulo ou vazio.</returns>
  private static Guid? Normalize(Guid? id) => id == Guid.Empty ? null : id;

  #endregion
}

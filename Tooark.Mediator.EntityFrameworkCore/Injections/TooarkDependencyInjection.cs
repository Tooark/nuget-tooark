using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Exceptions;
using Tooark.Mediator.Behaviors;
using Tooark.Mediator.EntityFrameworkCore.Behaviors;
using Tooark.Mediator.EntityFrameworkCore.Enums;
using Tooark.Mediator.EntityFrameworkCore.Interfaces;
using Tooark.Mediator.EntityFrameworkCore.Internal;
using Tooark.Mediator.Injections;

namespace Tooark.Mediator.EntityFrameworkCore.Injections;

/// <summary>
/// Classe para adicionar a unidade de trabalho do Entity Framework Core ao pipeline do Mediator.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona a unidade de trabalho ao pipeline de requisições do Mediator.
  /// </summary>
  /// <remarks>
  /// O behavior é registrado na posição em que este método é chamado, e os behaviors executam na ordem
  /// de registro. Registre a validação antes da unidade de trabalho: não faz sentido preparar a
  /// persistência para em seguida rejeitar a requisição.
  /// Aplica-se apenas a comandos; consultas não passam pela persistência.
  /// <para>
  /// A unidade de trabalho atende um contexto e uma estratégia: repetir a chamada com os mesmos argumentos não muda
  /// nada, e outro contexto (<c>UnitOfWork.ContextConflict</c>) ou a outra estratégia (<c>UnitOfWork.StrategyConflict</c>)
  /// falham no registro. Um <see cref="IUnitOfWork"/> próprio, registrado antes, continua prevalecendo.
  /// </para>
  /// </remarks>
  /// <typeparam name="TContext">O tipo do contexto do Entity Framework Core.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="strategy">A estratégia de persistência. Padrão <see cref="EUnitOfWorkStrategy.SaveChanges"/>.</param>
  /// <returns>A coleção de serviços com a unidade de trabalho adicionada.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Lançada quando a coleção de serviços é nula, a estratégia não é suportada, ou a unidade de trabalho já está
  /// registrada com outro contexto ou com a outra estratégia.
  /// </exception>
  public static IServiceCollection AddTooarkMediatorUnitOfWork<TContext>(
    this IServiceCollection services,
    EUnitOfWorkStrategy strategy = EUnitOfWorkStrategy.SaveChanges
  )
    where TContext : DbContext
  {
    // Verifica se a coleção de serviços é nula
    if (services == null)
    {
      throw new InternalServerErrorException("Mediator.Null.Service");
    }

    // Seleciona o behavior da estratégia, sem substituição silenciosa para valores desconhecidos
    var behaviorType = BehaviorOf(strategy);

    // Confere os registros anteriores antes de registrar qualquer coisa: um segundo contexto seria ignorado pelo
    // TryAdd, e a outra estratégia empilharia os dois behaviors
    EnsureNoConflict(services, typeof(TContext), strategy);

    // Registra a unidade de trabalho fechada sobre o contexto informado, no mesmo escopo do contexto
    services.TryAddScoped<IUnitOfWork, EntityFrameworkUnitOfWork<TContext>>();

    // Registra o controle de aninhamento de comandos do escopo
    services.TryAddScoped<UnitOfWorkScope>();

    // Registra o behavior na posição atual da ordem de execução do pipeline
    return services.AddTooarkMediatorBehavior(behaviorType);
  }

  /// <summary>
  /// O behavior de cada estratégia.
  /// </summary>
  /// <param name="strategy">A estratégia de persistência.</param>
  /// <returns>O tipo genérico aberto do behavior.</returns>
  /// <exception cref="InternalServerErrorException">Lançada quando a estratégia não é suportada.</exception>
  private static Type BehaviorOf(EUnitOfWorkStrategy strategy) => strategy switch
  {
    EUnitOfWorkStrategy.SaveChanges => typeof(UnitOfWorkBehavior<,>),
    EUnitOfWorkStrategy.Transaction => typeof(TransactionBehavior<,>),
    _ => throw new InternalServerErrorException($"UnitOfWork.StrategyNotSupported;{strategy}")
  };

  /// <summary>
  /// Recusa a unidade de trabalho já registrada com outro contexto ou com a outra estratégia.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="context">O contexto pedido agora.</param>
  /// <param name="strategy">A estratégia pedida agora.</param>
  /// <exception cref="InternalServerErrorException">
  /// Lançada com <c>UnitOfWork.ContextConflict;{registrado};{novo}</c> ou
  /// <c>UnitOfWork.StrategyConflict;{registrada};{nova}</c>.
  /// </exception>
  private static void EnsureNoConflict(IServiceCollection services, Type context, EUnitOfWorkStrategy strategy)
  {
    // Só a unidade de trabalho deste pacote entra na conferência: um IUnitOfWork próprio é substituição de propósito
    var registered = services
      .Where(descriptor => descriptor.ServiceType == typeof(IUnitOfWork) && !descriptor.IsKeyedService)
      .Select(descriptor => descriptor.ImplementationType)
      .FirstOrDefault(type => type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(EntityFrameworkUnitOfWork<>));

    if (registered is not null && registered.GetGenericArguments()[0] != context)
    {
      throw new InternalServerErrorException($"UnitOfWork.ContextConflict;{registered.GetGenericArguments()[0].FullName};{context.FullName}");
    }

    var other = strategy == EUnitOfWorkStrategy.SaveChanges ? EUnitOfWorkStrategy.Transaction : EUnitOfWorkStrategy.SaveChanges;
    var otherBehavior = BehaviorOf(other);

    if (services.Any(descriptor => descriptor.ServiceType == typeof(IPipelineBehavior<,>) && !descriptor.IsKeyedService && descriptor.ImplementationType == otherBehavior))
    {
      throw new InternalServerErrorException($"UnitOfWork.StrategyConflict;{other};{strategy}");
    }
  }
}

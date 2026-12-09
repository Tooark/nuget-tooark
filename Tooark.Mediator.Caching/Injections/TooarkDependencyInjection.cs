using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tooark.Caching.Interfaces;
using Tooark.Exceptions;
using Tooark.Mediator.Behaviors;
using Tooark.Mediator.Caching.Internal;
using Tooark.Mediator.Injections;

namespace Tooark.Mediator.Caching.Injections;

/// <summary>
/// Classe para adicionar o cache das consultas e a invalidação depois do commit ao pipeline do Mediator.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Nomes dos behaviors da unidade de trabalho do <c>Tooark.Mediator.EntityFrameworkCore</c>, que precisam ficar
  /// por dentro da invalidação. Conferidos pelo nome, para não levar o Entity Framework Core a este pacote.
  /// </summary>
  private static readonly string[] UnitOfWorkBehaviors =
  [
    "Tooark.Mediator.EntityFrameworkCore.Behaviors.UnitOfWorkBehavior`2",
    "Tooark.Mediator.EntityFrameworkCore.Behaviors.TransactionBehavior`2"
  ];

  /// <summary>
  /// Adiciona ao pipeline do Mediator o cache das consultas (<see cref="ICachedQuery{TResponse}"/>) e a invalidação
  /// pedida pelos comandos (<see cref="ICacheInvalidatingCommand{TResponse}"/>).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Os dois behaviors entram na posição em que este método é chamado, e os behaviors executam na ordem de registro.
  /// Chame depois da validação e da autorização (um acerto do cache não chama as etapas seguintes) e
  /// <b>antes</b> do <c>AddTooarkMediatorUnitOfWork</c>: a invalidação precisa ficar por fora da unidade de trabalho
  /// para rodar depois do commit. Chamado depois dela, este método lança
  /// <c>Mediator.Caching.RegisteredAfterUnitOfWork</c> no registro.
  /// </para>
  /// <para>
  /// Exige o <c>AddTooarkCache</c> antes. Chamar de novo não empilha outro behavior.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <returns>A coleção de serviços com os behaviors adicionados.</returns>
  /// <exception cref="InternalServerErrorException">Quando a coleção é nula, o cache não está registrado ou a unidade de trabalho já foi registrada.</exception>
  public static IServiceCollection AddTooarkMediatorCaching(this IServiceCollection services)
  {
    // Verifica se a coleção de serviços é nula
    if (services == null)
    {
      throw new InternalServerErrorException("Mediator.Null.Service");
    }

    // Uma chamada repetida não muda nada, nem depois da unidade de trabalho: a primeira já foi conferida
    if (services.Any(descriptor => descriptor.ImplementationType == typeof(CachingBehavior<,>)))
    {
      return services;
    }

    // Os behaviors dependem do ICacheService do Tooark.Caching
    if (!services.Any(descriptor => descriptor.ServiceType == typeof(ICacheService)))
    {
      throw new InternalServerErrorException("Cache.NotRegistered;AddTooarkMediatorCaching");
    }

    // Por dentro da unidade de trabalho, a invalidação rodaria antes do commit
    if (services.Any(IsUnitOfWorkBehavior))
    {
      throw new InternalServerErrorException("Mediator.Caching.RegisteredAfterUnitOfWork");
    }

    services.TryAddScoped<CacheCommandScope>();

    services.AddTooarkMediatorBehavior(typeof(CacheInvalidationBehavior<,>));
    services.AddTooarkMediatorBehavior(typeof(CachingBehavior<,>));

    return services;
  }

  /// <summary>
  /// Indica se o registro é um behavior da unidade de trabalho do <c>Tooark.Mediator.EntityFrameworkCore</c>.
  /// </summary>
  /// <param name="descriptor">O registro.</param>
  /// <returns>Verdadeiro para o <c>UnitOfWorkBehavior</c> e o <c>TransactionBehavior</c>.</returns>
  private static bool IsUnitOfWorkBehavior(ServiceDescriptor descriptor) =>
    descriptor.ServiceType == typeof(IPipelineBehavior<,>)
    && descriptor.ImplementationType?.FullName is { } name
    && UnitOfWorkBehaviors.Contains(name, StringComparer.Ordinal);
}

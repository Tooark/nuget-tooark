namespace Tooark.Mediator.Enums;

/// <summary>
/// Enumeração para definir como o mediador executa os handlers de uma notificação no <c>PublishAsync</c>.
/// </summary>
public enum ENotifyStrategy
{
  /// <summary>
  /// Inicia os handlers um depois do outro, sem esperar o anterior terminar, e aguarda todos com <c>Task.WhenAll</c>.
  /// </summary>
  /// <remarks>
  /// Os handlers correm juntos a partir do primeiro <c>await</c> de cada um; um handler sem <c>await</c> roda inteiro
  /// antes de o próximo começar.
  /// </remarks>
  ParallelWhenAll = 0,

  /// <summary>
  /// Inicia cada handler só depois que o anterior termina, na ordem de registro.
  /// </summary>
  Sequential = 1
}

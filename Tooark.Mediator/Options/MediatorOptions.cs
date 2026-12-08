using Tooark.Mediator.Enums;

namespace Tooark.Mediator.Options;

/// <summary>
/// Opções do mediador.
/// </summary>
/// <remarks>
/// Só podem ser definidas por código, pela <c>Action&lt;MediatorOptions&gt;</c> do <c>AddTooarkMediator</c> ou por
/// <c>services.Configure&lt;MediatorOptions&gt;</c>: não há seção de configuração. Várias chamadas se somam, na ordem
/// de registro.
/// </remarks>
public sealed class MediatorOptions
{
  /// <summary>
  /// Como os handlers de uma notificação são executados no <c>PublishAsync</c>. Padrão:
  /// <see cref="ENotifyStrategy.ParallelWhenAll"/>.
  /// </summary>
  /// <remarks>
  /// <list type="bullet">
  ///   <item><description><see cref="ENotifyStrategy.ParallelWhenAll"/>: inicia todos os handlers, um depois do outro, sem esperar o anterior terminar, e aguarda todos com <c>Task.WhenAll</c>. Os handlers correm juntos a partir do primeiro <c>await</c> de cada um; um handler sem <c>await</c> roda inteiro antes de o próximo começar. Se algum falha, os demais continuam, e o chamador recebe, depois que todos terminam, só a exceção do primeiro que falhou na ordem de registro (não na ordem do tempo); as dos demais não chegam a ele.</description></item>
  ///   <item><description><see cref="ENotifyStrategy.Sequential"/>: inicia cada handler só depois que o anterior termina, na ordem de registro. O tempo do <c>PublishAsync</c> é a soma dos tempos dos handlers. Se um handler falha, os seguintes não são executados e a exceção vai para o chamador.</description></item>
  /// </list>
  /// <para>
  /// Os handlers são resolvidos do escopo em que o mediador foi resolvido (o da requisição, numa API) e recebem as
  /// mesmas instâncias scoped. Com
  /// <see cref="ENotifyStrategy.ParallelWhenAll"/>, dois handlers que usam o mesmo <c>DbContext</c> ao mesmo tempo
  /// fazem o EF Core recusar a segunda operação com <c>InvalidOperationException</c>: use
  /// <see cref="ENotifyStrategy.Sequential"/> quando os handlers compartilham um recurso que não aceita uso
  /// simultâneo ou quando a ordem dos efeitos importa. Com a unidade de trabalho do
  /// <c>Tooark.Mediator.EntityFrameworkCore</c>, o comando que um handler despacha enquanto o de outro handler ainda
  /// está em andamento no mesmo escopo é recusado com <c>UnitOfWork.CommandOverlap</c>.
  /// </para>
  /// <para>
  /// Um valor fora de <see cref="ENotifyStrategy"/> falha com <c>Mediator.NotifyStrategyNotSupported;{valor}</c>. Com
  /// o <c>AddTooarkMediator</c>, as opções finais (a <c>Action</c> e qualquer
  /// <c>services.Configure&lt;MediatorOptions&gt;</c> ou <c>PostConfigure</c> da aplicação) são conferidas no início
  /// da aplicação, e o host não sobe; sem host, a falha chega na primeira injeção do mediador. Com o mediador
  /// registrado à mão, sem o <c>AddTooarkMediator</c>, a falha chega na publicação.
  /// </para>
  /// </remarks>
  public ENotifyStrategy NotifyPublishStrategy { get; set; } = ENotifyStrategy.ParallelWhenAll;
}

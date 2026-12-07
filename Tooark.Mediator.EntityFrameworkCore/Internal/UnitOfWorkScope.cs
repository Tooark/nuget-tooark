using Tooark.Exceptions;

namespace Tooark.Mediator.EntityFrameworkCore.Internal;

/// <summary>
/// Controla o aninhamento de comandos dentro de um mesmo escopo de injeção de dependência.
/// </summary>
/// <remarks>
/// <para>
/// Um comando despachado de dentro de outro comando participa da unidade de trabalho já iniciada:
/// sem esse controle, o comando interno persistiria no meio da operação do externo, que persistiria
/// novamente ao final. Registrada por escopo, acompanha o tempo de vida do contexto.
/// </para>
/// <para>
/// O contexto do Entity Framework Core não é seguro para uso concorrente e tem um único conjunto de alterações, então
/// o escopo aceita um comando por vez: o aninhamento é o da cadeia de chamadas, e um comando despachado enquanto outro,
/// que não é quem o despachou, ainda está em andamento é recusado com <c>UnitOfWork.CommandOverlap</c>. Sem a recusa,
/// o primeiro a terminar gravaria as alterações pela metade do outro, e o que o outro alterasse depois não seria
/// gravado.
/// </para>
/// </remarks>
internal sealed class UnitOfWorkScope
{
  #region Private Fields

  /// <summary>
  /// O comando em andamento na cadeia de chamadas atual, neste escopo.
  /// </summary>
  private readonly AsyncLocal<UnitOfWorkCommand?> _current = new();

  /// <summary>
  /// A raiz do escopo: quem despacha os comandos mais externos.
  /// </summary>
  private readonly UnitOfWorkCommand _root = new(null);

  #endregion

  #region Methods

  /// <summary>
  /// Entra em um nível de processamento.
  /// </summary>
  /// <remarks>
  /// Chamado no começo de um método assíncrono: o que ele grava na cadeia de chamadas vale para o que o método
  /// despacha e não chega a quem o chamou.
  /// </remarks>
  /// <param name="request">O tipo do comando.</param>
  /// <returns>O comando em andamento, que diz se ele é o mais externo do escopo.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando outro comando, despachado pelo mesmo ponto, ainda está em andamento no escopo.
  /// </exception>
  public UnitOfWorkCommand Enter(Type request)
  {
    // Um comando já encerrado (o trabalho que ele deixou sem aguardar) não é pai de ninguém: vale a raiz
    var parent = _current.Value is { IsActive: true } current ? current : _root;
    var command = new UnitOfWorkCommand(parent);

    if (!parent.TryStart(command))
    {
      throw new InternalServerErrorException($"UnitOfWork.CommandOverlap;{request.FullName}");
    }

    _current.Value = command;

    return command;
  }

  /// <summary>
  /// Sai do nível de processamento atual.
  /// </summary>
  /// <param name="command">O comando que terminou.</param>
  public void Exit(UnitOfWorkCommand command)
  {
    command.Finish();

    if (ReferenceEquals(_current.Value, command))
    {
      _current.Value = ReferenceEquals(command.Parent, _root) ? null : command.Parent;
    }
  }

  #endregion
}

/// <summary>
/// Um comando em andamento no escopo da unidade de trabalho.
/// </summary>
/// <remarks>
/// Cada comando aceita um comando aninhado por vez. Os que ele despacha em sequência entram um depois do outro; o que
/// chega com o anterior ainda em andamento é recusado.
/// </remarks>
/// <param name="parent">O comando que despachou este, ou nulo para a raiz do escopo.</param>
internal sealed class UnitOfWorkCommand(UnitOfWorkCommand? parent)
{
  #region Private Fields

  /// <summary>
  /// O comando aninhado em andamento, ou nulo.
  /// </summary>
  private UnitOfWorkCommand? _child;

  /// <summary>
  /// Indica se o comando terminou.
  /// </summary>
  private volatile bool _finished;

  #endregion

  #region Properties

  /// <summary>
  /// O comando que despachou este, ou nulo para a raiz do escopo.
  /// </summary>
  public UnitOfWorkCommand? Parent { get; } = parent;

  /// <summary>
  /// Indica se este é o comando mais externo do escopo: quem persiste a unidade de trabalho.
  /// </summary>
  public bool IsOutermost => Parent is { Parent: null };

  /// <summary>
  /// Indica se o comando ainda está em andamento.
  /// </summary>
  public bool IsActive => !_finished;

  #endregion

  #region Methods

  /// <summary>
  /// Registra o comando aninhado, se não houver outro em andamento.
  /// </summary>
  /// <param name="child">O comando aninhado.</param>
  /// <returns>False quando outro comando aninhado ainda está em andamento.</returns>
  public bool TryStart(UnitOfWorkCommand child) => Interlocked.CompareExchange(ref _child, child, null) is null;

  /// <summary>
  /// Encerra o comando e libera quem o despachou para o próximo.
  /// </summary>
  public void Finish()
  {
    _finished = true;

    if (Parent is not null)
    {
      Interlocked.CompareExchange(ref Parent._child, null, this);
    }
  }

  #endregion
}

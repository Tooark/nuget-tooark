using Tooark.Caching.Enums;

namespace Tooark.Mediator.Caching.Internal;

/// <summary>
/// Acompanha os comandos em andamento e as remoções que esperam o comando mais externo terminar.
/// </summary>
/// <remarks>
/// Registrado por escopo, e o comando em andamento é o da cadeia de chamadas: um comando despachado de dentro de
/// outro, no mesmo escopo, soma as remoções ao mais externo; dois comandos que correm lado a lado no mesmo escopo (os
/// handlers de uma notificação em paralelo, por exemplo) são cada um o mais externo da própria cadeia, e cada um
/// remove depois do próprio fim. Um comando despachado por outro escopo é o mais externo do escopo dele.
/// </remarks>
internal sealed class CacheCommandScope
{
  #region Private Fields

  /// <summary>
  /// O comando mais externo da cadeia de chamadas atual, neste escopo.
  /// </summary>
  private readonly AsyncLocal<CacheCommandFrame?> _current = new();

  #endregion

  #region Properties

  /// <summary>
  /// Indica se a cadeia de chamadas atual está dentro de um comando deste escopo.
  /// </summary>
  public bool InCommand => _current.Value is { IsOpen: true };

  #endregion

  #region Methods

  /// <summary>
  /// Entra em um comando.
  /// </summary>
  /// <remarks>
  /// Chamado no começo de um método assíncrono: o que ele grava na cadeia de chamadas vale para o que o método
  /// despacha e não chega a quem o chamou.
  /// </remarks>
  /// <param name="isOutermost">True quando este é o comando mais externo da cadeia.</param>
  /// <returns>As remoções pendentes do comando mais externo da cadeia.</returns>
  public CacheCommandFrame Enter(out bool isOutermost)
  {
    // Um comando mais externo já encerrado (o trabalho que ele deixou sem aguardar) não recebe mais nada
    if (_current.Value is { IsOpen: true } frame)
    {
      isOutermost = false;

      return frame;
    }

    isOutermost = true;
    frame = new CacheCommandFrame();
    _current.Value = frame;

    return frame;
  }

  /// <summary>
  /// Sai do comando mais externo, descartando o que ainda estava pendente.
  /// </summary>
  /// <param name="frame">As remoções pendentes do comando.</param>
  public void Exit(CacheCommandFrame frame)
  {
    frame.Close();

    if (ReferenceEquals(_current.Value, frame))
    {
      _current.Value = null;
    }
  }

  #endregion
}

/// <summary>
/// As remoções que esperam um comando mais externo terminar.
/// </summary>
/// <remarks>
/// Os comandos aninhados podem correr em paralelo dentro do mais externo, então o acesso é protegido. As remoções
/// repetidas (o mesmo comando aninhado duas vezes, ou de novo numa nova tentativa da transação) são guardadas uma vez só.
/// </remarks>
internal sealed class CacheCommandFrame
{
  #region Private Fields

  /// <summary>
  /// Protege as listas e o encerramento.
  /// </summary>
  private readonly Lock _gate = new();

  /// <summary>
  /// As remoções pendentes, na ordem em que foram pedidas.
  /// </summary>
  private readonly List<PendingRemoval> _pending = [];

  /// <summary>
  /// As remoções pendentes, para descartar as repetidas.
  /// </summary>
  private readonly HashSet<PendingRemoval> _seen = [];

  /// <summary>
  /// Indica se o comando já terminou.
  /// </summary>
  private volatile bool _closed;

  #endregion

  #region Properties

  /// <summary>
  /// Indica se o comando ainda está em andamento.
  /// </summary>
  public bool IsOpen => !_closed;

  #endregion

  #region Methods

  /// <summary>
  /// Guarda uma remoção para quando o comando terminar.
  /// </summary>
  /// <param name="removal">A remoção.</param>
  public void Add(PendingRemoval removal)
  {
    lock (_gate)
    {
      if (!_closed && _seen.Add(removal))
      {
        _pending.Add(removal);
      }
    }
  }

  /// <summary>
  /// Encerra o comando e devolve as remoções pendentes.
  /// </summary>
  /// <returns>As remoções, na ordem em que foram pedidas.</returns>
  public PendingRemoval[] Drain()
  {
    lock (_gate)
    {
      var removals = _pending.ToArray();

      _closed = true;
      _pending.Clear();
      _seen.Clear();

      return removals;
    }
  }

  /// <summary>
  /// Encerra o comando e descarta as remoções pendentes.
  /// </summary>
  public void Close()
  {
    lock (_gate)
    {
      _closed = true;
      _pending.Clear();
      _seen.Clear();
    }
  }

  #endregion
}

/// <summary>
/// Uma remoção pendente: uma chave ou uma tag, no escopo do cache.
/// </summary>
/// <param name="Value">A chave ou a tag.</param>
/// <param name="IsTag">Verdadeiro para uma tag.</param>
/// <param name="Scope">O escopo da entrada no cache.</param>
internal readonly record struct PendingRemoval(string Value, bool IsTag, ECacheScope Scope);

using Tooark.Caching.Enums;

namespace Tooark.Mediator.Caching;

/// <summary>
/// Acompanha os comandos em andamento no escopo e as remoções que esperam o comando mais externo terminar.
/// </summary>
/// <remarks>
/// Registrado por escopo, como o controle de aninhamento do <c>Tooark.Mediator.EntityFrameworkCore</c>, e com a mesma
/// premissa: os comandos de um escopo são despachados um de cada vez. As remoções repetidas (o mesmo comando
/// aninhado duas vezes, ou de novo numa nova tentativa da transação) são guardadas uma vez só.
/// </remarks>
internal sealed class CacheCommandScope
{
  #region Private Fields

  /// <summary>
  /// As remoções pendentes, na ordem em que foram pedidas.
  /// </summary>
  private readonly List<PendingRemoval> _pending = [];

  /// <summary>
  /// As remoções pendentes, para descartar as repetidas.
  /// </summary>
  private readonly HashSet<PendingRemoval> _seen = [];

  /// <summary>
  /// Profundidade atual de comandos em processamento no escopo.
  /// </summary>
  private int _depth;

  #endregion

  #region Properties

  /// <summary>
  /// Indica se há um comando em processamento no escopo.
  /// </summary>
  public bool InCommand => _depth > 0;

  #endregion

  #region Methods

  /// <summary>
  /// Entra em um nível de processamento.
  /// </summary>
  /// <returns>True quando este é o comando mais externo do escopo.</returns>
  public bool Enter()
  {
    // O comando mais externo começa sem nada pendente, mesmo que um anterior tenha deixado algo
    if (_depth == 0)
    {
      Clear();
    }

    return ++_depth == 1;
  }

  /// <summary>
  /// Sai do nível de processamento atual.
  /// </summary>
  public void Exit() => _depth--;

  /// <summary>
  /// Guarda uma remoção para quando o comando mais externo terminar.
  /// </summary>
  /// <param name="removal">A remoção.</param>
  public void Add(PendingRemoval removal)
  {
    if (_seen.Add(removal))
    {
      _pending.Add(removal);
    }
  }

  /// <summary>
  /// Devolve as remoções pendentes e esvazia a lista.
  /// </summary>
  /// <returns>As remoções, na ordem em que foram pedidas.</returns>
  public PendingRemoval[] Drain()
  {
    var removals = _pending.ToArray();

    Clear();

    return removals;
  }

  /// <summary>
  /// Descarta as remoções pendentes.
  /// </summary>
  public void Clear()
  {
    _pending.Clear();
    _seen.Clear();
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

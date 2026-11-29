using StackExchange.Redis;

namespace Tooark.Caching.Distributed.Internal;

/// <summary>
/// A conexão com o servidor RESP, única para o cache, o backplane e a trava distribuída.
/// </summary>
/// <remarks>
/// A conexão é aberta na primeira vez que alguém a pede, e não no registro. Com <c>abortConnect=false</c>, ela volta
/// mesmo com o servidor fora do ar e se refaz sozinha; uma falha ao abrir não fica guardada, e o próximo pedido tenta de
/// novo. Registrada como singleton: o contêiner a descarta junto com a aplicação.
/// </remarks>
/// <param name="configuration">As opções da conexão, já com os padrões do Tooark.</param>
internal sealed class RedisConnection(ConfigurationOptions configuration) : IDisposable
{
  #region Private Fields

  /// <summary>
  /// Garante uma única abertura da conexão, mesmo com pedidos simultâneos.
  /// </summary>
  private readonly SemaphoreSlim _gate = new(1, 1);

  /// <summary>
  /// A conexão, depois de aberta.
  /// </summary>
  private IConnectionMultiplexer? _multiplexer;

  #endregion

  #region Properties

  /// <summary>
  /// As opções da conexão.
  /// </summary>
  internal ConfigurationOptions Configuration { get; } = configuration;

  #endregion

  #region Methods

  /// <summary>
  /// Devolve a conexão, abrindo-a no primeiro pedido.
  /// </summary>
  /// <returns>A conexão compartilhada.</returns>
  public async Task<IConnectionMultiplexer> GetAsync()
  {
    if (_multiplexer is { } existing)
    {
      return existing;
    }

    await _gate.WaitAsync().ConfigureAwait(false);

    try
    {
      return _multiplexer ??= await ConnectionMultiplexer.ConnectAsync(Configuration).ConfigureAwait(false);
    }
    finally
    {
      _gate.Release();
    }
  }

  /// <inheritdoc/>
  public void Dispose()
  {
    _multiplexer?.Dispose();
    _gate.Dispose();
  }

  #endregion
}

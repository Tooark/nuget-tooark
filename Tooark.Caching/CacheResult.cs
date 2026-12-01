using Tooark.Caching.Interfaces;

namespace Tooark.Caching;

/// <summary>
/// Resultado de uma leitura do cache: um valor, uma ausência guardada ou nada guardado.
/// </summary>
/// <remarks>
/// <para>
/// É o que o factory do cache negativo devolve (<see cref="Found(T)"/> ou <see cref="NotFound"/>) e o que o
/// <see cref="ICacheService.TryGetAsync{T}"/> e o <see cref="ICacheService.GetOrSetAsync{T}(string, Func{CancellationToken, Task{CacheResult{T}}}, CacheEntryOptions?, CancellationToken)"/>
/// devolvem.
/// </para>
/// <para>
/// <see cref="NotFound"/> é a resposta "não existe" guardada no cache, pelo tempo do cache negativo: as chamadas
/// seguintes recebem a mesma resposta sem consultar a origem. <see cref="Miss"/> só sai do
/// <see cref="ICacheService.TryGetAsync{T}"/>, quando o cache não tem nada para a chave.
/// </para>
/// </remarks>
/// <typeparam name="T">O tipo do valor.</typeparam>
public readonly struct CacheResult<T>
{
  #region Private Fields

  /// <summary>
  /// Situação do resultado: 0 nada guardado, 1 valor, 2 ausência guardada.
  /// </summary>
  private readonly byte _state;

  #endregion

  #region Constructors

  /// <summary>
  /// Cria o resultado com a situação e o valor.
  /// </summary>
  /// <param name="state">A situação do resultado.</param>
  /// <param name="value">O valor, quando há.</param>
  private CacheResult(byte state, T? value)
  {
    _state = state;
    Value = value;
  }

  #endregion

  #region Static Properties

  /// <summary>
  /// Nada guardado para a chave. É também o valor padrão da estrutura (<c>default</c>).
  /// </summary>
  /// <remarks>
  /// Um factory do cache negativo não pode devolver este resultado: ele precisa dizer se o valor existe
  /// (<see cref="Found(T)"/>) ou não (<see cref="NotFound"/>), e a chamada falha com
  /// <c>Cache.Factory.ResultInvalid</c>.
  /// </remarks>
  public static CacheResult<T> Miss => default;

  /// <summary>
  /// A origem respondeu que o valor não existe, e a resposta fica guardada pelo tempo do cache negativo.
  /// </summary>
  public static CacheResult<T> NotFound { get; } = new(2, default);

  #endregion

  #region Properties

  /// <summary>
  /// Verdadeiro quando o cache não tem nada para a chave.
  /// </summary>
  public bool IsMiss => _state == 0;

  /// <summary>
  /// Verdadeiro quando o resultado traz um valor, mesmo que o valor seja <c>null</c> ou o padrão do tipo.
  /// </summary>
  public bool HasValue => _state == 1;

  /// <summary>
  /// Verdadeiro quando o cache guarda a resposta de que o valor não existe.
  /// </summary>
  public bool IsNotFound => _state == 2;

  /// <summary>
  /// O valor, quando <see cref="HasValue"/>; senão, o padrão do tipo.
  /// </summary>
  public T? Value { get; }

  #endregion

  #region Static Methods

  /// <summary>
  /// Cria o resultado com um valor encontrado.
  /// </summary>
  /// <param name="value">O valor, guardado pelo tempo da entrada.</param>
  /// <returns>O resultado com o valor.</returns>
  public static CacheResult<T> Found(T value) => new(1, value);

  #endregion
}

using System.Text.Json.Serialization;

namespace Tooark.Caching.Internal;

/// <summary>
/// Forma em que o cache guarda cada entrada: um valor ou a resposta de que ele não existe.
/// </summary>
/// <remarks>
/// Todas as operações da mesma chave guardam e leem este tipo, então o get-or-set comum, o do cache negativo e a
/// leitura sem factory enxergam a mesma entrada. No nível distribuído, a entrada vai serializada em JSON, com nomes
/// curtos para economizar espaço; o valor precisa ir e voltar pelo <c>System.Text.Json</c>.
/// </remarks>
/// <typeparam name="T">O tipo do valor.</typeparam>
internal sealed class CacheEnvelope<T>
{
  /// <summary>
  /// A resposta "não existe", compartilhada por todas as entradas do tipo: é imutável.
  /// </summary>
  internal static readonly CacheEnvelope<T> Absent = new() { Found = false };

  /// <summary>
  /// O resultado do factory que não é guardado (uma resposta de erro da origem ou um resultado inválido). Nunca é
  /// gravado: o factory pede ao motor que pule a gravação.
  /// </summary>
  internal static readonly CacheEnvelope<T> Skipped = new() { Found = false };

  /// <summary>
  /// Verdadeiro quando a entrada guarda um valor; falso quando guarda a resposta "não existe".
  /// </summary>
  [JsonPropertyName("f")]
  public bool Found { get; init; }

  /// <summary>
  /// O valor, quando <see cref="Found"/>.
  /// </summary>
  [JsonPropertyName("v")]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
  public T? Value { get; init; }

  /// <summary>
  /// Cria a entrada com um valor.
  /// </summary>
  /// <param name="value">O valor.</param>
  /// <returns>A entrada.</returns>
  public static CacheEnvelope<T> Of(T value) => new() { Found = true, Value = value };

  /// <summary>
  /// Cria a entrada a partir do resultado do factory do cache negativo.
  /// </summary>
  /// <param name="result">O resultado, com valor ou com a ausência.</param>
  /// <returns>A entrada.</returns>
  public static CacheEnvelope<T> From(CacheResult<T> result) => result.HasValue ? Of(result.Value!) : Absent;

  /// <summary>
  /// Converte a entrada no resultado devolvido à aplicação.
  /// </summary>
  /// <returns>O valor ou a ausência.</returns>
  public CacheResult<T> ToResult() => Found ? CacheResult<T>.Found(Value!) : CacheResult<T>.NotFound;
}

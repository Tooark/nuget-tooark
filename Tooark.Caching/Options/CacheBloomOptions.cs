using System.Globalization;
using Tooark.Exceptions;

namespace Tooark.Caching.Options;

/// <summary>
/// Opções do filtro de Bloom da instância.
/// </summary>
/// <remarks>
/// Lidas de <c>Cache:Bloom</c>. Validadas no registro, com <c>Options.Cache.Bloom.*</c>, também com o filtro
/// desligado. O filtro só é criado quando o contêiner o entrega pela primeira vez (ao resolver o
/// <c>ICacheService</c> ou o <c>ICacheBloomFilter</c>).
/// </remarks>
public sealed class CacheBloomOptions
{
  #region Constants

  /// <summary>
  /// Maior quantidade de chaves esperadas aceita (100 milhões).
  /// </summary>
  public const int MaximumExpectedItems = 100_000_000;

  /// <summary>
  /// Menor taxa de falso positivo aceita (0,01%).
  /// </summary>
  public const double MinimumFalsePositiveRate = 0.0001;

  /// <summary>
  /// Maior taxa de falso positivo aceita (50%).
  /// </summary>
  public const double MaximumFalsePositiveRate = 0.5;

  #endregion

  #region Properties

  /// <summary>
  /// Liga o filtro de Bloom. Padrão: false.
  /// </summary>
  /// <remarks>
  /// Ligado, as entradas com <see cref="CacheEntryOptions.UseBloomFilter"/> pulam o factory quando a chave certamente
  /// não foi acrescentada ao filtro. O filtro é de cada instância, e a aplicação precisa acrescentar as chaves que
  /// existem antes de receber tráfego: veja <see cref="Interfaces.ICacheBloomFilter"/>. Desligado, nada é guardado e
  /// toda chave segue o caminho normal.
  /// </remarks>
  public bool Enabled { get; set; }

  /// <summary>
  /// Quantas chaves o filtro deve comportar na taxa de falso positivo configurada, de 1 a 100000000. Padrão: 1000000.
  /// </summary>
  /// <remarks>
  /// Define o tamanho do filtro na memória, junto com <see cref="FalsePositiveRate"/>: com um milhão de chaves e 1%,
  /// o filtro ocupa cerca de 1,2 MB. Acrescentar mais chaves do que o previsto não falha, mas aumenta a taxa de falso
  /// positivo: mais chaves inexistentes chegam à origem, e nenhuma existente é negada.
  /// </remarks>
  public int ExpectedItems { get; set; } = 1_000_000;

  /// <summary>
  /// Fração das chaves inexistentes que o filtro deixa passar, de 0.0001 a 0.5. Padrão: 0.01 (1%).
  /// </summary>
  /// <remarks>
  /// Uma chave inexistente que passa segue o caminho normal: o cache e, sem nada guardado, a origem, que responde
  /// "não existe". Uma taxa menor deixa passar menos chaves e ocupa mais memória: cada divisão por 10 da taxa acrescenta
  /// cerca de 0,6 MB por milhão de chaves.
  /// </remarks>
  public double FalsePositiveRate { get; set; } = 0.01;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções, falhando no startup quando um valor está fora da faixa.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando alguma opção é inválida.</exception>
  public void Validate()
  {
    if (ExpectedItems is < 1 or > MaximumExpectedItems)
    {
      throw new InternalServerErrorException($"Options.Cache.Bloom.ExpectedItemsInvalid;1;{MaximumExpectedItems}");
    }

    // O double.NaN falha nas duas comparações, por isso a faixa é conferida pela forma positiva
    if (!(FalsePositiveRate >= MinimumFalsePositiveRate && FalsePositiveRate <= MaximumFalsePositiveRate))
    {
      throw new InternalServerErrorException(string.Create(
        CultureInfo.InvariantCulture,
        $"Options.Cache.Bloom.FalsePositiveRateInvalid;{MinimumFalsePositiveRate};{MaximumFalsePositiveRate}"));
    }
  }

  #endregion
}

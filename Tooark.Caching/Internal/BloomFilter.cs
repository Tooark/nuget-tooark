using Tooark.Caching.Interfaces;

namespace Tooark.Caching.Internal;

/// <summary>
/// Filtro de Bloom em memória, seguro para leituras e escritas simultâneas sem trava.
/// </summary>
/// <remarks>
/// <para>
/// O tamanho segue as fórmulas clássicas: <c>m = -n·ln(p) / (ln 2)²</c> bits e <c>k = (m/n)·ln 2</c> posições por
/// chave, com <c>n</c> chaves esperadas e taxa de falso positivo <c>p</c>. As <c>k</c> posições vêm de dois hashes de
/// 64 bits combinados (<c>h1 + i·h2</c>, de Kirsch e Mitzenmacher), sem calcular <c>k</c> hashes.
/// </para>
/// <para>
/// Os hashes usam uma semente sorteada por instância: quem tenta montar chaves que colidem não consegue prever as
/// posições, e o filtro, que é de cada instância, não precisa ser igual entre elas. Os bits ficam num vetor de
/// <see cref="long"/>, ligados com <see cref="Interlocked.Or(ref long, long)"/>: uma chave acrescentada nunca é perdida
/// por uma escrita concorrente.
/// </para>
/// </remarks>
internal sealed class BloomFilter : ICacheBloomFilter
{
  #region Private Fields

  /// <summary>
  /// Os bits do filtro, 64 por posição do vetor.
  /// </summary>
  private readonly long[] _words;

  /// <summary>
  /// A quantidade de bits do filtro.
  /// </summary>
  private readonly ulong _bitCount;

  /// <summary>
  /// A quantidade de posições ligadas por chave.
  /// </summary>
  private readonly int _hashCount;

  /// <summary>
  /// A semente dos hashes, sorteada por instância.
  /// </summary>
  private readonly ulong _seed;

  #endregion

  #region Constructors

  /// <summary>
  /// Cria o filtro dimensionado para a quantidade de chaves e a taxa de falso positivo.
  /// </summary>
  /// <param name="expectedItems">Quantas chaves o filtro deve comportar.</param>
  /// <param name="falsePositiveRate">A fração das chaves inexistentes que o filtro pode deixar passar.</param>
  public BloomFilter(int expectedItems, double falsePositiveRate)
  {
    var ln2 = Math.Log(2);
    var bits = Math.Ceiling(-expectedItems * Math.Log(falsePositiveRate) / (ln2 * ln2));

    // Arredonda para uma palavra inteira: os bits a mais só diminuem a taxa de falso positivo
    var words = (long)Math.Ceiling(bits / 64);

    _words = new long[Math.Max(1, words)];
    _bitCount = (ulong)_words.LongLength * 64;
    _hashCount = Math.Max(1, (int)Math.Round(bits / expectedItems * ln2));
    _seed = (ulong)Random.Shared.NextInt64();
  }

  #endregion

  #region Properties

  /// <inheritdoc/>
  public bool IsEnabled => true;

  /// <summary>
  /// A quantidade de bits do filtro.
  /// </summary>
  internal ulong BitCount => _bitCount;

  /// <summary>
  /// A quantidade de posições ligadas por chave.
  /// </summary>
  internal int HashCount => _hashCount;

  #endregion

  #region Methods

  /// <inheritdoc/>
  public void Add(string key)
  {
    CacheKeys.EnsureKey(key);

    var (first, second) = Hash(key);

    for (var index = 0; index < _hashCount; index++)
    {
      var bit = (first + (ulong)index * second) % _bitCount;

      Interlocked.Or(ref _words[bit >> 6], 1L << (int)(bit & 63));
    }
  }

  /// <inheritdoc/>
  public bool MightContain(string key)
  {
    CacheKeys.EnsureKey(key);

    var (first, second) = Hash(key);

    for (var index = 0; index < _hashCount; index++)
    {
      var bit = (first + (ulong)index * second) % _bitCount;

      // Um único bit desligado prova que a chave nunca foi acrescentada
      if ((Volatile.Read(ref _words[bit >> 6]) & (1L << (int)(bit & 63))) == 0)
      {
        return false;
      }
    }

    return true;
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Calcula os dois hashes de 64 bits da chave.
  /// </summary>
  /// <param name="key">A chave.</param>
  /// <returns>Os dois hashes; o segundo é ímpar, para que nenhum passo repita a mesma posição.</returns>
  private (ulong First, ulong Second) Hash(string key)
  {
    var first = Fnv1a(key, _seed);
    var second = Fnv1a(key, ~_seed);

    return (Mix(first), Mix(second) | 1);
  }

  /// <summary>
  /// FNV-1a de 64 bits sobre os caracteres da chave, com a semente misturada à base.
  /// </summary>
  /// <param name="key">A chave.</param>
  /// <param name="seed">A semente.</param>
  /// <returns>O hash.</returns>
  private static ulong Fnv1a(string key, ulong seed)
  {
    var hash = 14695981039346656037UL ^ seed;

    foreach (var character in key)
    {
      hash ^= character;
      hash *= 1099511628211UL;
    }

    return hash;
  }

  /// <summary>
  /// Finalização do MurmurHash3, que espalha os bits do FNV-1a: chaves parecidas caem em posições distantes.
  /// </summary>
  /// <param name="value">O hash a misturar.</param>
  /// <returns>O hash misturado.</returns>
  private static ulong Mix(ulong value)
  {
    value = (value ^ (value >> 33)) * 0xff51afd7ed558ccdUL;
    value = (value ^ (value >> 33)) * 0xc4ceb9fe1a85ec53UL;

    return value ^ (value >> 33);
  }

  #endregion
}

/// <summary>
/// Filtro de Bloom desligado: não guarda nada e responde que toda chave pode existir.
/// </summary>
internal sealed class DisabledBloomFilter : ICacheBloomFilter
{
  /// <summary>
  /// A instância única, que não guarda estado.
  /// </summary>
  internal static readonly DisabledBloomFilter Instance = new();

  /// <inheritdoc/>
  public bool IsEnabled => false;

  /// <inheritdoc/>
  public void Add(string key) => CacheKeys.EnsureKey(key);

  /// <inheritdoc/>
  public bool MightContain(string key)
  {
    CacheKeys.EnsureKey(key);

    return true;
  }
}

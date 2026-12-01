namespace Tooark.Caching.Interfaces;

/// <summary>
/// Filtro de Bloom da instância, que diz quando uma chave certamente não existe.
/// </summary>
/// <remarks>
/// <para>
/// Serve para não consultar a origem por chaves que não existem, como identificadores inventados por quem tenta
/// derrubar o banco com consultas que nunca acertam o cache. A aplicação acrescenta ao filtro as chaves que existem
/// (no startup, antes de receber tráfego, e a cada registro criado); a entrada com
/// <see cref="CacheEntryOptions.UseBloomFilter"/> pula o factory quando a chave não está no filtro. Uma chave
/// acrescentada nunca é negada; uma que não foi pode passar, na taxa de falso positivo configurada, e segue o caminho
/// normal.
/// </para>
/// <para>
/// O filtro é de cada instância da aplicação, em memória, e não é compartilhado nem pelo nível distribuído. Uma
/// chave criada em outra instância é negada nesta até ser acrescentada aqui: um registro recém-criado pode ser
/// respondido como inexistente nas demais instâncias. Use só quando todas as instâncias ficam sabendo das chaves novas
/// (a aplicação acrescenta a chave a partir de um evento que todas recebem) ou quando essa resposta é aceitável. O
/// filtro não remove chaves: uma chave excluída continua passando, e a origem responde.
/// </para>
/// <para>
/// As chaves do filtro são as da aplicação, sem o escopo do tenant: o filtro só decide se vale consultar a origem, e o
/// cache e a origem continuam isolando os tenants. Com <c>Cache:Bloom:Enabled</c> desligado, que é o padrão, o filtro
/// não guarda nada e responde que toda chave pode existir.
/// </para>
/// </remarks>
public interface ICacheBloomFilter
{
  /// <summary>
  /// Indica se o filtro está ligado (<c>Cache:Bloom:Enabled</c>).
  /// </summary>
  bool IsEnabled { get; }

  /// <summary>
  /// Acrescenta uma chave ao filtro.
  /// </summary>
  /// <remarks>
  /// Seguro para chamadas simultâneas. Acrescentar a mesma chave de novo não muda nada. Acrescentar mais chaves do que
  /// <c>Cache:Bloom:ExpectedItems</c> aumenta a taxa de falso positivo: mais chaves inexistentes passam, e nenhuma
  /// existente é negada. Com o filtro desligado, não guarda nada.
  /// </remarks>
  /// <param name="key">A chave, a mesma informada ao cache.</param>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a chave é nula ou em branco (<c>Cache.KeyRequired</c>).</exception>
  void Add(string key);

  /// <summary>
  /// Indica se a chave pode existir.
  /// </summary>
  /// <param name="key">A chave, a mesma informada ao cache.</param>
  /// <returns>Falso quando a chave certamente não foi acrescentada; verdadeiro quando pode ter sido, e sempre com o filtro desligado.</returns>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a chave é nula ou em branco (<c>Cache.KeyRequired</c>).</exception>
  bool MightContain(string key);
}

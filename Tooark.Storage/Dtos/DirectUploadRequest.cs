namespace Tooark.Storage.Dtos;

/// <summary>
/// Classe que representa o pedido de uma sessão de upload direto do navegador ao storage.
/// </summary>
/// <remarks>
/// A aplicação monta o pedido com o que ela mesma decidiu (a chave gerada no servidor, o tamanho e o tipo já
/// validados) e guarda a chave, o <c>UploadId</c> e o tamanho da sessão devolvida: a conclusão confere o tamanho
/// recebido com o que a aplicação registrou, e não com o que o navegador informar depois.
/// </remarks>
public sealed class DirectUploadRequest
{
  #region Properties

  /// <summary>
  /// Chave (nome) do objeto que o upload cria. Gere-a no servidor.
  /// </summary>
  public required string Key { get; init; }

  /// <summary>
  /// Tamanho exato do arquivo, em bytes, de 1 até o <c>MaxUploadSizeMegabytes</c> das opções.
  /// </summary>
  /// <remarks>
  /// Define as partes na AWS e o tamanho declarado da sessão no Google Cloud, que recusa um conteúdo de outro
  /// tamanho. Na AWS, a conclusão confere a soma das partes recebidas com este valor.
  /// </remarks>
  public required long Size { get; init; }

  /// <summary>
  /// Tipo do conteúdo (MIME), como <c>video/mp4</c>. Fica gravado no objeto: o navegador não o escolhe.
  /// </summary>
  public required string ContentType { get; init; }

  /// <summary>
  /// Valor do cabeçalho <c>Cache-Control</c> do objeto. Opcional: sem ele, vale o <c>CacheControl</c> das opções.
  /// </summary>
  public string? CacheControl { get; init; }

  /// <summary>
  /// Origem da página que envia o arquivo, como <c>https://app.exemplo.com</c>. Opcional.
  /// </summary>
  /// <remarks>
  /// No Google Cloud, a sessão só responde com os cabeçalhos de CORS a essa origem: sem ela, o navegador não consegue
  /// enviar os blocos, e só um cliente fora do navegador usa a sessão. Repasse a origem da requisição depois de
  /// conferi-la com as origens que a aplicação aceita; em branco, equivale a não informada. Na AWS, só é validada: o
  /// CORS é o do bucket. Fora do formato <c>esquema://host[:porta]</c>, lança <c>Storage.UploadOriginInvalid</c>.
  /// </remarks>
  public string? Origin { get; init; }

  /// <summary>
  /// Validade das URLs das partes. Opcional: sem ela, vale o <c>UploadSessionExpirationMinutes</c> das opções.
  /// Máximo de 7 dias.
  /// </summary>
  /// <remarks>
  /// Só se aplica na AWS. No Google Cloud, só é validada: a sessão vale uma semana, prazo fixado pelo Google.
  /// </remarks>
  public TimeSpan? Expiration { get; init; }

  /// <summary>
  /// Bucket. Opcional: sem ele, vale o das opções.
  /// </summary>
  public string? Bucket { get; init; }

  #endregion
}

namespace Tooark.Storage.Dtos;

/// <summary>
/// Classe que representa o pedido de um formulário assinado (POST) para o navegador enviar um arquivo ao storage.
/// </summary>
/// <remarks>
/// Diferente da URL de escrita do <c>GetSignedUrlAsync</c>, o formulário fixa a chave, o tipo do conteúdo, o
/// <c>Cache-Control</c> e um tamanho máximo, que o próprio storage confere ao receber o arquivo.
/// </remarks>
public sealed class UploadFormRequest
{
  #region Properties

  /// <summary>
  /// Chave (nome) do objeto. Gere-a no servidor.
  /// </summary>
  public required string Key { get; init; }

  /// <summary>
  /// Tipo do conteúdo (MIME), como <c>image/png</c>. O storage recusa o envio com outro tipo.
  /// </summary>
  public required string ContentType { get; init; }

  /// <summary>
  /// Tamanho máximo do arquivo, em bytes. Opcional: sem ele, vale o <c>MaxUploadSizeMegabytes</c> das opções.
  /// </summary>
  /// <remarks>
  /// O arquivo precisa ter de 1 byte até este tamanho. Acima do limite das opções, lança
  /// <c>Storage.UploadSizeInvalid</c>.
  /// </remarks>
  public long? MaxSize { get; init; }

  /// <summary>
  /// Valor do cabeçalho <c>Cache-Control</c> do objeto. Opcional: sem ele, vale o <c>CacheControl</c> das opções.
  /// </summary>
  public string? CacheControl { get; init; }

  /// <summary>
  /// Validade do formulário. Opcional: sem ela, vale o <c>SignedUrlExpirationMinutes</c> das opções. Máximo de
  /// 7 dias.
  /// </summary>
  public TimeSpan? Expiration { get; init; }

  /// <summary>
  /// Bucket. Opcional: sem ele, vale o das opções.
  /// </summary>
  public string? Bucket { get; init; }

  #endregion
}

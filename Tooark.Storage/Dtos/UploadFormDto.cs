namespace Tooark.Storage.Dtos;

/// <summary>
/// Classe que representa um formulário assinado para o navegador enviar um arquivo ao storage com <c>POST</c>.
/// </summary>
/// <remarks>
/// O navegador monta um <c>multipart/form-data</c> com todos os <see cref="Fields"/>, acrescenta o arquivo por
/// último, no campo <c>file</c>, e envia com <c>POST</c> para <see cref="Url"/>. O storage recusa o envio fora das
/// regras assinadas: outra chave, outro tipo, outro <c>Cache-Control</c>, tamanho fora do limite ou formulário
/// vencido.
/// </remarks>
public sealed class UploadFormDto
{
  #region Properties

  /// <summary>
  /// Endereço que recebe o formulário.
  /// </summary>
  public required Uri Url { get; init; }

  /// <summary>
  /// Campos do formulário, enviados como estão, antes do arquivo.
  /// </summary>
  /// <remarks>
  /// Os nomes variam entre provedores (<c>Content-Type</c> na AWS, <c>content-type</c> no Google Cloud), e o storage
  /// não diferencia maiúsculas nos nomes dos campos. Nos provedores do Tooark, a consulta a este dicionário também não
  /// diferencia.
  /// </remarks>
  public required IReadOnlyDictionary<string, string> Fields { get; init; }

  /// <summary>
  /// Tamanho máximo aceito para o arquivo, em bytes.
  /// </summary>
  /// <remarks>
  /// Pode ser menor que o pedido quando o provedor tem um teto para o envio numa requisição, como os 5 GiB do S3.
  /// </remarks>
  public required long MaxSize { get; init; }

  /// <summary>
  /// Momento em que o formulário deixa de valer.
  /// </summary>
  public required DateTimeOffset ExpiresAt { get; init; }

  #endregion
}

using Tooark.Storage.Enums;

namespace Tooark.Storage.Dtos;

/// <summary>
/// Classe que representa uma sessão de upload direto do navegador ao storage.
/// </summary>
/// <remarks>
/// <para>
/// A aplicação devolve a sessão ao navegador, que segue <see cref="Mode"/>: no modo <c>Parts</c>, envia cada item de
/// <see cref="Parts"/> na URL dele; no modo <c>Resumable</c>, envia blocos de <see cref="PartSize"/> bytes, em
/// sequência, na <see cref="SessionUri"/>. Em seguida, o navegador avisa a aplicação, que chama
/// <c>CompleteUploadAsync</c> com a chave, o <see cref="UploadId"/> e o tamanho que ela registrou.
/// </para>
/// <para>
/// As URLs das partes e a URI da sessão permitem enviar conteúdo à chave sem credencial: entregue-as só ao usuário
/// que pediu o upload, por HTTPS, e não as registre em log.
/// </para>
/// </remarks>
public sealed class DirectUploadSessionDto
{
  #region Properties

  /// <summary>
  /// Bucket do upload.
  /// </summary>
  public required string Bucket { get; init; }

  /// <summary>
  /// Chave (nome) do objeto que o upload cria.
  /// </summary>
  public required string Key { get; init; }

  /// <summary>
  /// Como o navegador envia o arquivo.
  /// </summary>
  public required EDirectUploadMode Mode { get; init; }

  /// <summary>
  /// Identificador do upload, que a aplicação guarda para concluir ou abortar.
  /// </summary>
  /// <remarks>
  /// Na AWS, é o <c>UploadId</c> do multipart. No Google Cloud, é a própria URI da sessão, que dá acesso de escrita
  /// à chave: guarde-o como um segredo.
  /// </remarks>
  public required string UploadId { get; init; }

  /// <summary>
  /// Tamanho do arquivo em bytes, como pedido.
  /// </summary>
  public required long Size { get; init; }

  /// <summary>
  /// Tipo do conteúdo (MIME) gravado no objeto.
  /// </summary>
  public required string ContentType { get; init; }

  /// <summary>
  /// Tamanho, em bytes, das partes (modo <c>Parts</c>) ou dos blocos (modo <c>Resumable</c>).
  /// </summary>
  /// <remarks>
  /// No modo <c>Resumable</c>, todo bloco menos o último precisa ter exatamente este tamanho, múltiplo de 256 KiB.
  /// </remarks>
  public required long PartSize { get; init; }

  /// <summary>
  /// Partes do arquivo, cada uma com a própria URL. Vazia no modo <c>Resumable</c>.
  /// </summary>
  public IReadOnlyList<DirectUploadPartDto> Parts { get; init; } = [];

  /// <summary>
  /// URI da sessão resumível, que recebe os blocos com <c>PUT</c>. Nula no modo <c>Parts</c>.
  /// </summary>
  public Uri? SessionUri { get; init; }

  /// <summary>
  /// Momento em que as URLs deixam de valer.
  /// </summary>
  /// <remarks>
  /// No modo <c>Parts</c>, é a validade das URLs das partes: uma parte precisa começar a ser enviada antes dele. No
  /// modo <c>Resumable</c>, é uma semana depois da abertura, o prazo da sessão no Google Cloud.
  /// </remarks>
  public required DateTimeOffset ExpiresAt { get; init; }

  #endregion
}

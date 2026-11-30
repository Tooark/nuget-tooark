using System.Runtime.InteropServices;
using Tooark.Media.Image.Enums;

namespace Tooark.Media.Image;

/// <summary>
/// Uma variante gerada: o conteúdo, o formato, as dimensões e o tamanho.
/// </summary>
public sealed class ImageVariantResult
{
  #region Properties

  /// <summary>
  /// Nome da variante, o mesmo do pedido.
  /// </summary>
  public required string Name { get; init; }

  /// <summary>
  /// Formato do conteúdo.
  /// </summary>
  public required EImageFormat Format { get; init; }

  /// <summary>
  /// Tipo MIME do conteúdo, para o <c>Content-Type</c>: <c>image/webp</c>, <c>image/avif</c>, <c>image/jpeg</c> ou
  /// <c>image/png</c>.
  /// </summary>
  public required string MimeType { get; init; }

  /// <summary>
  /// Extensão do formato, com o ponto: <c>.webp</c>, <c>.avif</c>, <c>.jpg</c> ou <c>.png</c>.
  /// </summary>
  public required string Extension { get; init; }

  /// <summary>
  /// Largura, em pixels.
  /// </summary>
  public required int Width { get; init; }

  /// <summary>
  /// Altura, em pixels.
  /// </summary>
  public required int Height { get; init; }

  /// <summary>
  /// Conteúdo codificado.
  /// </summary>
  public required ReadOnlyMemory<byte> Content { get; init; }

  /// <summary>
  /// Tamanho do conteúdo, em bytes.
  /// </summary>
  public long Length => Content.Length;

  #endregion

  #region Methods

  /// <summary>
  /// Abre o conteúdo como um fluxo somente leitura, para enviar ao storage.
  /// </summary>
  /// <returns>Um fluxo posicionado no início, sem cópia do conteúdo.</returns>
  public Stream OpenRead()
  {
    // O conteúdo vem sempre de um array; a cópia só acontece se alguém montar o resultado com outra memória
    return MemoryMarshal.TryGetArray(Content, out var segment)
      ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
      : new MemoryStream(Content.ToArray(), writable: false);
  }

  #endregion
}

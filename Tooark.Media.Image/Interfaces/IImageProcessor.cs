using Tooark.Exceptions;

namespace Tooark.Media.Image.Interfaces;

/// <summary>
/// Gera as variantes de uma imagem enviada por um usuário, com o Magick.NET (ImageMagick).
/// </summary>
/// <remarks>
/// <para>
/// Uma imagem entra, as variantes saem: o serviço não depende do storage nem de fila. Guardar a original, enfileirar,
/// marcar como pronta e servir as variantes fica com a aplicação.
/// </para>
/// <para>
/// Antes de decodificar, o formato real é conferido pela assinatura contra os formatos aceitos, e o tamanho, as
/// dimensões e o número de quadros contra os limites das opções, lendo só o cabeçalho. A decodificação usa o
/// formato encontrado, e nunca adivinha outro. O processamento ocupa a CPU e a memória da instância: numa API, rode
/// num worker, e não na requisição.
/// </para>
/// <para>
/// Falhas chegam como exceções do Tooark, com a original do Magick.NET em <see cref="Exception.InnerException"/>
/// quando houver, e nunca com a mensagem dela, que pode citar caminhos temporários do servidor.
/// </para>
/// </remarks>
public interface IImageProcessor
{
  /// <summary>
  /// Confere uma imagem pelo cabeçalho, sem decodificar os pixels.
  /// </summary>
  /// <remarks>
  /// Aplica as mesmas conferências do <see cref="ProcessAsync"/> (tamanho, formato, dimensões, quadros) e devolve o
  /// que encontrou. Serve para recusar um envio na requisição, antes de enfileirar o processamento.
  /// </remarks>
  /// <param name="content">Conteúdo da imagem, lido a partir da posição atual. Não é fechado.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>O formato real, as dimensões de exibição e se a imagem é animada.</returns>
  /// <exception cref="BadRequestException">Quando a imagem está vazia.</exception>
  /// <exception cref="PayloadTooLargeException">Quando a imagem passa do <c>MaxInputBytes</c> das opções.</exception>
  /// <exception cref="UnsupportedMediaTypeException">Quando o formato real não é um dos aceitos.</exception>
  /// <exception cref="UnprocessableEntityException">Quando o cabeçalho é ilegível, as dimensões passam dos limites ou a imagem é animada e as opções recusam animação.</exception>
  /// <exception cref="ServiceUnavailableException">Quando a leitura do cabeçalho chega ao limite de memória ou de tempo das opções (<c>Media.Image.ResourceLimitExceeded</c>).</exception>
  Task<ImageInfo> ProbeAsync(Stream content, CancellationToken cancellationToken = default);

  /// <summary>
  /// Gera as variantes de uma imagem.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A imagem é decodificada uma vez: girada pela orientação do EXIF, convertida para sRGB quando traz um perfil de
  /// cor (fotos de celular em Display P3, CMYK) e, com <c>StripMetadata</c> ligado, sem metadados (EXIF com GPS, XMP,
  /// perfis). Cada variante sai dessa imagem, redimensionada sem ampliar e codificada no formato pedido. De uma imagem
  /// animada, só o primeiro quadro é usado.
  /// </para>
  /// <para>
  /// O cancelamento é conferido entre as etapas e também durante a decodificação, o redimensionamento e a codificação.
  /// </para>
  /// </remarks>
  /// <param name="content">Conteúdo da imagem, lido a partir da posição atual. Não é fechado.</param>
  /// <param name="variants">Variantes pedidas, de 1 a 16, com nomes únicos.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>O que se sabe da original e as variantes, na ordem do pedido.</returns>
  /// <exception cref="ArgumentNullException">Quando o conteúdo ou a lista de variantes é nula.</exception>
  /// <exception cref="BadRequestException">Quando a imagem está vazia ou uma variante é inválida.</exception>
  /// <exception cref="PayloadTooLargeException">Quando a imagem passa do <c>MaxInputBytes</c> das opções.</exception>
  /// <exception cref="UnsupportedMediaTypeException">Quando o formato real não é um dos aceitos.</exception>
  /// <exception cref="UnprocessableEntityException">Quando a imagem é ilegível, passa dos limites ou é animada e as opções recusam animação.</exception>
  /// <exception cref="ServiceUnavailableException">Quando o ImageMagick chega ao limite de memória ou de tempo das opções (<c>Media.Image.ResourceLimitExceeded</c>).</exception>
  /// <exception cref="InternalServerErrorException">Quando a geração de uma variante (redimensionamento, corte ou codificação) falha (<c>Media.Image.ProcessingFailed</c>).</exception>
  /// <exception cref="OperationCanceledException">Quando o processamento é cancelado.</exception>
  Task<ImageProcessResult> ProcessAsync(
    Stream content,
    IReadOnlyList<ImageVariant> variants,
    CancellationToken cancellationToken = default
  );
}

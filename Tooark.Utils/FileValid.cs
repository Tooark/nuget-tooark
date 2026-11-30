using Tooark.Utils.Enums;

namespace Tooark.Utils;

/// <summary>
/// Classe estática que fornece métodos para verificar a validade de arquivos.
/// </summary>
/// <remarks>
/// <para>
/// As versões com nome e tamanho consideram só o tamanho e a extensão declarada no nome do arquivo: não inspecionam o
/// conteúdo, e um <c>foto.jpg</c> que é um HTML passa por elas.
/// </para>
/// <para>
/// As versões com <see cref="Stream"/> também conferem o conteúdo pela assinatura (<see cref="FileSignature"/>): o
/// formato real precisa ser um dos aceitos, e a extensão do nome precisa ser uma das desse formato. Use essas quando o
/// arquivo vem de quem não é confiável. Elas confirmam o formato, e não que o arquivo está íntegro ou é seguro de
/// abrir: um decodificador ainda pode falhar com um arquivo malformado.
/// </para>
/// </remarks>
public static class FileValid
{
  #region Methods

  /// <summary>
  /// Verifica, pelo nome e pelo tamanho, se o arquivo é uma imagem válida.
  /// </summary>
  /// <remarks>
  /// As extensões de imagem permitidas são: .JPG, .JPEG, .PNG, .GIF, .BMP e .WEBP. O SVG fica de fora porque pode
  /// carregar script; para aceitá-lo, use <see cref="IsCustomFile(string?, long, long, string[])"/> com a lista de
  /// extensões desejada.
  /// </remarks>
  /// <param name="fileName">Nome do arquivo, de onde sai a extensão.</param>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes. Valor não positivo aplica o padrão de 5242880 bytes (5MB).</param>
  /// <returns>Retorna verdadeiro se o arquivo for uma imagem válida.</returns>
  public static bool IsImageFile(string? fileName, long length, long maxBytes = 0)
  {
    return InternalFileValid.IsImage(fileName, length, maxBytes);
  }

  /// <summary>
  /// Verifica, pelo nome e pelo tamanho, se o arquivo é um documento válido.
  /// </summary>
  /// <remarks>
  /// As extensões de documento permitidas são: .TXT, .CSV, .LOG, .PDF, .DOC, .DOCX, .XLS, .XLSX, .PPT e .PPTX.
  /// </remarks>
  /// <param name="fileName">Nome do arquivo, de onde sai a extensão.</param>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes. Valor não positivo aplica o padrão de 5242880 bytes (5MB).</param>
  /// <returns>Retorna verdadeiro se o arquivo for um documento válido.</returns>
  public static bool IsDocumentFile(string? fileName, long length, long maxBytes = 0)
  {
    return InternalFileValid.IsDocument(fileName, length, maxBytes);
  }

  /// <summary>
  /// Verifica, pelo nome e pelo tamanho, se o arquivo é um vídeo válido.
  /// </summary>
  /// <remarks>
  /// As extensões de vídeo permitidas são: .AVI, .MP4, .MPG, .MPEG e .WMV.
  /// </remarks>
  /// <param name="fileName">Nome do arquivo, de onde sai a extensão.</param>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes. Valor não positivo aplica o padrão de 5242880 bytes (5MB).</param>
  /// <returns>Retorna verdadeiro se o arquivo for um vídeo válido.</returns>
  public static bool IsVideoFile(string? fileName, long length, long maxBytes = 0)
  {
    return InternalFileValid.IsVideo(fileName, length, maxBytes);
  }

  /// <summary>
  /// Verifica, pelo nome e pelo tamanho, se o arquivo é válido para extensões personalizadas.
  /// </summary>
  /// <remarks>
  /// As extensões são comparadas sem diferenciar maiúsculas de minúsculas e podem ser informadas com ou sem o
  /// ponto inicial: <c>"pdf"</c> e <c>".PDF"</c> têm o mesmo efeito.
  /// </remarks>
  /// <param name="fileName">Nome do arquivo, de onde sai a extensão.</param>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes. Valor não positivo aplica o padrão de 5242880 bytes (5MB).</param>
  /// <param name="permittedExtensions">Extensões permitidas. Nulo ou vazio aplica todas as extensões de imagem, documento e vídeo.</param>
  /// <returns>Retorna verdadeiro se o arquivo for válido.</returns>
  public static bool IsCustomFile(string? fileName, long length, long maxBytes = 0, string[]? permittedExtensions = null)
  {
    return InternalFileValid.IsCustom(fileName, length, maxBytes, permittedExtensions);
  }

  /// <summary>
  /// Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é uma imagem válida.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Além das regras de <see cref="IsImageFile(string?, long, long)"/> (extensões .JPG, .JPEG, .PNG, .GIF, .BMP e
  /// .WEBP), o conteúdo precisa ser JPEG, PNG, GIF, BMP ou WebP pela assinatura, e a extensão precisa ser uma das do
  /// formato encontrado: um PNG chamado <c>foto.jpg</c> é recusado, e um SVG ou HTML chamado <c>foto.png</c> também.
  /// </para>
  /// <para>
  /// O tamanho é o que resta do fluxo a partir da posição atual, e a leitura do início do conteúdo não muda essa
  /// posição. O fluxo precisa permitir leitura e busca.
  /// </para>
  /// </remarks>
  /// <param name="fileName">Nome do arquivo, de onde sai a extensão.</param>
  /// <param name="content">Conteúdo do arquivo. Não é fechado.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes. Valor não positivo aplica o padrão de 5242880 bytes (5MB).</param>
  /// <returns>Retorna verdadeiro se o arquivo for uma imagem válida.</returns>
  /// <exception cref="ArgumentNullException">Quando o fluxo é nulo.</exception>
  /// <exception cref="ArgumentException">Quando o fluxo não permite leitura ou busca.</exception>
  public static bool IsImageFile(string? fileName, Stream content, long maxBytes = 0)
  {
    return InternalFileValid.IsImage(fileName, content, maxBytes);
  }

  /// <summary>
  /// Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é um documento válido.
  /// </summary>
  /// <remarks>
  /// Além das regras de <see cref="IsDocumentFile(string?, long, long)"/>, o conteúdo precisa ser PDF, ZIP (o contêiner
  /// do .DOCX, do .XLSX e do .PPTX), Compound File (o do .DOC, do .XLS e do .PPT) ou texto puro (.TXT, .CSV e .LOG), e
  /// a extensão precisa ser uma das do formato encontrado. HTML, SVG e XML são conferidos antes do texto puro e não
  /// estão na lista: um HTML chamado <c>notas.txt</c> é recusado. A assinatura confirma o contêiner, e não o
  /// documento: qualquer ZIP chamado <c>planilha.xlsx</c> passa. O fluxo precisa permitir leitura e busca, e a posição
  /// não muda.
  /// </remarks>
  /// <param name="fileName">Nome do arquivo, de onde sai a extensão.</param>
  /// <param name="content">Conteúdo do arquivo. Não é fechado.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes. Valor não positivo aplica o padrão de 5242880 bytes (5MB).</param>
  /// <returns>Retorna verdadeiro se o arquivo for um documento válido.</returns>
  /// <exception cref="ArgumentNullException">Quando o fluxo é nulo.</exception>
  /// <exception cref="ArgumentException">Quando o fluxo não permite leitura ou busca.</exception>
  public static bool IsDocumentFile(string? fileName, Stream content, long maxBytes = 0)
  {
    return InternalFileValid.IsDocument(fileName, content, maxBytes);
  }

  /// <summary>
  /// Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é um vídeo válido.
  /// </summary>
  /// <remarks>
  /// Além das regras de <see cref="IsVideoFile(string?, long, long)"/> (extensões .AVI, .MP4, .MPG, .MPEG e .WMV), o
  /// conteúdo precisa ser AVI, MP4, MPEG ou ASF (o contêiner do WMV) pela assinatura, e a extensão precisa ser uma das
  /// do formato encontrado. O fluxo precisa permitir leitura e busca, e a posição não muda.
  /// </remarks>
  /// <param name="fileName">Nome do arquivo, de onde sai a extensão.</param>
  /// <param name="content">Conteúdo do arquivo. Não é fechado.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes. Valor não positivo aplica o padrão de 5242880 bytes (5MB).</param>
  /// <returns>Retorna verdadeiro se o arquivo for um vídeo válido.</returns>
  /// <exception cref="ArgumentNullException">Quando o fluxo é nulo.</exception>
  /// <exception cref="ArgumentException">Quando o fluxo não permite leitura ou busca.</exception>
  public static bool IsVideoFile(string? fileName, Stream content, long maxBytes = 0)
  {
    return InternalFileValid.IsVideo(fileName, content, maxBytes);
  }

  /// <summary>
  /// Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é de um dos formatos informados.
  /// </summary>
  /// <remarks>
  /// O conteúdo precisa ser de um dos formatos pela assinatura, e a extensão do nome precisa ser uma das do formato
  /// encontrado (<see cref="FileSignature.MatchesExtension(EFileFormat, string?)"/>): com <c>[EFileFormat.Heic,
  /// EFileFormat.Avif]</c>, uma foto do iPhone chamada <c>IMG_0001.HEIC</c> passa, e um JPEG com o mesmo nome não.
  /// <see cref="EFileFormat.Unknown"/> na lista não tem efeito. O fluxo precisa permitir leitura e busca, e a posição
  /// não muda.
  /// </remarks>
  /// <param name="fileName">Nome do arquivo, de onde sai a extensão.</param>
  /// <param name="content">Conteúdo do arquivo. Não é fechado.</param>
  /// <param name="permittedFormats">Formatos aceitos. Vazio recusa tudo.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes. Valor não positivo aplica o padrão de 5242880 bytes (5MB).</param>
  /// <returns>Retorna verdadeiro se o arquivo for de um dos formatos.</returns>
  /// <exception cref="ArgumentNullException">Quando o fluxo ou a lista de formatos é nula.</exception>
  /// <exception cref="ArgumentException">Quando o fluxo não permite leitura ou busca.</exception>
  public static bool IsCustomFile(string? fileName, Stream content, IReadOnlyCollection<EFileFormat> permittedFormats, long maxBytes = 0)
  {
    return InternalFileValid.IsCustom(fileName, content, permittedFormats, maxBytes);
  }

  #endregion
}

/// <summary>
/// Classe estática interna que fornece métodos para verificar a validade de arquivos.
/// </summary>
internal static class InternalFileValid
{
  #region Private Static Fields

  /// <summary>
  /// Tamanho máximo padrão do arquivo, em bytes.
  /// </summary>
  private static readonly long DefaultFileSize = 5242880; // 5MB

  /// <summary>
  /// Extensões de imagem permitidas por padrão.
  /// </summary>
  private static readonly string[] DefaultImageExtensions = [".JPG", ".JPEG", ".PNG", ".GIF", ".BMP", ".WEBP"];

  /// <summary>
  /// Extensões de documento permitidas por padrão.
  /// </summary>
  private static readonly string[] DefaultDocumentExtensions = [".TXT", ".CSV", ".LOG", ".PDF", ".DOC", ".DOCX", ".XLS", ".XLSX", ".PPT", ".PPTX"];

  /// <summary>
  /// Extensões de vídeo permitidas por padrão.
  /// </summary>
  private static readonly string[] DefaultVideoExtensions = [".AVI", ".MP4", ".MPG", ".MPEG", ".WMV"];

  /// <summary>
  /// Formatos de imagem aceitos pelo conteúdo, os mesmos das extensões padrão.
  /// </summary>
  private static readonly EFileFormat[] DefaultImageFormats = [EFileFormat.Jpeg, EFileFormat.Png, EFileFormat.Gif, EFileFormat.Bmp, EFileFormat.WebP];

  /// <summary>
  /// Formatos de documento aceitos pelo conteúdo: o PDF, os contêineres do Office e o texto puro.
  /// </summary>
  private static readonly EFileFormat[] DefaultDocumentFormats = [EFileFormat.Pdf, EFileFormat.Zip, EFileFormat.CompoundFile, EFileFormat.Text];

  /// <summary>
  /// Formatos de vídeo aceitos pelo conteúdo, os mesmos das extensões padrão.
  /// </summary>
  private static readonly EFileFormat[] DefaultVideoFormats = [EFileFormat.Avi, EFileFormat.Mp4, EFileFormat.Mpeg, EFileFormat.Asf];

  #endregion

  #region Internal Methods

  /// <summary>
  /// Verifica, pelo nome e pelo tamanho, se o arquivo é uma imagem válida.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes.</param>
  /// <returns>Retorna verdadeiro se o arquivo for uma imagem válida.</returns>
  internal static bool IsImage(string? fileName, long length, long maxBytes = 0) => IsValid(fileName, length, maxBytes, DefaultImageExtensions);

  /// <summary>
  /// Verifica, pelo nome e pelo tamanho, se o arquivo é um documento válido.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes.</param>
  /// <returns>Retorna verdadeiro se o arquivo for um documento válido.</returns>
  internal static bool IsDocument(string? fileName, long length, long maxBytes = 0) => IsValid(fileName, length, maxBytes, DefaultDocumentExtensions);

  /// <summary>
  /// Verifica, pelo nome e pelo tamanho, se o arquivo é um vídeo válido.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes.</param>
  /// <returns>Retorna verdadeiro se o arquivo for um vídeo válido.</returns>
  internal static bool IsVideo(string? fileName, long length, long maxBytes = 0) => IsValid(fileName, length, maxBytes, DefaultVideoExtensions);

  /// <summary>
  /// Verifica, pelo nome e pelo tamanho, se o arquivo é valido para extensões personalizadas.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes.</param>
  /// <param name="permittedExtensions">Extensões permitidas. Nulo ou vazio aplica todas as extensões de imagem, documento e vídeo.</param>
  /// <returns>Retorna verdadeiro se o arquivo for válido.</returns>
  internal static bool IsCustom(string? fileName, long length, long maxBytes = 0, string[]? permittedExtensions = null)
  {
    // Verifica se o arquivo é válido, com as extensões informadas ou as padrão
    return IsValid(fileName, length, maxBytes, ResolveExtensions(permittedExtensions));
  }

  /// <summary>
  /// Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é uma imagem válida.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="content">Conteúdo do arquivo.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes.</param>
  /// <returns>Retorna verdadeiro se o arquivo for uma imagem válida.</returns>
  internal static bool IsImage(string? fileName, Stream content, long maxBytes) =>
    IsValidContent(fileName, content, maxBytes, DefaultImageExtensions, DefaultImageFormats);

  /// <summary>
  /// Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é um documento válido.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="content">Conteúdo do arquivo.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes.</param>
  /// <returns>Retorna verdadeiro se o arquivo for um documento válido.</returns>
  internal static bool IsDocument(string? fileName, Stream content, long maxBytes) =>
    IsValidContent(fileName, content, maxBytes, DefaultDocumentExtensions, DefaultDocumentFormats);

  /// <summary>
  /// Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é um vídeo válido.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="content">Conteúdo do arquivo.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes.</param>
  /// <returns>Retorna verdadeiro se o arquivo for um vídeo válido.</returns>
  internal static bool IsVideo(string? fileName, Stream content, long maxBytes) =>
    IsValidContent(fileName, content, maxBytes, DefaultVideoExtensions, DefaultVideoFormats);

  /// <summary>
  /// Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é de um dos formatos informados.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="content">Conteúdo do arquivo.</param>
  /// <param name="permittedFormats">Formatos aceitos.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes.</param>
  /// <returns>Retorna verdadeiro se o arquivo for de um dos formatos.</returns>
  internal static bool IsCustom(string? fileName, Stream content, IReadOnlyCollection<EFileFormat> permittedFormats, long maxBytes)
  {
    ArgumentNullException.ThrowIfNull(permittedFormats);

    // O tamanho primeiro, para não ler o conteúdo de um arquivo que já está fora do limite
    if (!FileSize(RemainingLength(content), maxBytes))
    {
      return false;
    }

    var format = FileSignature.Detect(content);

    // O formato real precisa estar na lista, e o nome precisa ter uma das extensões dele
    return format != EFileFormat.Unknown && permittedFormats.Contains(format) && FileSignature.MatchesExtension(format, fileName);
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Resolve as extensões aplicáveis: as informadas, já normalizadas, ou todas as padrão.
  /// </summary>
  /// <param name="permittedExtensions">Extensões informadas por quem chamou.</param>
  /// <returns>As extensões a conferir.</returns>
  private static string[] ResolveExtensions(string[]? permittedExtensions)
  {
    // Normaliza as extensões informadas, aceitando-as com ou sem o ponto inicial
    var extensions = NormalizeExtensions(permittedExtensions);

    // Se nenhuma extensão válida foi informada, usa todas as extensões de imagem, documento e vídeo
    return extensions.Length == 0
      ? [.. DefaultImageExtensions, .. DefaultDocumentExtensions, .. DefaultVideoExtensions]
      : extensions;
  }

  /// <summary>
  /// Normaliza as extensões informadas para o formato comparável: em maiúsculas e com o ponto inicial.
  /// </summary>
  /// <param name="extensions">Extensões a serem normalizadas.</param>
  /// <returns>As extensões normalizadas, sem entradas vazias.</returns>
  private static string[] NormalizeExtensions(string[]? extensions)
  {
    // Verifica se as extensões foram informadas
    if (extensions == null || extensions.Length == 0)
    {
      // Retorna um conjunto vazio caso nenhuma extensão tenha sido informada
      return [];
    }

    // Descarta as entradas vazias, converte para maiúsculas e garante o ponto inicial
    return
    [
      .. extensions
        .Where(extension => !string.IsNullOrWhiteSpace(extension))
        .Select(extension => extension.Trim().ToUpperInvariant())
        .Select(extension => extension.StartsWith('.') ? extension : $".{extension}")
        .Where(extension => extension.Length > 1)
        .Distinct()
    ];
  }

  /// <summary>
  /// Verifica se o tamanho do arquivo é válido.
  /// </summary>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="fileSize">Tamanho máximo do arquivo em bytes. Valor padrão é 5242880 bytes (5MB).</param>
  /// <returns>Retorna verdadeiro se o tamanho do arquivo for válido.</returns>
  private static bool FileSize(long length, long fileSize = 0)
  {
    // Se o tamanho do arquivo não for especificado, o tamanho padrão será 5MB
    fileSize = fileSize > 0 ? fileSize : DefaultFileSize;

    // Verifica o tamanho do arquivo
    return length > 0 && length <= fileSize;
  }

  /// <summary>
  /// Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é válido para uma categoria.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="content">Conteúdo do arquivo.</param>
  /// <param name="maxBytes">Tamanho máximo do arquivo em bytes.</param>
  /// <param name="permittedExtensions">Extensões da categoria, já normalizadas.</param>
  /// <param name="permittedFormats">Formatos da categoria.</param>
  /// <returns>Retorna verdadeiro se o arquivo for válido.</returns>
  private static bool IsValidContent(string? fileName, Stream content, long maxBytes, string[] permittedExtensions, EFileFormat[] permittedFormats)
  {
    // As regras do nome e do tamanho primeiro: o conteúdo só é lido quando elas passam
    if (!IsValid(fileName, RemainingLength(content), maxBytes, permittedExtensions))
    {
      return false;
    }

    var format = FileSignature.Detect(content);

    // O formato real precisa ser da categoria, e o nome precisa ter uma das extensões dele
    return permittedFormats.Contains(format) && FileSignature.MatchesExtension(format, fileName);
  }

  /// <summary>
  /// Calcula o tamanho do conteúdo a partir da posição atual do fluxo.
  /// </summary>
  /// <param name="content">Conteúdo do arquivo.</param>
  /// <returns>O tamanho restante, em bytes.</returns>
  private static long RemainingLength(Stream content)
  {
    ArgumentNullException.ThrowIfNull(content);

    // Sem busca não há tamanho, e a leitura do início consumiria o conteúdo de quem chamou
    if (!content.CanRead || !content.CanSeek)
    {
      throw new ArgumentException("The stream must allow reading and seeking.", nameof(content));
    }

    return content.Length - content.Position;
  }

  /// <summary>
  /// Verifica, pelo nome e pelo tamanho, se o arquivo é válido.
  /// </summary>
  /// <param name="fileName">Nome do arquivo.</param>
  /// <param name="length">Tamanho do arquivo em bytes.</param>
  /// <param name="fileSize">Tamanho máximo do arquivo em bytes.</param>
  /// <param name="permittedExtensions">Extensões permitidas, já normalizadas.</param>
  /// <returns>Retorna verdadeiro se o arquivo for válido.</returns>
  private static bool IsValid(string? fileName, long length, long fileSize, string[] permittedExtensions)
  {
    // Verifica se o tamanho do arquivo é válido
    if (FileSize(length, fileSize))
    {
      // Obtém a extensão do arquivo
      var ext = Path.GetExtension(fileName ?? string.Empty).ToUpperInvariant();

      // Verifica a extensão declarada no nome do arquivo contra a lista de extensões permitidas
      if (!string.IsNullOrEmpty(ext) && permittedExtensions.Contains(ext))
      {
        // Verifica se a extensão do arquivo é válida
        return true;
      }
    }

    // Retorna falso se o arquivo não for válido
    return false;
  }

  #endregion
}

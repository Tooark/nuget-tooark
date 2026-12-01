namespace Tooark.Utils.Enums;

/// <summary>
/// Formato real de um arquivo, reconhecido pelos primeiros bytes do conteúdo (assinatura), e não pelo nome.
/// </summary>
/// <remarks>
/// <para>
/// Resultado do <see cref="FileSignature.Detect(ReadOnlySpan{byte})"/>. O nome e o tipo declarados por quem envia o
/// arquivo não provam nada: um <c>foto.jpg</c> pode ser um SVG com script, um HTML ou um PDF. A assinatura mostra
/// o que o conteúdo é de fato, e é o que um decodificador ou um navegador vai interpretar.
/// </para>
/// <para>
/// A assinatura confirma o formato, e não que o arquivo está íntegro ou é seguro: um JPEG malformado continua sendo
/// reconhecido como <see cref="Jpeg"/>. Os valores novos entram no fim da lista.
/// </para>
/// </remarks>
public enum EFileFormat
{
  /// <summary>
  /// Formato não reconhecido, ou conteúdo vazio.
  /// </summary>
  Unknown = 0,

  /// <summary>
  /// JPEG (<c>FF D8 FF</c>). Extensões <c>.jpg</c>, <c>.jpeg</c>, <c>.jpe</c> e <c>.jfif</c>.
  /// </summary>
  Jpeg = 1,

  /// <summary>
  /// PNG (<c>89 50 4E 47 0D 0A 1A 0A</c>). Extensão <c>.png</c>.
  /// </summary>
  Png = 2,

  /// <summary>
  /// GIF, estático ou animado (<c>GIF87a</c> ou <c>GIF89a</c>). Extensão <c>.gif</c>.
  /// </summary>
  Gif = 3,

  /// <summary>
  /// WebP (contêiner RIFF com a marca <c>WEBP</c>). Extensão <c>.webp</c>.
  /// </summary>
  WebP = 4,

  /// <summary>
  /// BMP do Windows (<c>BM</c>, com os bytes reservados zerados e um cabeçalho DIB de tamanho conhecido). Extensões
  /// <c>.bmp</c> e <c>.dib</c>.
  /// </summary>
  Bmp = 5,

  /// <summary>
  /// TIFF (<c>II*</c> ou <c>MM*</c>), inclusive o BigTIFF (<c>II+</c> ou <c>MM+</c>). Extensões <c>.tif</c> e
  /// <c>.tiff</c>.
  /// </summary>
  /// <remarks>
  /// Vários formatos RAW de câmera (DNG, CR2, NEF, ARW) são TIFF por dentro e também são reconhecidos como TIFF.
  /// </remarks>
  Tiff = 6,

  /// <summary>
  /// HEIC: imagem HEIF com HEVC (H.265), o formato das fotos do iPhone. Caixa <c>ftyp</c> com as marcas
  /// <c>heic</c>, <c>heix</c>, <c>heim</c>, <c>heis</c>, <c>hevc</c>, <c>hevx</c>, <c>hevm</c> ou <c>hevs</c>.
  /// Extensões <c>.heic</c> e <c>.heif</c>.
  /// </summary>
  Heic = 7,

  /// <summary>
  /// HEIF genérico: caixa <c>ftyp</c> com <c>mif1</c> ou <c>msf1</c>, sem marca de HEVC nem de AV1. Extensões
  /// <c>.heif</c> e <c>.heic</c>.
  /// </summary>
  Heif = 8,

  /// <summary>
  /// AVIF: imagem HEIF com AV1. Caixa <c>ftyp</c> com as marcas <c>avif</c> ou <c>avis</c>. Extensão <c>.avif</c>.
  /// </summary>
  Avif = 9,

  /// <summary>
  /// PDF (<c>%PDF-</c> nos primeiros bytes). Extensão <c>.pdf</c>.
  /// </summary>
  Pdf = 10,

  /// <summary>
  /// PostScript ou EPS (<c>%!</c>, ou o cabeçalho binário do EPS). Extensões <c>.ps</c>, <c>.eps</c> e <c>.ai</c>.
  /// </summary>
  /// <remarks>Linguagem de programação completa: nunca deve chegar a um decodificador de imagem.</remarks>
  PostScript = 11,

  /// <summary>
  /// SVG (XML com o elemento <c>&lt;svg</c> no início do conteúdo). Extensão <c>.svg</c>.
  /// </summary>
  /// <remarks>Pode carregar script e referências externas: servido do domínio da aplicação, abre caminho para XSS.</remarks>
  Svg = 12,

  /// <summary>
  /// XML que não é SVG (começa com <c>&lt;?xml</c>). Extensão <c>.xml</c>.
  /// </summary>
  Xml = 13,

  /// <summary>
  /// HTML, pelas mesmas marcas que os navegadores usam para reconhecer HTML (<c>&lt;!DOCTYPE html</c>,
  /// <c>&lt;html</c>, <c>&lt;script</c>, <c>&lt;iframe</c>, entre outras). Extensões <c>.html</c> e <c>.htm</c>.
  /// </summary>
  Html = 14,

  /// <summary>
  /// ZIP (<c>PK</c>), que também é o contêiner dos documentos do Office (<c>.docx</c>, <c>.xlsx</c>, <c>.pptx</c>) e
  /// do OpenDocument.
  /// </summary>
  Zip = 15,

  /// <summary>
  /// Compound File Binary (OLE2, <c>D0 CF 11 E0 A1 B1 1A E1</c>), o contêiner dos documentos antigos do Office
  /// (<c>.doc</c>, <c>.xls</c>, <c>.ppt</c>) e do <c>.msg</c> do Outlook.
  /// </summary>
  CompoundFile = 16,

  /// <summary>
  /// Texto puro, sem assinatura binária: os primeiros bytes não têm o byte nulo nem caracteres de controle além de
  /// tabulação, tabulação vertical, quebras de linha e avanço de página (ou começam com a marca do UTF-16).
  /// Extensões <c>.txt</c>, <c>.csv</c>, <c>.tsv</c> e <c>.log</c>.
  /// </summary>
  /// <remarks>
  /// Qualquer codificação de 8 bits passa, inclusive o Windows-1252 dos CSVs exportados pelo Excel. HTML, SVG e XML
  /// são conferidos antes do texto puro, também em UTF-16 com a marca de ordem. O caractere de escape (ESC, 0x1B) é um
  /// caractere de controle: um arquivo com sequências de cor de terminal (ANSI) nos bytes examinados não é texto puro.
  /// </remarks>
  Text = 17,

  /// <summary>
  /// MP4 (ISO Base Media): caixa <c>ftyp</c> com as marcas <c>isom</c>, <c>iso2</c> a <c>iso9</c>, <c>mp41</c>,
  /// <c>mp42</c>, <c>avc1</c>, <c>dash</c>, <c>M4V </c> ou <c>M4A </c>, entre outras. Extensões <c>.mp4</c>,
  /// <c>.m4v</c> e <c>.m4a</c>.
  /// </summary>
  Mp4 = 18,

  /// <summary>
  /// QuickTime (MOV): caixa <c>ftyp</c> com a marca <c>qt  </c>, ou um arquivo antigo que começa direto pelas caixas
  /// <c>moov</c>, <c>mdat</c>, <c>wide</c> ou <c>pnot</c>. Extensões <c>.mov</c> e <c>.qt</c>.
  /// </summary>
  QuickTime = 19,

  /// <summary>
  /// 3GPP e 3GPP2: caixa <c>ftyp</c> com a marca principal <c>3gp*</c>, <c>3ge*</c>, <c>3gg*</c> ou <c>3g2*</c>.
  /// Extensões <c>.3gp</c> e <c>.3g2</c>.
  /// </summary>
  ThreeGpp = 20,

  /// <summary>
  /// WebM: cabeçalho EBML com o DocType <c>webm</c>. Extensão <c>.webm</c>.
  /// </summary>
  WebM = 21,

  /// <summary>
  /// Matroska: cabeçalho EBML com o DocType <c>matroska</c>. Extensões <c>.mkv</c> e <c>.mka</c>.
  /// </summary>
  Matroska = 22,

  /// <summary>
  /// AVI (contêiner RIFF com a marca <c>AVI </c>). Extensão <c>.avi</c>.
  /// </summary>
  Avi = 23,

  /// <summary>
  /// MPEG-1 e MPEG-2 em program stream (<c>00 00 01 BA</c>) ou em elementary stream (<c>00 00 01 B3</c>). Extensões
  /// <c>.mpg</c>, <c>.mpeg</c>, <c>.mpe</c>, <c>.m1v</c> e <c>.m2v</c>.
  /// </summary>
  Mpeg = 24,

  /// <summary>
  /// ASF, o contêiner do WMV e do WMA (<c>30 26 B2 75 8E 66 CF 11</c>). Extensões <c>.wmv</c>, <c>.wma</c> e
  /// <c>.asf</c>.
  /// </summary>
  Asf = 25
}

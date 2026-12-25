using System.Buffers.Binary;

namespace Tooark.Media.Image.Internal;

/// <summary>
/// Confere, pelos marcadores, se as varreduras de um JPEG dão um trabalho proporcional à imagem.
/// </summary>
/// <remarks>
/// A libjpeg lê todas as varreduras de um JPEG progressivo antes de entregar o primeiro pixel, e nem o tempo máximo nem
/// o cancelamento alcançam essa fase. Cada varredura percorre a imagem inteira, mesmo com poucos bytes, e cada reinício
/// declarado custa perto de um microssegundo a mais quando o marcador dele falta ou vem fora de ordem.
/// </remarks>
internal static class JpegScans
{
  /// <summary>
  /// Número máximo de varreduras de Huffman. Os codificadores comuns gravam por volta de dez.
  /// </summary>
  internal const int MaxScans = 64;

  /// <summary>
  /// Por quantas conta a varredura aritmética, que a libjpeg decodifica por volta de quatro vezes mais devagar do que a
  /// de Huffman. As 18 que ela grava em um CMYK progressivo, o maior número entre os roteiros dela, cabem no limite.
  /// </summary>
  internal const int ArithmeticWeight = 3;

  /// <summary>
  /// Quantos reinícios uma imagem pequena pode declarar, somadas as varreduras. Numa imagem maior, é um por bloco de 8x8
  /// pixels, o bastante para uma varredura com um reinício por unidade.
  /// </summary>
  internal const int MinRestarts = 262_144;

  /// <summary>
  /// Confere as varreduras até o fim da imagem.
  /// </summary>
  /// <remarks>
  /// Segue a leitura da libjpeg: o que não é marcador é pulado, e o que vem depois do fim da imagem não conta. Os
  /// segmentos são pulados pelo tamanho, e por isso a miniatura guardada no EXIF, que também é um JPEG, fica de fora. Os
  /// reinícios contam pelo que o arquivo declara, e não pelos marcadores que traz: um marcador fora de ordem custa tanto
  /// quanto o que falta, e só a decodificação mostra a diferença.
  /// </remarks>
  /// <param name="data">O conteúdo do JPEG.</param>
  /// <param name="width">Largura guardada.</param>
  /// <param name="height">Altura guardada.</param>
  /// <returns>Falso quando há varreduras ou reinícios demais.</returns>
  internal static bool IsReasonable(ReadOnlySpan<byte> data, uint width, uint height)
  {
    var maxRestarts = Math.Max(Units(width, 8) * Units(height, 8), MinRestarts);
    var scans = 0;
    var weight = 1;
    var interval = 0;
    long restarts = 0;
    ReadOnlySpan<byte> frame = [];

    while (true)
    {
      var prefix = data.IndexOf((byte)0xFF);

      if (prefix < 0 || prefix + 1 >= data.Length || data[prefix + 1] == Marker.End)
      {
        return true;
      }

      var marker = data[prefix + 1];
      data = data[(prefix + 1)..];

      // O FF repetido é enchimento, e estes códigos não têm tamanho: o FF 00 dos dados, os reservados, os reinícios e o
      // começo da imagem
      if (marker is < 0xC0 or 0xFF or (>= Marker.FirstRestart and <= Marker.Start))
      {
        continue;
      }

      // O segmento, do tamanho em diante
      var length = data.Length < 3 ? 0 : (int)BinaryPrimitives.ReadUInt16BigEndian(data[1..]);
      var segment = data[1..Math.Min(1 + Math.Max(length, 2), data.Length)];
      data = data[(1 + segment.Length)..];

      if (marker == Marker.RestartInterval && segment.Length >= 4)
      {
        interval = BinaryPrimitives.ReadUInt16BigEndian(segment[2..]);
      }
      else if (marker == Marker.Scan)
      {
        scans += weight;
        restarts += interval == 0 ? 0 : (ScanUnits(frame, segment, width, height) - 1) / interval;

        if (scans > MaxScans || restarts > maxRestarts)
        {
          return false;
        }
      }
      else if (marker is <= 0xCF and not (Marker.Huffman or 0xC8 or 0xCC))
      {
        frame = segment;
        weight = marker >= Marker.FirstArithmetic ? ArithmeticWeight : 1;
      }
    }
  }

  /// <summary>
  /// Calcula quantas unidades (MCU) uma varredura percorre.
  /// </summary>
  /// <param name="frame">O segmento do quadro (SOF), do tamanho em diante.</param>
  /// <param name="scan">O segmento da varredura (SOS), do tamanho em diante.</param>
  /// <param name="width">Largura guardada.</param>
  /// <param name="height">Altura guardada.</param>
  /// <returns>O número de unidades.</returns>
  private static long ScanUnits(ReadOnlySpan<byte> frame, ReadOnlySpan<byte> scan, uint width, uint height)
  {
    var (maxHorizontal, maxVertical, horizontal, vertical) = (1, 1, 1, 1);

    // Cada componente do quadro ocupa três bytes: o código, a amostragem (horizontal e vertical) e a tabela
    for (var position = 8; position + 1 < frame.Length; position += 3)
    {
      var sampling = (Horizontal: Math.Max(frame[position + 1] >> 4, 1), Vertical: Math.Max(frame[position + 1] & 15, 1));
      (maxHorizontal, maxVertical) = (Math.Max(maxHorizontal, sampling.Horizontal), Math.Max(maxVertical, sampling.Vertical));

      if (scan.Length > 3 && frame[position] == scan[3])
      {
        (horizontal, vertical) = sampling;
      }
    }

    // A varredura de um componente só percorre os blocos dele; a de vários percorre as unidades da imagem
    return scan.Length > 2 && scan[2] == 1
      ? Units(Units(width * horizontal, maxHorizontal), 8) * Units(Units(height * vertical, maxVertical), 8)
      : Units(width, 8 * maxHorizontal) * Units(height, 8 * maxVertical);
  }

  /// <summary>
  /// Divide para cima.
  /// </summary>
  /// <param name="length">O comprimento.</param>
  /// <param name="unit">O tamanho da unidade.</param>
  /// <returns>Quantas unidades cobrem o comprimento.</returns>
  private static long Units(long length, int unit) => (length + unit - 1) / unit;

  /// <summary>
  /// Códigos dos marcadores usados aqui.
  /// </summary>
  private static class Marker
  {
    internal const byte Huffman = 0xC4;
    internal const byte FirstArithmetic = 0xC9;
    internal const byte FirstRestart = 0xD0;
    internal const byte Start = 0xD8;
    internal const byte End = 0xD9;
    internal const byte Scan = 0xDA;
    internal const byte RestartInterval = 0xDD;
  }
}

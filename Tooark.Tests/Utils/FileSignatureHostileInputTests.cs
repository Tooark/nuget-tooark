using System.Runtime.ExceptionServices;
using Tooark.Utils;
using Tooark.Utils.Enums;

namespace Tooark.Tests.Utils;

/// <summary>
/// Testes do <see cref="FileSignature"/> com conteúdo montado para travar ou derrubar a leitura.
/// </summary>
public class FileSignatureHostileInputTests
{
  // Tempo folgado para uma detecção que leva microssegundos: só um laço sem fim passa dele
  private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

  // Roda a ação em uma thread própria e falha se ela não terminar: um laço sem fim não prende a suíte, e a exceção da
  // ação sai no teste
  private static void RunWithin(Action action)
  {
    ExceptionDispatchInfo? failure = null;

    var thread = new Thread(() =>
    {
      try
      {
        action();
      }
      catch (Exception exception)
      {
        failure = ExceptionDispatchInfo.Capture(exception);
      }
    })
    { IsBackground = true };

    thread.Start();

    Assert.True(thread.Join(Limit), "A detecção não terminou no tempo limite.");
    failure?.Throw();
  }

  // Um elemento do cabeçalho EBML que começa dentro dele e termina fora não faz a leitura voltar, sair do conteúdo nem
  // travar: o tamanho de 14 bytes que voltava ao mesmo elemento, o que levava a um índice negativo e o que cortava o
  // DocType fora do conteúdo
  [Theory]
  [InlineData("1A 45 DF A3 81 80 01 FF FF FF FF FF FF F7")]
  [InlineData("1A 45 DF A3 81 80 01 FF FF FF FF FF FF F0")]
  [InlineData("1A 45 DF A3 81 42 82 88 00 00")]
  public void Detect_ShouldReturnUnknown_WhenEbmlElementCrossesTheHeaderEnd(string hex)
  {
    // Arrange
    var content = FileSignatureTests.Hex(hex);
    var padded = FileSignatureTests.Hex(hex, padTo: 4_096);
    EFileFormat? alone = null;
    EFileFormat? leading = null;
    EFileFormat? streamed = null;

    // Act: os bytes sozinhos, no começo de um arquivo maior e pelo fluxo
    RunWithin(() =>
    {
      alone = FileSignature.Detect(content);
      leading = FileSignature.Detect(padded);
      streamed = FileSignature.Detect(new MemoryStream(content));
    });

    // Assert
    Assert.Equal(EFileFormat.Unknown, alone);
    Assert.Equal(EFileFormat.Unknown, leading);
    Assert.Equal(EFileFormat.Unknown, streamed);
  }

  // Nenhum conteúdo trava a detecção nem a faz lançar: 50 mil entradas de cada início, com a semente fixa para a falha
  // se repetir. O início escolhido leva a entrada até o leitor do formato, aonde bytes ao acaso quase nunca chegam
  [Theory]
  [InlineData("1A 45 DF A3")]
  [InlineData("1A 45 DF A3 9F 42 86 81 01 42 82")]
  [InlineData("00 00 00 20 66 74 79 70")]
  [InlineData("00 00 00 14 6D 6F 6F 76")]
  [InlineData("52 49 46 46 24 00 00 00")]
  [InlineData("42 4D")]
  [InlineData("FF FE 3C 00")]
  [InlineData("3C")]
  [InlineData("")]
  public void Detect_ShouldAlwaysReturn_WhenContentIsRandom(string prefix)
  {
    // Arrange
    var start = FileSignatureTests.Hex(prefix);
    var random = new Random(20261224);
    var buffer = new byte[96];

    // Act e Assert: toda entrada termina, sem exceção, num valor do enum
    RunWithin(() =>
    {
      for (var round = 0; round < 50_000; round++)
      {
        var length = start.Length + random.Next(buffer.Length - start.Length);
        var content = buffer.AsSpan(0, length);

        random.NextBytes(content);
        start.CopyTo(content);

        // Metade das entradas ganha bytes FF e 00, que formam os tamanhos extremos
        if ((round & 1) == 0)
        {
          for (var index = start.Length; index < length; index++)
          {
            content[index] = random.Next(4) switch { 0 => 0xFF, 1 => 0x00, _ => content[index] };
          }
        }

        Assert.True(Enum.IsDefined(FileSignature.Detect(content)));
      }
    });
  }
}

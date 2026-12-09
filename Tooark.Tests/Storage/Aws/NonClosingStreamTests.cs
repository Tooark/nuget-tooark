using Tooark.Storage.Aws;

namespace Tooark.Tests.Storage.Aws;

/// <summary>
/// Testes do stream que entrega ao AWS SDK um conteúdo sem busca: só leitura, sem posição nem tamanho, e sem fechar o
/// stream de quem chamou.
/// </summary>
public class NonClosingStreamTests
{
  // O tipo é interno do pacote, que não expõe os internos aos testes: é criado pelo nome
  private static Stream Criar(Stream conteudo) => (Stream)Activator.CreateInstance(
    typeof(AwsStorageService).Assembly.GetType("Tooark.Storage.Aws.Internal.NonClosingStream", throwOnError: true)!, conteudo)!;

  // A leitura passa pelo stream de dentro, em todas as formas
  [Fact]
  public async Task Read_ShouldComeFromTheInnerStream()
  {
    // Arrange
    using var conteudo = new MemoryStream([1, 2, 3, 4, 5]);
    var stream = Criar(conteudo);
    var bloco = new byte[1];
    var lidos = new List<byte>();

    // Act
    lidos.Add(stream.Read(bloco, 0, 1) == 1 ? bloco[0] : (byte)0);
    lidos.Add(stream.Read(bloco.AsSpan()) == 1 ? bloco[0] : (byte)0);
    lidos.Add(await stream.ReadAsync(bloco, 0, 1, TestContext.Current.CancellationToken) == 1 ? bloco[0] : (byte)0);
    lidos.Add(await stream.ReadAsync(bloco.AsMemory(), TestContext.Current.CancellationToken) == 1 ? bloco[0] : (byte)0);
    stream.Flush();

    // Assert
    Assert.Equal([1, 2, 3, 4], lidos);
    Assert.True(stream.CanRead);
  }

  // Sem busca, sem escrita, sem posição e sem tamanho: o SDK trata o conteúdo como um fluxo
  [Fact]
  public void Stream_ShouldBeForwardOnlyAndReadOnly()
  {
    // Arrange
    using var conteudo = new MemoryStream([1, 2, 3]);
    var stream = Criar(conteudo);

    // Act & Assert
    Assert.False(stream.CanSeek);
    Assert.False(stream.CanWrite);
    Assert.Throws<NotSupportedException>(() => stream.Length);
    Assert.Throws<NotSupportedException>(() => stream.Position);
    Assert.Throws<NotSupportedException>(() => stream.Position = 1);
    Assert.Throws<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
    Assert.Throws<NotSupportedException>(() => stream.SetLength(1));
    Assert.Throws<NotSupportedException>(() => stream.Write([1], 0, 1));
  }

  // Fechar o invólucro não fecha o stream de quem chamou
  [Fact]
  public void Dispose_ShouldLeaveTheInnerStreamOpen()
  {
    // Arrange
    using var conteudo = new MemoryStream([1, 2, 3]);

    // Act
    Criar(conteudo).Dispose();

    // Assert
    Assert.True(conteudo.CanRead);
    Assert.Equal(1, conteudo.ReadByte());
  }
}

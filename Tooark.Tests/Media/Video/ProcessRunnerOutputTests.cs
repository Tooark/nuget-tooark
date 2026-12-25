using Tooark.Media.Video.Internal;

namespace Tooark.Tests.Media.Video;

/// <summary>
/// Testes da leitura da saída padrão dos processos: os fins de linha e o teto de uma linha.
/// </summary>
public class ProcessRunnerOutputTests
{
  // Token de cancelamento do teste
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  // Executa um programa do sistema que copia o arquivo para a saída padrão, e devolve as linhas entregues
  private static async Task<List<string>> Linhas(string conteudo)
  {
    var arquivo = Path.Combine(Path.GetTempPath(), $"tooark-saida-{Guid.NewGuid():N}.txt");
    var linhas = new List<string>();
    var (programa, argumentos) = OperatingSystem.IsWindows()
      ? (Path.Combine(Environment.SystemDirectory, "cmd.exe"), new[] { "/c", "type", arquivo })
      : ("/bin/cat", [arquivo]);

    await File.WriteAllTextAsync(arquivo, conteudo, Token);

    try
    {
      await new ProcessRunner().RunAsync(programa, argumentos, null, TimeSpan.FromMinutes(1), linhas.Add, Token);
    }
    finally
    {
      File.Delete(arquivo);
    }

    return linhas;
  }

  // Uma linha de dezenas de MB, como a de um texto gigante gravado no vídeo, era montada inteira na memória: agora ela
  // chega cortada no teto, e as linhas seguintes chegam inteiras
  [Fact]
  public async Task RunAsync_ShouldCutTheLine_WhenItPassesTheLimit()
  {
    // Arrange
    var conteudo = $"antes\n{new string('x', 20_000_000)}\ndepois\n";

    // Act
    var linhas = await Linhas(conteudo);

    // Assert
    Assert.Equal(["antes", new string('x', ProcessRunner.MaxLineLength), "depois"], linhas);
  }

  // A linha do tamanho exato do teto chega inteira
  [Fact]
  public async Task RunAsync_ShouldDeliverTheWholeLine_WhenItHasTheLimit()
  {
    // Arrange
    var linha = string.Concat(Enumerable.Range(0, ProcessRunner.MaxLineLength).Select(indice => (char)('a' + (indice % 26))));

    // Act
    var linhas = await Linhas(linha);

    // Assert
    Assert.Equal([linha], linhas);
  }

  // Os fins de linha são os mesmos do ReadLine, inclusive o \r\n dividido entre dois blocos de leitura, a linha vazia e a
  // última linha sem fim
  [Theory]
  [InlineData("")]
  [InlineData("\n")]
  [InlineData("\r\n\r\n")]
  [InlineData("a\nb\r\nc\rd")]
  [InlineData("a\n\n\r\r\nb\r\n")]
  [InlineData("fim com \\r\r")]
  [InlineData("çãé 日本 😀\nfim")]
  public async Task RunAsync_ShouldSplitLinesLikeReadLine(string conteudo)
  {
    // Arrange
    var enchimento = new string('x', 4_095 - conteudo.Length);
    var textos = new[] { conteudo, $"{enchimento}\r\n{conteudo}", $"{enchimento}x\r\n{conteudo}", $"{enchimento}{conteudo}\r\nz" };

    foreach (var texto in textos)
    {
      var esperado = new List<string>();
      using var leitor = new StringReader(texto);

      while (leitor.ReadLine() is { } linha)
      {
        esperado.Add(linha);
      }

      // Act
      var linhas = await Linhas(texto);

      // Assert
      Assert.Equal(esperado, linhas);
    }
  }
}

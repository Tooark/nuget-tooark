using System.Diagnostics;
using System.Text;
using Tooark.Extensions;
using Tooark.Utils;

namespace Tooark.Tests.Utils;

/// <summary>
/// Testes da remoção dos acentos sem o ICU, o caso das imagens Alpine e chiseled.
/// </summary>
/// <remarks>
/// O modo invariante vale para o processo inteiro e só muda na partida. Por isso o teste se executa de novo em outro
/// processo, com o modo ligado, e lá compara o resultado com o que este processo calculou com o ICU.
/// </remarks>
public class InvariantNormalizationTests
{
  // A variável que liga o modo invariante, e a que leva o caminho do resultado esperado ao outro processo
  private const string Invariante = "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT";
  private const string Esperado = "TOOARK_TESTS_NORMALIZACAO";

  // O valor normalizado e o slug de cada posição do plano básico do Unicode, menos as metades de pares, que não são texto, e o s
  // longo, que o ICU passa a S e o modo invariante não
  private static string Resultados()
  {
    var resultados = new StringBuilder();

    for (var posicao = 0; posicao < 0xFFFE; posicao++)
    {
      if (char.IsSurrogate((char)posicao) || posicao is 0x017F or 0x1E9B)
      {
        continue;
      }

      var texto = $"a{(char)posicao}b";
      resultados.Append($"{posicao:X4} {Normalize.Value(texto)} {texto.ToSlug()}\n");
    }

    return resultados.ToString();
  }

  // Sem o ICU, o .NET não separa a letra do acento, e a letra acentuada era descartada: "São João" virava "SOJOO" na busca e
  // "s-o-jo-o" no slug. Agora cada letra do plano básico dá o mesmo resultado nos dois modos
  [Fact]
  public async Task ValueAndToSlug_ShouldGiveTheSameResult_WithoutIcu()
  {
    if (Environment.GetEnvironmentVariable(Esperado) is { } arquivo)
    {
      // Assert: no outro processo, sem o ICU
      Assert.Equal("\u00E3", "\u00E3".Normalize(NormalizationForm.FormD));
      Assert.Equal(("SAOJOAO", "sao-joao"), (Normalize.Value("São João"), "São João".ToSlug()));
      Assert.Equal(await File.ReadAllTextAsync(arquivo, TestContext.Current.CancellationToken), Resultados());

      return;
    }

    // Arrange
    var esperado = Path.Combine(Path.GetTempPath(), $"tooark-normalizacao-{Guid.NewGuid():N}.txt");
    var inicio = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, Environment = { [Invariante] = "1", [Esperado] = esperado } };
    inicio.ArgumentList.Add(typeof(InvariantNormalizationTests).Assembly.Location);
    inicio.ArgumentList.Add("--filter-class");
    inicio.ArgumentList.Add(typeof(InvariantNormalizationTests).FullName!);
    await File.WriteAllTextAsync(esperado, Resultados(), TestContext.Current.CancellationToken);

    try
    {
      // Act
      using var processo = Process.Start(inicio)!;
      string saida;

      try
      {
        saida = await processo.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        await processo.WaitForExitAsync(TestContext.Current.CancellationToken);
      }
      catch
      {
        // Sem isto, o outro processo continuaria rodando depois do teste
        processo.Kill(entireProcessTree: true);

        throw;
      }

      // Assert
      Assert.True(processo.ExitCode == 0, saida);
    }
    finally
    {
      File.Delete(esperado);
    }
  }
}

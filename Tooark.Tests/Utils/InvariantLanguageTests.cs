using System.Diagnostics;
using System.Globalization;
using Tooark.Dtos;
using Tooark.Extensions;
using Tooark.Utils;

namespace Tooark.Tests.Utils;

/// <summary>
/// Testes do idioma padrão sem o ICU, o caso das imagens Alpine e chiseled.
/// </summary>
/// <remarks>
/// O modo invariante vale para o processo inteiro e só muda na partida. Por isso o teste se executa de novo em outro
/// processo, com o modo ligado.
/// </remarks>
public class InvariantLanguageTests
{
  // A variável que liga o modo invariante, e a que diz ao teste que ele já está no outro processo
  private const string Invariante = "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT";
  private const string OutroProcesso = "TOOARK_TESTS_IDIOMA";

  // Um registro com o nome em um idioma
  private sealed record Nome(string LanguageCode, string Name);

  // Sem o ICU, o .NET recusa a cultura en-US, e o idioma padrão lançava na inicialização: todo erro do Tooark virava 500.
  // Agora o idioma padrão continua en-US, e as mensagens saem em inglês
  [Fact]
  public async Task Language_ShouldKeepTheDefaultLanguage_WithoutIcu()
  {
    if (Environment.GetEnvironmentVariable(OutroProcesso) is not null)
    {
      // Act: no outro processo, sem o ICU
      Language.SetCulture("pt-BR");
      var mensagem = new JsonStringLocalizerExtension()["NotFound.User"].Value;
      var erros = new ResponseDto<string>(new List<string> { "NotFound.User" }).Errors;
      var nome = GetInfo.Name([new Nome("pt-BR", "Nome"), new Nome("en-US", "Name")]);

      // Assert
      Assert.Throws<CultureNotFoundException>(() => CultureInfo.GetCultureInfo("en-US"));
      Assert.Equal(("en-US", CultureInfo.InvariantCulture), (Language.Default, CultureInfo.CurrentCulture));
      Assert.Equal(("User not found", "Name"), (mensagem, nome));
      Assert.Equal(["User not found"], erros);

      return;
    }

    // Arrange
    var inicio = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, Environment = { [Invariante] = "1", [OutroProcesso] = "1" } };
    inicio.ArgumentList.Add(typeof(InvariantLanguageTests).Assembly.Location);
    inicio.ArgumentList.Add("--filter-class");
    inicio.ArgumentList.Add(typeof(InvariantLanguageTests).FullName!);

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
}

using System.Reflection;
using System.Runtime.ExceptionServices;
using Tooark.Exceptions;

namespace Tooark.Tests.Configuration;

/// <summary>
/// Testes da conferência compartilhada das opções (<c>Shared/OptionsGuard.cs</c>), que é compilada dentro de cada
/// pacote que a usa. Cada cópia é exercitada por reflexão, pacote a pacote, porque é a cópia compilada em cada um que
/// roda na aplicação.
/// </summary>
public class OptionsGuardSharedTests
{
  // Quantos pacotes compilam a conferência
  private const int Pacotes = 10;

  // Os pacotes que compilam a conferência, pelo nome do assembly
  public static TheoryData<string> Assemblies()
  {
    var dados = new TheoryData<string>();

    foreach (var nome in Tipos().Select(tipo => tipo.Assembly.GetName().Name!).Order(StringComparer.Ordinal))
    {
      dados.Add(nome);
    }

    return dados;
  }

  // A classe compartilhada de cada pacote referenciado pelos testes
  private static IEnumerable<Type> Tipos() => typeof(OptionsGuardSharedTests).Assembly
    .GetReferencedAssemblies()
    .Where(nome => nome.Name!.StartsWith("Tooark", StringComparison.Ordinal))
    .Select(nome => Assembly.Load(nome).GetType("Tooark.Shared.OptionsGuard"))
    .OfType<Type>();

  // Chama um método da classe do pacote, pela assinatura, devolvendo a exceção original no lugar da que a reflexão
  // embrulha
  private static object? Chamar(string assembly, string metodo, Type[] parametros, params object?[] argumentos)
  {
    var tipo = Tipos().Single(item => item.Assembly.GetName().Name == assembly);
    var info = tipo.GetMethod(metodo, BindingFlags.Static | BindingFlags.NonPublic, parametros)!;

    try
    {
      return info.Invoke(null, argumentos);
    }
    catch (TargetInvocationException excecao) when (excecao.InnerException is not null)
    {
      ExceptionDispatchInfo.Capture(excecao.InnerException).Throw();

      throw;
    }
  }

  // Confere a faixa
  private static void Range(string assembly, long valor) =>
    Chamar(assembly, "Range", [typeof(string), typeof(string), typeof(long), typeof(long), typeof(long)], "Options.Teste", "Limite", valor, 1L, 10L);

  // Confere a faixa com a chave própria da opção
  private static void RangeWithKey(string assembly, long valor) =>
    Chamar(assembly, "Range", [typeof(string), typeof(long), typeof(long), typeof(long)], "Options.Teste.LimiteInvalid", valor, 1L, 10L);

  // Confere se o texto é um endereço HTTP, devolvendo a URL do parâmetro de saída
  private static (bool Valido, Uri? Url) IsHttpUrl(string assembly, string? valor, bool exigirHttps)
  {
    object?[] argumentos = [valor, exigirHttps, null];
    var valido = (bool)Chamar(assembly, "IsHttpUrl", [typeof(string), typeof(bool), typeof(Uri).MakeByRefType()], argumentos)!;

    return (valido, (Uri?)argumentos[2]);
  }

  // Resolve um nome contra os suportados
  private static string Resolve(string assembly, string? nome) =>
    (string)Chamar(assembly, "Resolve", [typeof(string), typeof(IReadOnlyList<string>), typeof(string)], nome, Suportados, "Options.Teste.NotSupported")!;

  // Resolve uma lista de nomes contra os suportados
  private static IReadOnlyList<string> Resolve(string assembly, string?[] nomes) =>
    (IReadOnlyList<string>)Chamar(
      assembly,
      "Resolve",
      [typeof(IReadOnlyCollection<string?>), typeof(IReadOnlyList<string>), typeof(string), typeof(string)],
      nomes,
      Suportados,
      "Options.Teste.Required;Lista",
      "Options.Teste.NotSupported")!;

  // Confere um endereço HTTP
  private static Uri? HttpUrl(string assembly, string? valor, bool exigirHttps) =>
    (Uri?)Chamar(assembly, "HttpUrl", [typeof(string), typeof(string), typeof(bool)], valor, "Options.Teste.UrlInvalid", exigirHttps);

  // Os nomes suportados nos testes, na forma canônica
  private static readonly IReadOnlyList<string> Suportados = ["Jpeg", "WebP", "Png"];

  // Testa se nenhum pacote some da lista sem o teste acusar
  [Fact]
  public void EveryPackageThatSharesTheGuard_ShouldBeCovered()
  {
    // Act
    var quantidade = Tipos().Count();

    // Assert
    Assert.Equal(Pacotes, quantidade);
  }

  // Testa se a faixa aceita as bordas e recusa o que passa delas, com a chave e a faixa na mensagem
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void Range_ShouldAcceptTheEdges_AndRejectOutside(string assembly)
  {
    // Act
    Range(assembly, 1);
    Range(assembly, 10);
    var abaixo = Assert.Throws<InternalServerErrorException>(() => Range(assembly, 0));
    var acima = Assert.Throws<InternalServerErrorException>(() => Range(assembly, 11));

    // Assert
    Assert.Equal("Options.Teste.ValueInvalid;Limite;1;10", abaixo.Message);
    Assert.Equal("Options.Teste.ValueInvalid;Limite;1;10", acima.Message);
  }

  // Testa se o nome é resolvido sem diferenciar maiúsculas e sem os espaços das pontas, na forma canônica
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void Resolve_ShouldReturnTheCanonicalName(string assembly)
  {
    // Act
    var minusculas = Resolve(assembly, " webp ");
    var maiusculas = Resolve(assembly, "JPEG");
    var canonico = Resolve(assembly, "Png");

    // Assert
    Assert.Equal(("WebP", "Jpeg", "Png"), (minusculas, maiusculas, canonico));
  }

  // Testa se o nome fora da lista vai na mensagem sem os espaços das pontas, e o nulo vai vazio
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void Resolve_ShouldRejectUnsupportedNames(string assembly)
  {
    // Act
    var bmp = Assert.Throws<InternalServerErrorException>(() => Resolve(assembly, " Bmp "));
    var nulo = Assert.Throws<InternalServerErrorException>(() => Resolve(assembly, (string?)null));
    var vazio = Assert.Throws<InternalServerErrorException>(() => Resolve(assembly, "   "));

    // Assert
    Assert.Equal("Options.Teste.NotSupported;Bmp", bmp.Message);
    Assert.Equal("Options.Teste.NotSupported;", nulo.Message);
    Assert.Equal("Options.Teste.NotSupported;", vazio.Message);
  }

  // Testa se a lista sai na forma canônica, na ordem informada e sem repetição
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void ResolveList_ShouldReturnCanonicalNamesOnce(string assembly)
  {
    // Act
    var nomes = Resolve(assembly, [" png", "jpeg", "PNG", "Jpeg"]);

    // Assert
    Assert.Equal(["Png", "Jpeg"], nomes);
  }

  // Testa se a lista vazia falha com a mensagem própria, e um nome fora da lista falha como no nome sozinho
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void ResolveList_ShouldRejectEmptyListsAndUnsupportedNames(string assembly)
  {
    // Act
    var vazia = Assert.Throws<InternalServerErrorException>(() => Resolve(assembly, Array.Empty<string?>()));
    var tiff = Assert.Throws<InternalServerErrorException>(() => Resolve(assembly, ["Png", "Tiff "]));
    var nulo = Assert.Throws<InternalServerErrorException>(() => Resolve(assembly, ["Png", null]));

    // Assert
    Assert.Equal("Options.Teste.Required;Lista", vazia.Message);
    Assert.Equal("Options.Teste.NotSupported;Tiff", tiff.Message);
    Assert.Equal("Options.Teste.NotSupported;", nulo.Message);
  }

  // Testa se o endereço em branco não é informado, e o http e o https absolutos passam
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void HttpUrl_ShouldAcceptBlankAndHttpAddresses(string assembly)
  {
    // Act
    var nulo = HttpUrl(assembly, null, false);
    var vazio = HttpUrl(assembly, "", true);
    var branco = HttpUrl(assembly, "   ", false);
    var http = HttpUrl(assembly, "http://localhost:8200", false);
    var https = HttpUrl(assembly, "https://vault.example.com/", true);

    // Assert
    Assert.Null(nulo);
    Assert.Null(vazio);
    Assert.Null(branco);
    Assert.Equal(new Uri("http://localhost:8200"), http);
    Assert.Equal(new Uri("https://vault.example.com/"), https);
  }

  // Testa se o endereço relativo, o de outro esquema e o http com https exigido falham, com o endereço na mensagem
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void HttpUrl_ShouldRejectInvalidAddresses(string assembly)
  {
    // Act
    var relativo = Assert.Throws<InternalServerErrorException>(() => HttpUrl(assembly, "vault/v1", false));
    var ftp = Assert.Throws<InternalServerErrorException>(() => HttpUrl(assembly, "ftp://files.example.com", false));
    var semEsquema = Assert.Throws<InternalServerErrorException>(() => HttpUrl(assembly, "localhost:8200", false));
    var http = Assert.Throws<InternalServerErrorException>(() => HttpUrl(assembly, "http://localhost:8200", true));

    // Assert
    Assert.Equal("Options.Teste.UrlInvalid;vault/v1", relativo.Message);
    Assert.Equal("Options.Teste.UrlInvalid;ftp://files.example.com", ftp.Message);
    Assert.Equal("Options.Teste.UrlInvalid;localhost:8200", semEsquema.Message);
    Assert.Equal("Options.Teste.UrlInvalid;http://localhost:8200", http.Message);
  }

  // Testa se a faixa com a chave própria aceita as bordas e recusa o que passa delas, com a faixa nos parâmetros
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void RangeWithKey_ShouldAcceptTheEdges_AndRejectOutside(string assembly)
  {
    // Act
    RangeWithKey(assembly, 1);
    RangeWithKey(assembly, 10);
    var abaixo = Assert.Throws<InternalServerErrorException>(() => RangeWithKey(assembly, 0));
    var acima = Assert.Throws<InternalServerErrorException>(() => RangeWithKey(assembly, 11));

    // Assert
    Assert.Equal("Options.Teste.LimiteInvalid;1;10", abaixo.Message);
    Assert.Equal("Options.Teste.LimiteInvalid;1;10", acima.Message);
  }

  // Testa se o http e o https absolutos passam, com a URL no parâmetro de saída
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void IsHttpUrl_ShouldAcceptHttpAddresses(string assembly)
  {
    // Act
    var http = IsHttpUrl(assembly, "http://localhost:8200", false);
    var https = IsHttpUrl(assembly, "https://vault.example.com/", true);

    // Assert
    Assert.Equal((true, new Uri("http://localhost:8200")), http);
    Assert.Equal((true, new Uri("https://vault.example.com/")), https);
  }

  // Testa se o nulo, o em branco, o relativo, o de outro esquema e o http com https exigido não são URL
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void IsHttpUrl_ShouldRejectBlankAndInvalidAddresses(string assembly)
  {
    // Act
    var resultados = new[]
    {
      IsHttpUrl(assembly, null, false),
      IsHttpUrl(assembly, "   ", false),
      IsHttpUrl(assembly, "vault/v1", false),
      IsHttpUrl(assembly, "ftp://files.example.com", false),
      IsHttpUrl(assembly, "localhost:8200", false),
      IsHttpUrl(assembly, "http://localhost:8200", true),
    };

    // Assert
    Assert.All(resultados, resultado => Assert.Equal((false, (Uri?)null), resultado));
  }
}

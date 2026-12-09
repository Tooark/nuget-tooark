using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Configuration;
using Tooark.Exceptions;

namespace Tooark.Tests.Configuration;

/// <summary>
/// Testes da leitura estrita compartilhada (<c>Shared/StrictConfiguration.cs</c>), que é compilada dentro de cada
/// pacote que lê configuração. Cada cópia é exercitada por reflexão, pacote a pacote, porque é a cópia compilada em
/// cada um que roda na aplicação.
/// </summary>
public class StrictConfigurationSharedTests
{
  // Quantos pacotes compilam a leitura estrita
  private const int Pacotes = 16;

  // Os pacotes que compilam a leitura estrita, pelo nome do assembly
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
  private static IEnumerable<Type> Tipos() => typeof(StrictConfigurationSharedTests).Assembly
    .GetReferencedAssemblies()
    .Where(nome => nome.Name!.StartsWith("Tooark", StringComparison.Ordinal))
    .Select(nome => Assembly.Load(nome).GetType("Tooark.Shared.StrictConfiguration"))
    .OfType<Type>();

  // A classe compartilhada do pacote
  private static Type Tipo(string assembly) => Tipos().Single(tipo => tipo.Assembly.GetName().Name == assembly);

  // Chama um método da classe do pacote, devolvendo a exceção original no lugar da que a reflexão embrulha
  private static object? Chamar(string assembly, string metodo, Type? generico, params object?[] argumentos)
  {
    var info = Tipo(assembly).GetMethod(metodo, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;

    if (generico is not null)
    {
      info = info.MakeGenericMethod(generico);
    }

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

  // Monta a configuração a partir dos pares informados
  private static IConfiguration Configuracao(params (string Chave, string? Valor)[] valores) =>
    new ConfigurationBuilder().AddInMemoryCollection(valores.ToDictionary(par => par.Chave, par => par.Valor)).Build();

  // Nenhum pacote some da lista sem o teste acusar
  [Fact]
  public void EveryPackageThatReadsConfiguration_ShouldBeCovered()
  {
    Assert.Equal(Pacotes, Tipos().Count());
  }

  // Sem configuração ou sem a chave vale o padrão da versão; o valor informado vale com espaços e sem diferenciar
  // maiúsculas
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void IsEnabled_ShouldReadTheKey(string assembly)
  {
    // Act & Assert
    Assert.True((bool)Chamar(assembly, "IsEnabled", null, [null])!);
    Assert.True((bool)Chamar(assembly, "IsEnabled", null, Configuracao())!);
    Assert.True((bool)Chamar(assembly, "IsEnabled", null, Configuracao(("Tooark:StrictConfiguration", "  ")))!);
    Assert.True((bool)Chamar(assembly, "IsEnabled", null, Configuracao(("Tooark:StrictConfiguration", " TRUE ")))!);
    Assert.False((bool)Chamar(assembly, "IsEnabled", null, Configuracao(("Tooark:StrictConfiguration", "false")))!);
  }

  // Um valor ilegível não vira "desligado" em silêncio
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void IsEnabled_ShouldThrow_WhenTheValueIsNotABoolean(string assembly)
  {
    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(
      () => Chamar(assembly, "IsEnabled", null, Configuracao(("Tooark:StrictConfiguration", "talvez"))));

    // Assert
    Assert.Contains("Options.Configuration.StrictInvalid;talvez", excecao.Message);
  }

  // Ligada, a chave desconhecida falha com a seção e o nome; desligada, é ignorada e as conhecidas são lidas
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void Bind_ShouldRefuseUnknownKeys_OnlyWhenStrict(string assembly)
  {
    // Arrange
    var estrita = new OpcoesSimples();
    var solta = new OpcoesSimples();

    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(() => Chamar(assembly, "Bind", null,
      Configuracao(("Secao:Nome", "a"), ("Secao:Desconhecida", "x")), "Secao", estrita));
    Chamar(assembly, "Bind", null,
      Configuracao(("Tooark:StrictConfiguration", "false"), ("Secao:Nome", "b"), ("Secao:Desconhecida", "x")), "Secao", solta);

    // Assert
    Assert.Contains("Options.Configuration.UnknownKey;Secao;Desconhecida", excecao.Message);
    Assert.Equal("b", solta.Nome);
  }

  // O valor recusado pelo conversor do próprio tipo da opção chega com a chave de mensagem dele, e não com a do binder
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void Bind_ShouldKeepTheErrorOfTheOptionType(string assembly)
  {
    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(() => Chamar(assembly, "Bind", null,
      Configuracao(("Secao:Valor", "invalido")), "Secao", new OpcoesComConversor()));

    // Assert
    Assert.Contains("Teste.ValorRecusado;invalido", excecao.Message);
  }

  // A falha de um setter que valida o valor chega com a chave de mensagem dele, sem o embrulho da reflexão, com a
  // opção ligada ou desligada
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void Bind_ShouldKeepTheErrorOfTheSetter(string assembly)
  {
    // Act
    var ligada = Assert.Throws<InternalServerErrorException>(() => Chamar(assembly, "Bind", null,
      Configuracao(("Secao:Nome", "x")), "Secao", new OpcoesComSetter()));
    var desligada = Assert.Throws<InternalServerErrorException>(() => Chamar(assembly, "Bind", null,
      Configuracao(("Tooark:StrictConfiguration", "false"), ("Secao:Nome", "y")), "Secao", new OpcoesComSetter()));

    // Assert
    Assert.Equal("Teste.NomeRecusado;x", ligada.Message);
    Assert.Equal("Teste.NomeRecusado;y", desligada.Message);
  }

  // A validação só confere com a opção ligada: desligada, nem a chave desconhecida nem o valor recusado falham
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void Validate_ShouldOnlyCheck_WhenStrict(string assembly)
  {
    // Act
    var ligada = Assert.Throws<InternalServerErrorException>(() => Chamar(assembly, "Validate", typeof(OpcoesSimples),
      Configuracao(("Secao:Desconhecida", "x")), "Secao"));
    var desligada = Record.Exception(() => Chamar(assembly, "Validate", typeof(OpcoesComSetter),
      Configuracao(("Tooark:StrictConfiguration", "false"), ("Secao:Nome", "x"), ("Secao:Desconhecida", "x")), "Secao"));

    // Assert
    Assert.Contains("Options.Configuration.UnknownKey;Secao;Desconhecida", ligada.Message);
    Assert.Null(desligada);
  }

  // A falha de um setter que valida o valor chega com a chave de mensagem dele, sem o embrulho da reflexão
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void Validate_ShouldKeepTheErrorOfTheSetter(string assembly)
  {
    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(() => Chamar(assembly, "Validate", typeof(OpcoesComSetter),
      Configuracao(("Secao:Nome", "x")), "Secao"));

    // Assert
    Assert.Contains("Teste.NomeRecusado;x", excecao.Message);
  }

  // Sem nomes entre aspas na mensagem do binder, a chave desconhecida sai como "?", e não como texto vazio
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void UnknownKeys_ShouldUseAPlaceholder_WhenTheBinderNamesNothing(string assembly)
  {
    // Act & Assert
    Assert.Equal("?", Chamar(assembly, "UnknownKeys", null, "mensagem do binder: sem nomes"));
    Assert.Equal("A, B", Chamar(assembly, "UnknownKeys", null, "mensagem do binder: 'A', 'B'"));
  }

  public sealed class OpcoesSimples
  {
    public string? Nome { get; set; }
  }

  public sealed class OpcoesComConversor
  {
    public ValorRecusado? Valor { get; set; }
  }

  public sealed class OpcoesComSetter
  {
    public string? Nome
    {
      get => null;
      set => throw new InternalServerErrorException($"Teste.NomeRecusado;{value}");
    }
  }

  [TypeConverter(typeof(ConversorQueRecusa))]
  public sealed record ValorRecusado(string Texto);

  public sealed class ConversorQueRecusa : TypeConverter
  {
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) => sourceType == typeof(string);

    public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value) =>
      throw new InternalServerErrorException($"Teste.ValorRecusado;{value}");
  }
}

using System.Reflection;

namespace Tooark.Tests.Securities;

/// <summary>
/// Testes da detecção de contêiner compartilhada (<c>Shared/ContainerEnvironment.cs</c>), que é compilada dentro de
/// cada pacote que muda de padrão em contêiner. Cada cópia é exercitada por reflexão, pacote a pacote, porque é a
/// cópia compilada em cada um que roda na aplicação.
/// </summary>
public class ContainerEnvironmentTests
{
  // Nome completo do tipo compartilhado
  private const string TypeName = "Tooark.Shared.ContainerEnvironment";

  // Os pacotes que compilam a detecção, pelo nome do assembly
  private static readonly string[] Packages = ["Tooark.Securities", "Tooark.Securities.OpenId"];

  // Os pacotes que compilam a detecção
  public static TheoryData<string> Assemblies()
  {
    var data = new TheoryData<string>();

    foreach (var assembly in Packages)
    {
      data.Add(assembly);
    }

    return data;
  }

  // Cada pacote com cada valor que liga a variável das imagens oficiais do .NET
  public static TheoryData<string, string> DotnetValues()
  {
    var data = new TheoryData<string, string>();

    foreach (var assembly in Packages)
    {
      foreach (var value in new[] { "true", "True", " TRUE ", "1" })
      {
        data.Add(assembly, value);
      }
    }

    return data;
  }

  // Cada pacote com cada combinação que não indica contêiner
  public static TheoryData<string, string?, string?> NoSignals()
  {
    var data = new TheoryData<string, string?, string?>();

    foreach (var assembly in Packages)
    {
      data.Add(assembly, null, null);
      data.Add(assembly, "false", null);
      data.Add(assembly, "0", "");
      data.Add(assembly, "", "   ");
    }

    return data;
  }

  // Os assemblies Tooark referenciados pelos testes que trazem o tipo compartilhado
  private static IEnumerable<Type> Types() => typeof(ContainerEnvironmentTests).Assembly
    .GetReferencedAssemblies()
    .Where(name => name.Name!.StartsWith("Tooark", StringComparison.Ordinal))
    .Select(name => Assembly.Load(name).GetType(TypeName))
    .OfType<Type>();

  // O tipo compartilhado do pacote
  private static Type SharedType(string assembly) => Types().Single(type => type.Assembly.GetName().Name == assembly);

  // Chama a detecção do pacote com a leitura de variáveis informada
  private static bool Detect(string assembly, Func<string, string?> read) =>
    (bool)SharedType(assembly).GetMethod("IsRunningInContainer", BindingFlags.Static | BindingFlags.NonPublic, [typeof(Func<string, string?>)])!
      .Invoke(null, [read])!;

  // Monta a leitura de variáveis de ambiente a partir de um dicionário
  private static Func<string, string?> Variables(Dictionary<string, string?> values) =>
    name => values.TryGetValue(name, out var value) ? value : null;

  // Testa se os dois pacotes, e só eles, compilam a detecção: um pacote que a ganhe ou perca sem o teste acusar fica
  // sem cobertura
  [Fact]
  public void EveryPackageThatDetectsContainers_ShouldBeCovered()
  {
    // Act
    var names = Types().Select(type => type.Assembly.GetName().Name!).Order(StringComparer.Ordinal).ToArray();

    // Assert
    Assert.Equal(Packages, names);
  }

  // Testa se a variável das imagens oficiais do .NET indica contêiner, em qualquer caixa e também como "1"
  [Theory]
  [MemberData(nameof(DotnetValues))]
  public void IsRunningInContainer_ShouldBeTrue_WhenDotnetVariableIsOn(string assembly, string value)
  {
    // Act
    var result = Detect(assembly, Variables(new() { ["DOTNET_RUNNING_IN_CONTAINER"] = value }));

    // Assert
    Assert.True(result);
  }

  // Testa se um pod do Kubernetes é tratado como contêiner mesmo em uma imagem que não define a variável do .NET
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void IsRunningInContainer_ShouldBeTrue_WhenKubernetesServiceHostIsSet(string assembly)
  {
    // Act
    var result = Detect(assembly, Variables(new() { ["KUBERNETES_SERVICE_HOST"] = "10.0.0.1" }));

    // Assert
    Assert.True(result);
  }

  // Testa se a falta dos dois sinais, ou valores que não ligam a variável, tratam a aplicação como fora de contêiner
  [Theory]
  [MemberData(nameof(NoSignals))]
  public void IsRunningInContainer_ShouldBeFalse_WhenNoSignalIsPresent(string assembly, string? dotnet, string? kubernetes)
  {
    // Act
    var result = Detect(assembly, Variables(new()
    {
      ["DOTNET_RUNNING_IN_CONTAINER"] = dotnet,
      ["KUBERNETES_SERVICE_HOST"] = kubernetes
    }));

    // Assert
    Assert.False(result);
  }

  // Testa se o processo de testes roda sem os sinais de contêiner, como o inicializador do assembly garante
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void IsRunningInContainer_ShouldBeFalse_InTheTestProcess(string assembly)
  {
    // Act
    var result = (bool)SharedType(assembly).GetMethod("IsRunningInContainer", BindingFlags.Static | BindingFlags.NonPublic, Type.EmptyTypes)!
      .Invoke(null, null)!;

    // Assert
    Assert.False(result);
  }
}

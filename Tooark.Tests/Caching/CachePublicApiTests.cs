using System.Reflection;
using Tooark.Caching.Interfaces;

namespace Tooark.Tests.Caching;

/// <summary>
/// Testes da superfície pública dos pacotes de cache: o motor não aparece em nenhuma assinatura.
/// </summary>
public class CachePublicApiTests
{
  // Namespaces dos pacotes de terceiros que o cache usa por dentro: o motor, o cliente do Redis e a trava distribuída
  private static readonly string[] Proibidos = ["ZiggyCreatures", "StackExchange", "Medallion", "RESPite"];

  // Assemblies dos pacotes de cache
  public static TheoryData<string> Assemblies() =>
  [
    typeof(ICacheService).Assembly.GetName().Name!,
    typeof(Tooark.Caching.Distributed.Options.DistributedCacheOptions).Assembly.GetName().Name!,
    typeof(Tooark.Mediator.Caching.ICachedQuery<>).Assembly.GetName().Name!
  ];

  // Coleta os tipos citados por um tipo, incluindo os argumentos genéricos, os elementos de vetor e os ponteiros
  private static IEnumerable<Type> Expandir(Type tipo)
  {
    if (tipo.HasElementType)
    {
      foreach (var interno in Expandir(tipo.GetElementType()!))
      {
        yield return interno;
      }

      yield break;
    }

    yield return tipo;

    if (tipo.IsGenericType)
    {
      foreach (var argumento in tipo.GetGenericArguments())
      {
        foreach (var interno in Expandir(argumento))
        {
          yield return interno;
        }
      }
    }
  }

  // Tipos citados pela superfície pública e protegida de um tipo visível
  private static IEnumerable<Type> Superficie(Type tipo)
  {
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    if (tipo.BaseType is { } baseType)
    {
      yield return baseType;
    }

    foreach (var interfaceType in tipo.GetInterfaces())
    {
      yield return interfaceType;
    }

    foreach (var parametro in tipo.IsGenericTypeDefinition ? tipo.GetGenericArguments() : [])
    {
      foreach (var restricao in parametro.GetGenericParameterConstraints())
      {
        yield return restricao;
      }
    }

    foreach (var membro in tipo.GetMembers(Flags))
    {
      switch (membro)
      {
        case FieldInfo campo when campo.IsPublic || campo.IsFamily || campo.IsFamilyOrAssembly:
          yield return campo.FieldType;
          break;

        case PropertyInfo propriedade when propriedade.GetAccessors(true).Any(Visivel):
          yield return propriedade.PropertyType;
          break;

        case MethodBase metodo when Visivel(metodo):
          if (metodo is MethodInfo info)
          {
            yield return info.ReturnType;
          }

          foreach (var parametro in metodo.GetParameters())
          {
            yield return parametro.ParameterType;
          }

          break;

        case EventInfo evento when evento.AddMethod is { } add && Visivel(add):
          yield return evento.EventHandlerType!;
          break;
      }
    }
  }

  // Membro visível de fora do assembly
  private static bool Visivel(MethodBase metodo) => metodo.IsPublic || metodo.IsFamily || metodo.IsFamilyOrAssembly;

  // Testa se nenhum tipo do motor, do cliente do Redis ou da trava distribuída aparece numa assinatura pública: a
  // aplicação depende só do contrato do Tooark, e o motor pode ser trocado sem mudar quem o usa
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void PublicSurface_ShouldNotExposeThirdPartyTypes(string nome)
  {
    // Arrange
    var assembly = Assembly.Load(nome);

    // Act
    var expostos = assembly.GetExportedTypes()
      .SelectMany(tipo => Superficie(tipo).SelectMany(Expandir).Select(citado => (tipo, citado)))
      .Where(par => par.citado.Namespace is { } ns && Proibidos.Any(proibido => ns.StartsWith(proibido, StringComparison.Ordinal)))
      .Select(par => $"{par.tipo.FullName} -> {par.citado.FullName}")
      .Distinct()
      .ToList();

    // Assert
    Assert.Empty(expostos);
  }
}

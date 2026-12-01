using System.Reflection;
using Tooark.Media.Image.Interfaces;

namespace Tooark.Tests.Media;

/// <summary>
/// Testes da superfície pública dos pacotes de mídia: nenhum tipo do Magick.NET nem do processo do FFmpeg aparece numa
/// assinatura.
/// </summary>
/// <remarks>
/// A aplicação depende só dos tipos do Tooark: trocar o motor, ou a versão major do Magick.NET, não muda o código dela.
/// </remarks>
public class MediaPublicApiTests
{
  // Tipos de terceiros e do processo do FFmpeg que os pacotes de mídia usam por dentro
  private static readonly string[] Proibidos = ["ImageMagick", "System.Diagnostics.Process"];

  // Assemblies dos pacotes de mídia
  public static TheoryData<string> Assemblies() =>
  [
    typeof(IImageProcessor).Assembly.GetName().Name!,
    typeof(Tooark.Media.Video.Interfaces.IVideoProcessor).Assembly.GetName().Name!,
  ];

  // Tipos citados por um tipo, com os argumentos genéricos e os elementos de vetor
  private static IEnumerable<Type> Expandir(Type tipo)
  {
    if (tipo.HasElementType)
    {
      return Expandir(tipo.GetElementType()!);
    }

    return tipo.IsGenericType ? [tipo, .. tipo.GetGenericArguments().SelectMany(Expandir)] : [tipo];
  }

  // Tipos citados pela superfície pública de um tipo visível
  private static IEnumerable<Type> Superficie(Type tipo)
  {
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    if (tipo.BaseType is { } baseType)
    {
      yield return baseType;
    }

    foreach (var interfaceType in tipo.GetInterfaces())
    {
      yield return interfaceType;
    }

    foreach (var membro in tipo.GetMembers(Flags))
    {
      switch (membro)
      {
        case FieldInfo campo:
          yield return campo.FieldType;
          break;

        case PropertyInfo propriedade:
          yield return propriedade.PropertyType;
          break;

        case MethodBase metodo:
          if (metodo is MethodInfo info)
          {
            yield return info.ReturnType;
          }

          foreach (var parametro in metodo.GetParameters())
          {
            yield return parametro.ParameterType;
          }

          break;

        case EventInfo evento:
          yield return evento.EventHandlerType!;
          break;
      }
    }
  }

  // Nenhum tipo de terceiro na superfície pública
  [Theory]
  [MemberData(nameof(Assemblies))]
  public void PublicSurface_ShouldNotExposeThirdPartyTypes(string assembly)
  {
    // Arrange
    var tipos = Assembly.Load(assembly).GetExportedTypes();

    // Act
    var expostos = tipos
      .SelectMany(tipo => Superficie(tipo).SelectMany(Expandir).Select(citado => $"{tipo.FullName} -> {citado.FullName}"))
      .Where(par => Proibidos.Any(prefixo => par.Contains($"-> {prefixo}", StringComparison.Ordinal)))
      .Distinct()
      .ToList();

    // Assert
    Assert.Empty(expostos);
  }
}

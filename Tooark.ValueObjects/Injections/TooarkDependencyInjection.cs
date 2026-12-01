using Microsoft.Extensions.DependencyInjection;
using Tooark.Extensions.Injections;

namespace Tooark.ValueObjects.Injections;

/// <summary>
/// Classe de extensão para adicionar os value objects ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona os serviços do Tooark.Extensions ao container de injeção de dependência.
  /// </summary>
  /// <remarks>
  /// Apenas chama <c>AddTooarkExtensions</c>, que registra o localizador de strings baseado em arquivos JSON.
  /// Os objetos de valor não dependem deste registro: eles guardam a chave da mensagem, e quem traduz é a
  /// camada que monta a resposta.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <returns>A coleção de serviços com os serviços do Tooark.Extensions adicionados.</returns>
  public static IServiceCollection AddTooarkValueObjects(this IServiceCollection services)
  {
    // Adiciona as dependências do Extensions
    services.AddTooarkExtensions();

    // Retorna os serviços
    return services;
  }
}

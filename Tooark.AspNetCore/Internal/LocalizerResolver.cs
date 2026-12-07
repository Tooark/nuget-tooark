using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Tooark.Extensions;

namespace Tooark.AspNetCore.Internal;

/// <summary>
/// Escolha do localizador que traduz as mensagens do Problem Details e das conversões de validação.
/// </summary>
/// <remarks>
/// O <see cref="IStringLocalizer"/> registrado pela aplicação vence; sem registro, vale o localizador JSON do
/// <c>Tooark.Extensions</c>. Uma instância dele atende o pacote inteiro: as traduções ficam em memória por processo, e a
/// instância não guarda estado.
/// </remarks>
internal static class LocalizerResolver
{
  #region Properties

  /// <summary>
  /// Localizador JSON do <c>Tooark.Extensions</c>, que traduz no idioma do fluxo de execução.
  /// </summary>
  internal static IStringLocalizer Default { get; } = new JsonStringLocalizerExtension();

  #endregion

  #region Methods

  /// <summary>
  /// Devolve o localizador do container da requisição, ou o <see cref="Default"/> quando o container não tem um.
  /// </summary>
  /// <param name="httpContext">Contexto da requisição.</param>
  /// <returns>O localizador da aplicação, ou o padrão.</returns>
  internal static IStringLocalizer Resolve(HttpContext httpContext) =>
    httpContext.RequestServices?.GetService<IStringLocalizer>() ?? Default;

  #endregion
}

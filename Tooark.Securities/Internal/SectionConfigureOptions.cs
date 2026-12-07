using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Tooark.Securities.Internal;

/// <summary>
/// Configuração das opções a partir de uma seção, com a leitura estrita do Tooark.
/// </summary>
/// <remarks>
/// Registrada uma única vez por seção e configuração, mesmo quando mais de um método lê a mesma seção
/// (<c>AddTooarkSecurities</c> seguido de <c>AddTooarkJwtBearer</c>): o binder acrescenta itens em arrays, e uma
/// segunda leitura repetiria os valores de <c>Issuers</c> e <c>Audiences</c>.
/// </remarks>
/// <typeparam name="TOptions">Tipo das opções.</typeparam>
/// <param name="configuration">Configuração da aplicação (raiz).</param>
/// <param name="section">Caminho da seção.</param>
internal sealed class SectionConfigureOptions<TOptions>(IConfiguration configuration, string section) : IConfigureOptions<TOptions>
  where TOptions : class
{
  /// <summary>
  /// Configuração da aplicação (raiz).
  /// </summary>
  public IConfiguration Configuration { get; } = configuration;

  /// <summary>
  /// Caminho da seção.
  /// </summary>
  public string Section { get; } = section;

  /// <summary>
  /// Lê a seção nas opções.
  /// </summary>
  /// <param name="options">Opções a configurar.</param>
  /// <exception cref="Tooark.Exceptions.TooarkException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada, ou um valor recusado pelas opções.</exception>
  public void Configure(TOptions options) => StrictConfiguration.Bind(Configuration, Section, options);
}

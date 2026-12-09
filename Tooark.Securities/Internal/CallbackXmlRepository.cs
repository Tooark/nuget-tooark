using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Tooark.Securities.Internal;

/// <summary>
/// Repositório de chaves que delega a leitura e a gravação aos callbacks da aplicação.
/// </summary>
/// <param name="services">Provedor de serviços raiz, usado para criar um escopo por chamada.</param>
/// <param name="read">Callback de leitura de todas as chaves.</param>
/// <param name="write">Callback de gravação de uma chave nova.</param>
internal sealed class CallbackXmlRepository(
  IServiceProvider services,
  Func<IServiceProvider, Task<IEnumerable<string>>> read,
  Func<IServiceProvider, string, string, Task> write
) : IXmlRepository
{
  /// <summary>
  /// Lê todas as chaves pelo callback de leitura.
  /// </summary>
  /// <returns>Elementos XML das chaves gravadas.</returns>
  public IReadOnlyCollection<XElement> GetAllElements()
  {
    var keys = Run(read);

    return [.. keys.Select(key => XElement.Parse(key))];
  }

  /// <summary>
  /// Grava uma chave nova pelo callback de gravação.
  /// </summary>
  /// <param name="element">Elemento XML da chave, já cifrado quando há certificado configurado.</param>
  /// <param name="friendlyName">Nome único da chave (<c>key-{guid}</c>).</param>
  public void StoreElement(XElement element, string friendlyName)
  {
    var xml = element.ToString(SaveOptions.DisableFormatting);

    Run(async provider =>
    {
      await write(provider, friendlyName, xml).ConfigureAwait(false);

      return true;
    });
  }

  /// <summary>
  /// Executa um callback num escopo próprio e aguarda o resultado.
  /// </summary>
  /// <remarks>
  /// O <see cref="IXmlRepository"/> é síncrono. A tarefa roda no pool de threads para que a espera não trave num
  /// contexto de sincronização da aplicação, e cada chamada ganha um escopo para os serviços com escopo.
  /// </remarks>
  /// <typeparam name="T">Tipo do resultado do callback.</typeparam>
  /// <param name="callback">Callback a executar.</param>
  /// <returns>Resultado do callback.</returns>
  private T Run<T>(Func<IServiceProvider, Task<T>> callback) =>
    Task.Run(async () =>
    {
      // O descarte do escopo também é aguardado sem voltar ao contexto de sincronização
      var scope = services.CreateAsyncScope();
      await using var _ = scope.ConfigureAwait(false);

      return await callback(scope.ServiceProvider).ConfigureAwait(false);
    }).GetAwaiter().GetResult();
}

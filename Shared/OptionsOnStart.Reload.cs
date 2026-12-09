using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Tooark.Shared;

// Recarga conferida: parte do OptionsOnStart linkada só pelo pacote que a usa (Tooark.AspNetCore, nas opções do Problem
// Details), junto com OptionsOnStart.cs e OptionsOnStart.Freeze.cs
internal static partial class OptionsOnStart
{
  #region Methods

  /// <summary>
  /// Faz as opções do tipo acompanharem a recarga, conferindo cada valor novo e mantendo o último conferido quando o
  /// novo falha.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Chame antes de <see cref="Validate{TOptions}"/>, que registra a conferência e, com a fábrica já trocada aqui, não
  /// congela. Troca a fábrica de opções do tipo por uma que monta o valor de novo a cada pedido, com as configurações e
  /// as conferências registradas, e guarda o último que passou. Uma montagem que falha, por um valor inválido, uma chave
  /// desconhecida na leitura estrita da seção ou um valor que o binder não converte, devolve o valor guardado e chama o
  /// <paramref name="reloadRejected"/>; assim, a recarga nunca lança a exceção dentro do aviso de mudança da
  /// configuração. Sem valor guardado, como no início da aplicação, a falha segue: o host não sobe.
  /// </para>
  /// <para>
  /// O aviso sai uma vez por falha: o <c>IOptionsSnapshot</c> monta as opções de novo a cada escopo, e a mesma falha não
  /// é avisada a cada requisição. Um valor que passa zera o aviso. Chamar de novo para o mesmo tipo não troca a fábrica
  /// outra vez, e a primeira troca vale, também diante de <see cref="Freeze{TOptions}"/>.
  /// </para>
  /// </remarks>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="reloadRejected">Recebe o container e a falha de cada valor novo descartado.</param>
  internal static void FollowReload<TOptions>(IServiceCollection services, Action<IServiceProvider, Exception> reloadRejected)
    where TOptions : class
  {
    if (!ReplaceFactory<TOptions>(services))
    {
      return;
    }

    // Por fábrica: cada container guarda o próprio último valor
    services.AddSingleton<IOptionsFactory<TOptions>>(provider =>
      new ReloadFactory<TOptions>(Inner<TOptions>(provider), exception => reloadRejected(provider, exception)));
  }

  #endregion

  #region Types

  /// <summary>
  /// Fábrica de opções que monta e confere cada valor novo e mantém o último conferido quando o novo falha.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções.</typeparam>
  /// <param name="inner">A fábrica padrão, com as configurações e as conferências registradas.</param>
  /// <param name="rejected">Recebe a falha de cada valor novo descartado, uma vez por falha.</param>
  private sealed class ReloadFactory<TOptions>(IOptionsFactory<TOptions> inner, Action<Exception> rejected) : IOptionsFactory<TOptions>
    where TOptions : class
  {
    /// <summary>
    /// Último valor montado e conferido, por nome.
    /// </summary>
    private readonly ConcurrentDictionary<string, TOptions> _values = new(StringComparer.Ordinal);

    /// <summary>
    /// Mensagem da última falha avisada, por nome.
    /// </summary>
    private readonly ConcurrentDictionary<string, string> _rejected = new(StringComparer.Ordinal);

    /// <summary>
    /// Monta e confere o valor do nome, ou devolve o último conferido quando a montagem falha.
    /// </summary>
    /// <param name="name">Nome das opções.</param>
    /// <returns>O valor novo, quando passa, ou o último conferido.</returns>
    public TOptions Create(string name)
    {
      try
      {
        var value = inner.Create(name);

        _values[name] = value;
        _rejected.TryRemove(name, out _);

        return value;
      }
      catch (Exception exception) when (_values.TryGetValue(name, out var current))
      {
        // A mesma falha só é avisada uma vez: o IOptionsSnapshot monta de novo a cada escopo
        if (!_rejected.TryGetValue(name, out var last) || !string.Equals(last, exception.Message, StringComparison.Ordinal))
        {
          _rejected[name] = exception.Message;
          rejected(exception);
        }

        return current;
      }
    }
  }

  #endregion
}

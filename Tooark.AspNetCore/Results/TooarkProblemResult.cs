using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Tooark.AspNetCore.ExceptionHandling;
using Tooark.AspNetCore.Internal;
using Tooark.Notifications;

namespace Tooark.AspNetCore.Results;

/// <summary>
/// Resultado de minimal API que escreve um <see cref="ProblemDetails"/> do Tooark.
/// </summary>
/// <remarks>
/// Completa o <c>instance</c> com o caminho da requisição no momento da execução, quando ele ainda não foi
/// informado, e delega a escrita ao <c>TypedResults.Problem</c>, que aplica o <c>type</c> padrão do status e as
/// opções de JSON da aplicação. Na execução, traduz as mensagens com o <see cref="IStringLocalizer"/> da aplicação,
/// quando ela registra um, como o <c>TooarkExceptionHandler</c>: o corpo é o mesmo que o manipulador escreve.
/// </remarks>
/// <param name="statusCode">Status da resposta.</param>
/// <param name="notifications">Itens da resposta, ainda sem tradução.</param>
/// <param name="defaultLocalizer">Localizador usado antes da execução e quando a aplicação não registra um.</param>
internal sealed class TooarkProblemResult(int statusCode, IReadOnlyList<NotificationItem> notifications, IStringLocalizer defaultLocalizer)
  : IResult, IStatusCodeHttpResult, IContentTypeHttpResult, IValueHttpResult, IValueHttpResult<ProblemDetails>
{
  #region Properties

  /// <summary>
  /// Problem Details que será escrito na resposta: antes da execução, traduzido pelo localizador padrão.
  /// </summary>
  public ProblemDetails ProblemDetails { get; private set; } =
    TooarkProblemDetailsBuilder.Build(statusCode, notifications, defaultLocalizer, instance: null);

  /// <inheritdoc />
  public int? StatusCode => ProblemDetails.Status;

  /// <inheritdoc />
  public string ContentType => "application/problem+json";

  /// <inheritdoc />
  object? IValueHttpResult.Value => ProblemDetails;

  /// <inheritdoc />
  ProblemDetails? IValueHttpResult<ProblemDetails>.Value => ProblemDetails;

  #endregion

  #region Methods

  /// <inheritdoc />
  public Task ExecuteAsync(HttpContext httpContext)
  {
    ArgumentNullException.ThrowIfNull(httpContext);

    // O localizador da aplicação, quando registrado, traduz como no manipulador; o instance e as extensões que quem
    // chamou acrescentou ficam. Sem registro, o localizador é o mesmo que já traduziu, e nada muda
    var localizer = LocalizerResolver.Resolve(httpContext);

    if (!ReferenceEquals(localizer, defaultLocalizer))
    {
      var translated = TooarkProblemDetailsBuilder.Build(statusCode, notifications, localizer, ProblemDetails.Instance);

      foreach (var (key, value) in ProblemDetails.Extensions)
      {
        translated.Extensions.TryAdd(key, value);
      }

      ProblemDetails = translated;
    }

    // O caminho só é conhecido na execução; um instance já informado é respeitado
    if (string.IsNullOrEmpty(ProblemDetails.Instance) && httpContext.Request.Path.HasValue)
    {
      ProblemDetails.Instance = httpContext.Request.Path;
    }

    return TypedResults.Problem(ProblemDetails).ExecuteAsync(httpContext);
  }

  #endregion
}

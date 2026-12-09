using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.AspNetCore.Tenancy;
using Tooark.Exceptions;

namespace Tooark.AspNetCore.Internal;

/// <summary>
/// Middleware que resolve o tenant do usuário autenticado uma vez por requisição e o guarda no
/// <see cref="TenantContext"/> do escopo.
/// </summary>
/// <param name="next">O próximo middleware do pipeline.</param>
/// <param name="options">As opções da resolução do tenant.</param>
internal sealed class TenantResolutionMiddleware(RequestDelegate next, IOptions<TooarkTenantOptions> options)
{
  /// <summary>
  /// Resolve o tenant da requisição e segue para o próximo middleware.
  /// </summary>
  /// <param name="context">O contexto HTTP da requisição.</param>
  /// <returns>A tarefa do restante do pipeline.</returns>
  /// <exception cref="InternalServerErrorException">Quando a resolução do tenant não foi registrada.</exception>
  public async Task InvokeAsync(HttpContext context)
  {
    // O UseTooarkTenant já confere o registro no startup; a conferência aqui cobre o container que não sabe dizer
    // de antemão se um serviço está registrado
    var tenant = context.RequestServices.GetService<TenantContext>()
      ?? throw new InternalServerErrorException("Tenant.ResolutionNotRegistered");

    tenant.SetTenantId(await ResolveAsync(context).ConfigureAwait(false));

    await next(context).ConfigureAwait(false);
  }

  /// <summary>
  /// Lê a claim do tenant nas identidades autenticadas e a mapeia para o identificador interno.
  /// </summary>
  /// <param name="context">O contexto HTTP da requisição.</param>
  /// <returns>O tenant da requisição, ou <c>null</c> quando não há tenant.</returns>
  private async ValueTask<Guid?> ResolveAsync(HttpContext context)
  {
    var claimType = options.Value.ClaimType;

    // Só as identidades autenticadas contam: uma identidade anônima com a claim não define o tenant. Valores
    // diferentes da claim deixam o tenant ambíguo, e a requisição fica sem tenant em vez de escolher um deles.
    var values = context.User.Identities
      .Where(identity => identity.IsAuthenticated)
      .SelectMany(identity => identity.FindAll(claimType))
      .Select(claim => claim.Value.Trim())
      .Where(value => value.Length > 0)
      .Distinct(StringComparer.Ordinal)
      .Take(2)
      .ToList();

    if (values.Count != 1)
    {
      return null;
    }

    // Resolvido só quando há o que mapear: a requisição anônima não cria o resolvedor nem as dependências dele
    var resolver = context.RequestServices.GetRequiredService<ITenantResolver>();

    return await resolver.ResolveAsync(values[0], context.RequestAborted).ConfigureAwait(false);
  }
}

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Tooark.AspNetCore.Internal;
using Tooark.AspNetCore.Tenancy;
using Tooark.Exceptions;

namespace Tooark.AspNetCore.Middlewares;

/// <summary>
/// Classe com as extensões que adicionam os middlewares do Tooark ao pipeline.
/// </summary>
public static class TooarkApplicationBuilderExtensions
{
  /// <summary>
  /// Adiciona o middleware que resolve o tenant do usuário autenticado, uma vez por requisição.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Chame depois do <c>UseAuthentication()</c>, que é quem preenche o usuário, e antes do <c>UseAuthorization()</c> e
  /// dos endpoints. O middleware lê a claim de <see cref="TooarkTenantOptions.ClaimType"/> nas identidades autenticadas,
  /// mapeia o valor com o <see cref="ITenantResolver"/> e guarda o resultado no <see cref="TenantContext"/> do escopo,
  /// que é o <c>ITenantProvider</c> da requisição.
  /// </para>
  /// <para>
  /// Requisição sem usuário autenticado, usuário sem a claim, com valores diferentes dela ou com um identificador que o
  /// resolvedor não reconhece ficam sem tenant: as consultas às entidades com tenant não devolvem nada e a inclusão de
  /// uma entidade com tenant falha. O middleware não responde 401 nem 403; quem decide se a rota exige tenant é a
  /// autorização da aplicação.
  /// </para>
  /// </remarks>
  /// <param name="app">O construtor do pipeline.</param>
  /// <returns>O construtor do pipeline, com o middleware adicionado.</returns>
  /// <exception cref="ArgumentNullException">Quando o construtor do pipeline é nulo.</exception>
  /// <exception cref="InternalServerErrorException">Quando a resolução do tenant não foi registrada com <c>AddTooarkTenant</c>.</exception>
  public static IApplicationBuilder UseTooarkTenant(this IApplicationBuilder app)
  {
    ArgumentNullException.ThrowIfNull(app);

    // Sem o registro, o erro só apareceria na primeira requisição, e com a mensagem do container
    if (app.ApplicationServices.GetService<IServiceProviderIsService>() is { } services && !services.IsService(typeof(TenantContext)))
    {
      throw new InternalServerErrorException("Tenant.ResolutionNotRegistered");
    }

    return app.UseMiddleware<TenantResolutionMiddleware>();
  }
}

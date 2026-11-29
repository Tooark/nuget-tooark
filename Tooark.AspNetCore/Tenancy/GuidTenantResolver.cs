namespace Tooark.AspNetCore.Tenancy;

/// <summary>
/// Resolvedor padrão do tenant: aceita o identificador externo quando ele já é um GUID.
/// </summary>
/// <remarks>
/// A leitura é a do <see cref="Guid.TryParse(string?, out Guid)"/>, que aceita o GUID com ou sem hífens, entre chaves
/// ou entre parênteses. Um valor que não é GUID, como a organização <c>org_abc123</c> do Auth0, e o
/// <see cref="Guid.Empty"/> ficam sem tenant: para mapeá-los, implemente o <see cref="ITenantResolver"/>.
/// </remarks>
public sealed class GuidTenantResolver : ITenantResolver
{
  /// <inheritdoc/>
  public ValueTask<Guid?> ResolveAsync(string externalTenantId, CancellationToken cancellationToken = default) =>
    ValueTask.FromResult<Guid?>(Guid.TryParse(externalTenantId, out var tenantId) && tenantId != Guid.Empty ? tenantId : null);
}

using Microsoft.IdentityModel.Tokens;
using Tooark.Exceptions;
using Tooark.Securities.OpenId.Internal;

namespace Tooark.Securities.OpenId.Options;

/// <summary>
/// Classe que representa as opções de configuração do preset de SSO com Microsoft Entra ID.
/// </summary>
/// <remarks>
/// O preset deriva a <see cref="OpenIdOptions.Authority"/> do tenant (<c>{Instance}{TenantId}/v2.0</c>), aceita
/// os emissores v1 e v2 do tenant e os destinatários <c>{ClientId}</c> e <c>api://{ClientId}</c>, e usa
/// <c>preferred_username</c> como nome do usuário e <c>roles</c> (app roles) como papel. Usa apenas o handler
/// nativo do ASP.NET Core; recursos que exigem o SDK do provedor (Graph, cache de token distribuído,
/// on-behalf-of) ficam fora do escopo deste pacote.
/// </remarks>
public class EntraOptions : OpenIdOptions
{
  #region Constants

  /// <summary>
  /// Nome padrão do provedor: subseção <c>OpenId:Entra</c> e esquema de autenticação <c>Entra</c>.
  /// </summary>
  public const string DefaultName = "Entra";

  /// <summary>
  /// Instância padrão do Entra ID (nuvem pública).
  /// </summary>
  public const string DefaultInstance = "https://login.microsoftonline.com/";

  /// <summary>
  /// Emissor dos tokens v1 do Entra ID na nuvem pública. O tenant é sempre o GUID, nunca o domínio.
  /// </summary>
  public const string V1IssuerInstance = "https://sts.windows.net/";

  /// <summary>
  /// Claim usada como nome do usuário no Entra ID: o UPN ou e-mail de login.
  /// </summary>
  public const string PreferredUsernameClaimType = "preferred_username";

  /// <summary>
  /// Claim com o identificador (GUID) do tenant que emitiu o token.
  /// </summary>
  /// <remarks>
  /// É a chave para decidir, na aplicação, quais organizações têm conta quando <see cref="AllowAnyTenant"/> está
  /// ligado.
  /// </remarks>
  public const string TenantIdClaimType = "tid";

  /// <summary>
  /// Tenant das contas pessoais da Microsoft (Outlook.com, Xbox, Skype): o único aceito com <c>consumers</c> e
  /// recusado com <c>organizations</c> quando <see cref="AllowAnyTenant"/> está ligado.
  /// </summary>
  public const string ConsumersTenantId = "9188040d-6c67-4c5b-b112-36a304b66dad";

  /// <summary>
  /// Apelidos de tenant que aceitam contas de vários tenants (<c>common</c>, <c>organizations</c> e <c>consumers</c>).
  /// </summary>
  /// <remarks>
  /// Com esses apelidos o documento de descoberta publica um emissor com o marcador <c>{tenantid}</c>, que nunca
  /// confere com o emissor real do token — por isso exigem <see cref="OpenIdOptions.ValidIssuers"/> explícitos,
  /// <see cref="AllowedTenants"/> ou <see cref="AllowAnyTenant"/>.
  /// </remarks>
  public static readonly string[] MultiTenantAliases = ["common", "organizations", "consumers"];

  #endregion

  #region Private Properties

  /// <summary>
  /// Instância do Entra ID, sempre terminada em "/".
  /// </summary>
  private string _instance = DefaultInstance;

  /// <summary>
  /// Tenant, sem espaços nas pontas.
  /// </summary>
  private string? _tenantId;

  #endregion

  #region Constructors

  /// <summary>
  /// Construtor com os padrões do Entra ID.
  /// </summary>
  public EntraOptions()
  {
    DisplayName = "Microsoft Entra ID";
    NameClaimType = PreferredUsernameClaimType;
  }

  #endregion

  #region Properties

  /// <summary>
  /// Instância do Entra ID. Padrão: <see cref="DefaultInstance"/>.
  /// </summary>
  /// <remarks>
  /// Troque apenas para nuvens soberanas (ex.: <c>https://login.microsoftonline.us/</c>). A barra final é
  /// garantida ao atribuir.
  /// </remarks>
  public string Instance
  {
    get => _instance;
    set => _instance = value?.Trim() is { Length: > 0 } instance
      ? (instance.EndsWith('/') ? instance : $"{instance}/")
      : DefaultInstance;
  }

  /// <summary>
  /// Tenant do Entra ID: GUID ou domínio (ex.: <c>contoso.onmicrosoft.com</c>). Padrão: nenhum (obrigatório).
  /// </summary>
  /// <remarks>
  /// Os apelidos <c>common</c>, <c>organizations</c> e <c>consumers</c> são aceitos, mas exigem uma de três saídas:
  /// <see cref="OpenIdOptions.ValidIssuers"/> com os emissores dos tenants permitidos, <see cref="AllowedTenants"/>
  /// com os GUIDs deles, ou <see cref="AllowAnyTenant"/>.
  /// </remarks>
  public string? TenantId
  {
    get => _tenantId;
    set => _tenantId = value?.Trim();
  }

  /// <summary>
  /// Aceita tokens de qualquer tenant com um apelido multi-tenant, sem listar
  /// <see cref="OpenIdOptions.ValidIssuers"/>. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Para uma aplicação SaaS aberta a qualquer organização. Ligado, com <see cref="TenantId"/> igual a
  /// <c>common</c>, <c>organizations</c> ou <c>consumers</c>, o pacote confere o emissor de cada token contra o
  /// tenant que o próprio token declara (claim <c>tid</c>, que precisa ser um GUID), nos handlers interativo e de
  /// API. São aceitos, por igualdade exata:
  /// </para>
  /// <list type="bullet">
  /// <item><description><c>{Instance}{tid}/v2.0</c>, o emissor dos tokens v2;</description></item>
  /// <item><description><c>https://sts.windows.net/{tid}/</c>, o emissor dos tokens v1, apenas na nuvem pública.</description></item>
  /// </list>
  /// <para>O apelido restringe o tipo de conta:</para>
  /// <list type="bullet">
  /// <item><description><c>common</c> aceita qualquer tenant;</description></item>
  /// <item><description><c>organizations</c> recusa as contas pessoais (<see cref="ConsumersTenantId"/>);</description></item>
  /// <item><description><c>consumers</c> aceita só as contas pessoais.</description></item>
  /// </list>
  /// <para>
  /// A chave que assinou o token também é conferida, como faz o <c>EnableAadSigningKeyIssuerValidation</c> do
  /// <c>Microsoft.IdentityModel.Validators</c>. O JWKS do Entra publica o emissor de cada chave (propriedade
  /// <c>issuer</c>, com o marcador <c>{tenantid}</c> nas chaves compartilhadas); o token é recusado
  /// (<c>OpenId.Entra.SigningKey.Invalid</c>) quando esse emissor, com o marcador trocado pelo <c>tid</c> do token,
  /// não é o emissor do token. Assim, uma chave exclusiva de um tenant, como as das contas pessoais, não assina por
  /// outro. A chave sem <c>issuer</c> no JWKS passa sem essa conferência. O emissor da chave também é aceito
  /// quando é igual ao emissor do documento de descoberta, com o marcador trocado: isso cobre o token v1
  /// (<c>https://sts.windows.net/{tid}/</c>), cujo emissor nenhuma chave do JWKS v2 publica. A conferência roda
  /// mesmo com <c>ValidateIssuerSigningKey</c> desligado.
  /// </para>
  /// <para>
  /// "Qualquer tenant" é só autenticação: prova que o token é legítimo e veio do Entra ID. Quais tenants têm conta
  /// na aplicação continua sendo autorização, pela claim <see cref="TenantIdClaimType"/> — numa política de
  /// autorização que confira o <c>tid</c> contra o cadastro de clientes, ou no <c>OnTokenValidated</c>.
  /// </para>
  /// <para>
  /// Não combina com <see cref="OpenIdOptions.ValidIssuers"/>, com <see cref="AllowedTenants"/> nem com um tenant
  /// específico (GUID ou domínio): as três combinações falham no startup. O validador de emissor vai para <c>TokenValidationParameters.IssuerValidator</c>
  /// antes de <see cref="OpenIdOptions.ConfigureOpenIdConnect"/> e <see cref="OpenIdOptions.ConfigureJwtBearer"/>,
  /// que podem substituí-lo. A conferência da chave vai para
  /// <c>TokenValidationParameters.IssuerSigningKeyValidatorUsingConfiguration</c> depois deles e compõe com o que o
  /// callback deixar nessa propriedade ou em <c>IssuerSigningKeyValidator</c>: ela roda primeiro, e o validador do
  /// consumidor em seguida.
  /// </para>
  /// </remarks>
  public bool AllowAnyTenant { get; set; } = false;

  /// <summary>
  /// GUIDs dos tenants aceitos com um apelido multi-tenant: uma lista fechada de organizações, sem listar
  /// <see cref="OpenIdOptions.ValidIssuers"/>. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Informada, com <see cref="TenantId"/> igual a <c>common</c>, <c>organizations</c> ou <c>consumers</c>, o pacote
  /// lê o tenant do próprio token (claim <c>tid</c>, que precisa ser um GUID) e recusa o token
  /// (<c>OpenId.Entra.Tenant.NotAllowed</c>) quando o tenant não está na lista. Depois valem as mesmas conferências
  /// de <see cref="AllowAnyTenant"/>: a regra do apelido (com <c>organizations</c>, as contas pessoais são recusadas
  /// mesmo se listadas), a igualdade exata do emissor com <c>{Instance}{tid}/v2.0</c> ou, na nuvem pública, com
  /// <c>https://sts.windows.net/{tid}/</c>, e a conferência da chave que assinou o token. Um tenant cobre os
  /// emissores v1 e v2 de uma vez.
  /// </para>
  /// <para>
  /// Cada item é o GUID do tenant, no formato <c>11111111-2222-3333-4444-555555555555</c>, sem diferenciar
  /// maiúsculas. Um item em branco, repetido ou que não é GUID falha no startup
  /// (<c>Options.OpenId.Entra.AllowedTenantInvalid;{valor}</c>). A lista não combina com um tenant específico, com
  /// <see cref="OpenIdOptions.ValidIssuers"/> nem com <see cref="AllowAnyTenant"/>: com um apelido multi-tenant, a
  /// aplicação escolhe exatamente uma das três saídas. Uma lista vazia equivale a não informar.
  /// </para>
  /// <para>
  /// A lista é lida no registro: um cadastro de clientes que muda com a aplicação no ar continua sendo autorização
  /// pela claim <see cref="TenantIdClaimType"/>, com <see cref="AllowAnyTenant"/>.
  /// </para>
  /// </remarks>
  public string[]? AllowedTenants { get; set; }

  /// <summary>
  /// Endereço do emissor. Quando não informado, é derivado como <c>{Instance}{TenantId}/v2.0</c>.
  /// </summary>
  public override string? Authority
  {
    get => base.Authority ?? (string.IsNullOrWhiteSpace(TenantId) ? null : $"{Instance}{TenantId}/v2.0");
    set => base.Authority = value;
  }

  /// <summary>
  /// Indica se o tenant é um apelido multi-tenant (<see cref="MultiTenantAliases"/>).
  /// </summary>
  public bool IsMultiTenant => TenantId is not null && MultiTenantAliases.Contains(TenantId, StringComparer.OrdinalIgnoreCase);

  /// <summary>
  /// Indica se a lista de tenants aceitos foi informada (com ao menos um item).
  /// </summary>
  internal bool HasAllowedTenants => AllowedTenants is { Length: > 0 };

  /// <summary>
  /// Indica se o emissor é conferido contra o tenant do próprio token: com <see cref="AllowAnyTenant"/> ou
  /// <see cref="AllowedTenants"/>, e um apelido multi-tenant.
  /// </summary>
  private bool ValidatesTenantFromToken => (AllowAnyTenant || HasAllowedTenants) && IsMultiTenant;

  #endregion

  #region Resolve Methods

  /// <summary>
  /// Obtém os emissores efetivos: os configurados ou, para um tenant específico, os emissores v2 e v1 do tenant.
  /// </summary>
  /// <returns>Lista de emissores, ou nulo quando o tenant é multi-tenant sem emissores configurados.</returns>
  /// <remarks>
  /// O emissor v1 (<c>https://sts.windows.net/{tenant}/</c>) só é acrescentado na nuvem pública e só confere
  /// quando o tenant é informado como GUID. Ele cobre APIs cujo registro ainda emite tokens v1
  /// (<c>requestedAccessTokenVersion</c> nulo), o padrão de registros novos.
  /// </remarks>
  public override string[]? ResolveValidIssuers()
  {
    // O que o consumidor configurou tem prioridade
    if (ValidIssuers is { Length: > 0 })
    {
      return ValidIssuers;
    }

    // Sem tenant específico não há emissor a derivar
    if (string.IsNullOrWhiteSpace(TenantId) || IsMultiTenant)
    {
      return null;
    }

    // Emissor v2, o mesmo do documento de descoberta
    var issuers = new List<string> { $"{Instance}{TenantId}/v2.0" };

    // Emissor v1, apenas na nuvem pública
    if (string.Equals(Instance, DefaultInstance, StringComparison.OrdinalIgnoreCase))
    {
      issuers.Add($"{V1IssuerInstance}{TenantId}/");
    }

    return [.. issuers];
  }

  /// <summary>
  /// Obtém os destinatários efetivos: os configurados ou <c>{ClientId}</c> e <c>api://{ClientId}</c>.
  /// </summary>
  /// <returns>Lista de destinatários aceitos na validação do token pelo handler de API.</returns>
  /// <remarks>
  /// Tokens v2 trazem <c>aud</c> igual ao ClientId; tokens v1 trazem o Application ID URI, cujo padrão é
  /// <c>api://{ClientId}</c>. Um Application ID URI personalizado precisa ser informado em
  /// <see cref="OpenIdOptions.ValidAudiences"/>.
  /// </remarks>
  public override string[] ResolveValidAudiences() => ValidAudiences is { Length: > 0 }
    ? ValidAudiences
    : [ClientId!, $"api://{ClientId}"];

  /// <summary>
  /// Obtém o validador de emissor: com <see cref="AllowAnyTenant"/> ou <see cref="AllowedTenants"/>, e um apelido
  /// multi-tenant, o que confere o emissor contra o tenant do próprio token.
  /// </summary>
  /// <returns>Validador pelo tenant do token, ou nulo para validar pela lista de emissores.</returns>
  /// <remarks>
  /// Com <see cref="AllowedTenants"/>, o validador recebe só os itens que são GUID: sem a validação do startup, um
  /// item inválido fica de fora, e uma lista sem nenhum GUID recusa todos os tokens.
  /// </remarks>
  public override IssuerValidator? ResolveIssuerValidator() => ValidatesTenantFromToken
    ? EntraIssuerValidator.Create(Instance, TenantId!, HasAllowedTenants ? ParseAllowedTenants() : null)
    : base.ResolveIssuerValidator();

  /// <summary>
  /// Liga, com <see cref="AllowAnyTenant"/> ou <see cref="AllowedTenants"/>, e um apelido multi-tenant, a
  /// conferência do emissor da chave que assinou o token, nos dois handlers.
  /// </summary>
  /// <param name="parameters">Parâmetros de validação do handler, depois do callback do consumidor.</param>
  internal override void ComposeTokenValidation(TokenValidationParameters parameters)
  {
    if (ValidatesTenantFromToken)
    {
      EntraSigningKeyValidator.Apply(parameters);
    }
  }

  /// <summary>
  /// Converte um item de <see cref="AllowedTenants"/> para GUID.
  /// </summary>
  /// <param name="value">Item da lista.</param>
  /// <param name="tenant">GUID do tenant, quando o item é válido.</param>
  /// <returns>Verdadeiro quando o item é um GUID no formato <c>D</c>, sem espaços nas pontas.</returns>
  private static bool TryParseTenant(string? value, out Guid tenant) =>
    Guid.TryParseExact(value?.Trim(), "D", out tenant);

  /// <summary>
  /// Obtém o conjunto dos tenants aceitos, só com os itens que são GUID.
  /// </summary>
  /// <returns>Conjunto, vazio quando nenhum item é GUID.</returns>
  private HashSet<Guid> ParseAllowedTenants()
  {
    var tenants = new HashSet<Guid>();

    foreach (var value in AllowedTenants!)
    {
      if (TryParseTenant(value, out var tenant))
      {
        tenants.Add(tenant);
      }
    }

    return tenants;
  }

  #endregion

  #region Client Secret

  /// <inheritdoc/>
  internal override bool RequiresClientSecret => true;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções do preset, além das validações comuns de <see cref="OpenIdOptions.Validate"/>.
  /// </summary>
  /// <param name="interactive">Indica se as opções alimentam o handler interativo (true) ou o de API (false).</param>
  /// <exception cref="InternalServerErrorException">Quando <see cref="TenantId"/> não está configurado.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="Instance"/> não é uma URL HTTPS absoluta.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="AllowAnyTenant"/> está ligado com um tenant específico.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="AllowAnyTenant"/> está ligado junto com <see cref="OpenIdOptions.ValidIssuers"/>.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="AllowedTenants"/> é informada com um tenant específico.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="AllowedTenants"/> é informada junto com <see cref="AllowAnyTenant"/> ou <see cref="OpenIdOptions.ValidIssuers"/>.</exception>
  /// <exception cref="InternalServerErrorException">Quando um item de <see cref="AllowedTenants"/> está em branco, é repetido ou não é GUID.</exception>
  /// <exception cref="InternalServerErrorException">Quando o tenant é multi-tenant sem <see cref="OpenIdOptions.ValidIssuers"/>, <see cref="AllowedTenants"/> nem <see cref="AllowAnyTenant"/>.</exception>
  /// <exception cref="InternalServerErrorException">Quando, no handler interativo, <see cref="OpenIdOptions.ClientSecret"/> não está configurado.</exception>
  public override void Validate(bool interactive)
  {
    // Sem tenant não há Authority a derivar — reportado antes da validação comum para a mensagem ser a certa
    if (string.IsNullOrWhiteSpace(TenantId))
    {
      throw new InternalServerErrorException("Options.OpenId.Entra.TenantIdNotConfigured");
    }

    // A instância compõe a Authority, então precisa ser válida por si só
    if (!OptionsGuard.IsHttpUrl(Instance, requireHttps: true, out _))
    {
      throw new InternalServerErrorException($"Options.OpenId.Entra.Instance.Invalid;{Instance}");
    }

    // Qualquer tenant só faz sentido com um apelido multi-tenant: um tenant específico já tem os emissores dele
    if (AllowAnyTenant && !IsMultiTenant)
    {
      throw new InternalServerErrorException($"Options.OpenId.Entra.AllowAnyTenantRequiresMultiTenant;{TenantId}");
    }

    // A lista de tenants também: um tenant específico já é uma lista de um
    if (HasAllowedTenants && !IsMultiTenant)
    {
      throw new InternalServerErrorException($"Options.OpenId.Entra.AllowedTenantsRequiresMultiTenant;{TenantId}");
    }

    // Com o validador, a lista de emissores deixaria de ser consultada sem aviso: a combinação é contraditória
    if (AllowAnyTenant && ValidIssuers is { Length: > 0 })
    {
      throw new InternalServerErrorException("Options.OpenId.Entra.AllowAnyTenantWithValidIssuers");
    }

    // "Qualquer tenant" junto com uma lista de tenants se contradiz
    if (HasAllowedTenants && AllowAnyTenant)
    {
      throw new InternalServerErrorException("Options.OpenId.Entra.AllowedTenantsWithAllowAnyTenant");
    }

    // Duas listas fechadas: uma deixaria de ser consultada sem aviso
    if (HasAllowedTenants && ValidIssuers is { Length: > 0 })
    {
      throw new InternalServerErrorException("Options.OpenId.Entra.AllowedTenantsWithValidIssuers");
    }

    // Cada item precisa ser um GUID, sem repetição: um erro de digitação deixaria um cliente de fora sem aviso
    if (HasAllowedTenants)
    {
      ValidateAllowedTenants();
    }

    // Multi-tenant sem uma das três saídas aceitaria... nada: o emissor do documento é um marcador
    if (IsMultiTenant && !AllowAnyTenant && !HasAllowedTenants && ValidIssuers is not { Length: > 0 })
    {
      throw new InternalServerErrorException($"Options.OpenId.Entra.MultiTenantRequiresValidIssuers;{TenantId}");
    }

    base.Validate(interactive);

    // O Entra não troca o código de uma aplicação web sem o segredo (AADSTS7000218)
    if (interactive && !ClientSecretCheckedOnStart && string.IsNullOrWhiteSpace(ClientSecret))
    {
      throw new InternalServerErrorException("Options.OpenId.ClientSecretNotConfigured");
    }
  }

  /// <summary>
  /// Valida cada item de <see cref="AllowedTenants"/>: GUID, sem repetição.
  /// </summary>
  /// <remarks>
  /// A repetição é conferida pelo valor do GUID, então o mesmo tenant em maiúsculas e em minúsculas conta como
  /// repetido.
  /// </remarks>
  /// <exception cref="InternalServerErrorException">Quando um item está em branco, é repetido ou não é GUID.</exception>
  private void ValidateAllowedTenants()
  {
    var seen = new HashSet<Guid>();

    foreach (var value in AllowedTenants!)
    {
      if (!TryParseTenant(value, out var tenant) || !seen.Add(tenant))
      {
        throw new InternalServerErrorException($"Options.OpenId.Entra.AllowedTenantInvalid;{value?.Trim()}");
      }
    }
  }

  #endregion
}

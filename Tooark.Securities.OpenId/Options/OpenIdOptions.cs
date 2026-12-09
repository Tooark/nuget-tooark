using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Tooark.Exceptions;

namespace Tooark.Securities.OpenId.Options;

/// <summary>
/// Classe que representa as opções de configuração de um provedor OpenID Connect.
/// </summary>
/// <remarks>
/// <para>
/// Cada provedor é lido da subseção <c>OpenId:{nome}</c> da configuração, e o nome também identifica o
/// esquema de autenticação registrado no ASP.NET Core. As mesmas opções alimentam o handler interativo
/// (<c>OpenIdConnect</c>, login pelo navegador) e o handler de API (<c>JwtBearer</c>, validação de token).
/// O pacote apenas configura os handlers nativos do ASP.NET Core: nenhum fluxo do protocolo é implementado aqui.
/// Para um provedor com convenções próprias, herde desta classe e sobrescreva os membros virtuais, como fazem
/// <see cref="EntraOptions"/> e <see cref="GoogleOptions"/>.
/// </para>
/// <para>
/// Estas opções só montam o handler no registro e não passam pelo sistema de options. Um <c>services.Configure</c> ou
/// <c>PostConfigure</c> delas, com ou sem nome, impede o host de subir com
/// <c>Options.OpenId.ConfigureNotRead;{tipo}</c>, e uma fonte de configuração adicionada depois do registro que muda a
/// subseção também, com <c>Options.OpenId.RegistrationOnly;{chave}</c>. Sem host, como numa aplicação de console que
/// monta o <c>ServiceProvider</c> por conta própria, as duas conferências rodam quando as opções do handler são
/// montadas, no primeiro login ou na primeira requisição autenticada, ou antes, com
/// <c>IStartupValidator.Validate()</c>. Para ajustar o handler depois do registro, use
/// <c>services.PostConfigure&lt;OpenIdConnectOptions&gt;</c> ou <c>&lt;JwtBearerOptions&gt;</c> com o nome do provedor.
/// </para>
/// </remarks>
public class OpenIdOptions
{
  #region Section

  /// <summary>
  /// Seção raiz de configuração dos provedores OpenID Connect. Cada provedor fica em <c>OpenId:{nome}</c>.
  /// </summary>
  public const string Section = "OpenId";

  #endregion

  #region Constants

  /// <summary>
  /// Escopo obrigatório do OpenID Connect, garantido em toda requisição de autorização.
  /// </summary>
  public const string OpenIdScope = "openid";

  /// <summary>
  /// Escopos padrão quando <see cref="Scopes"/> não é informado: <c>openid</c>, <c>profile</c> e <c>email</c>.
  /// </summary>
  public static readonly string[] DefaultScopes = ["openid", "profile", "email"];

  /// <summary>
  /// Claim padrão usada como nome do usuário (<c>User.Identity.Name</c>).
  /// </summary>
  public const string DefaultNameClaimType = "name";

  /// <summary>
  /// Claim padrão usada como papel do usuário (<c>User.IsInRole</c>).
  /// </summary>
  public const string DefaultRoleClaimType = "roles";

  /// <summary>
  /// Tolerância padrão de relógio, em segundos, na validação de expiração do token.
  /// </summary>
  public const int DefaultClockSkewSeconds = 300;

  /// <summary>
  /// Segmento dos caminhos de retorno derivados quando <see cref="Name"/> não foi definido.
  /// </summary>
  private const string UnnamedPathSegment = "oidc";

  #endregion

  #region Properties

  /// <summary>
  /// Nome do provedor: a subseção <c>OpenId:{nome}</c> e o esquema de autenticação. Definido pelo registro.
  /// </summary>
  /// <remarks>
  /// Os métodos de registro do pacote atribuem o nome recebido antes de ler a configuração, então ele já está
  /// disponível na ação <c>configure</c>. Não é lido da configuração. Compõe os caminhos de retorno derivados
  /// (<see cref="ResolveCallbackPath"/>, <see cref="ResolveSignedOutCallbackPath"/> e
  /// <see cref="ResolveRemoteSignOutPath"/>). Em opções criadas fora do registro fica nulo, e os caminhos
  /// derivados usam o segmento <c>oidc</c>.
  /// </remarks>
  public string? Name { get; internal set; }

  /// <summary>
  /// Indica se o handler interativo do provedor exige o <see cref="ClientSecret"/>. Falso no provedor genérico, que
  /// aceita o PKCE sem segredo; verdadeiro nos presets de Entra e Google.
  /// </summary>
  internal virtual bool RequiresClientSecret => false;

  /// <summary>
  /// Indica que o registro confere o <see cref="ClientSecret"/> no início da aplicação, nas opções finais do handler,
  /// e não em <see cref="Validate"/>.
  /// </summary>
  /// <remarks>
  /// O segredo pode chegar ao handler por um <c>services.PostConfigure&lt;OpenIdConnectOptions&gt;</c> com o nome do
  /// provedor, que o registro não enxerga. O <see cref="Validate"/> chamado fora do registro continua exigindo o
  /// segredo nos presets.
  /// </remarks>
  internal bool ClientSecretCheckedOnStart { get; set; }

  /// <summary>
  /// Nome de exibição do provedor, usado nas listas de provedores externos de login. Padrão: o nome do esquema.
  /// </summary>
  public string? DisplayName { get; set; }

  /// <summary>
  /// Endereço do emissor (issuer) do provedor. O documento de descoberta é lido de
  /// <c>{Authority}/.well-known/openid-configuration</c>. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Obrigatório no provedor genérico, salvo quando <see cref="MetadataAddress"/> é informado.
  /// Os presets derivam o valor quando ele não é informado.
  /// </remarks>
  public virtual string? Authority { get; set; }

  /// <summary>
  /// Endereço explícito do documento de descoberta, para provedores que não o publicam no caminho padrão.
  /// Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Informado, é dele que os handlers leem o documento. Com <see cref="RequireHttpsMetadata"/> ligado, um endereço
  /// com <c>http://</c> é rejeitado no startup.
  /// </remarks>
  public string? MetadataAddress { get; set; }

  /// <summary>
  /// Identificador da aplicação registrado no provedor. Padrão: nenhum (obrigatório).
  /// </summary>
  /// <remarks>
  /// Ausente, o registro falha com <c>Options.OpenId.ClientIdNotConfigured</c>. É o destinatário do <c>id_token</c>
  /// no handler interativo e, sem <see cref="ValidAudiences"/>, o destinatário aceito no handler de API (o preset
  /// do Entra soma <c>api://{ClientId}</c>).
  /// </remarks>
  public string? ClientId { get; set; }

  /// <summary>
  /// Segredo da aplicação registrado no provedor. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Usado apenas pelo handler interativo, na troca do código de autorização. No provedor genérico é opcional,
  /// para clientes públicos que dependem somente do PKCE; os presets de Entra e Google o exigem, porque esses
  /// provedores não trocam o código de uma aplicação web sem o segredo.
  /// </para>
  /// <para>
  /// Nos registros dos presets, o segredo é conferido no início da aplicação, nas opções finais do handler: além da
  /// seção e da ação, pode vir de um <c>services.PostConfigure&lt;OpenIdConnectOptions&gt;</c> com o nome do provedor,
  /// como um valor lido de um cofre. Sem ele, o host não sobe (<c>Options.OpenId.ClientSecretNotConfigured</c>); sem
  /// host, a falta aparece no primeiro login. Sem valor aqui, o handler fica com o segredo que já tiver.
  /// </para>
  /// </remarks>
  public string? ClientSecret { get; set; }

  /// <summary>
  /// Escopos solicitados ao provedor. Padrão: <see cref="DefaultScopes"/>.
  /// </summary>
  /// <remarks>
  /// O escopo <c>openid</c> é sempre incluído, mesmo quando omitido aqui. Use <see cref="ResolveScopes"/>
  /// para obter a lista efetiva.
  /// </remarks>
  public string[]? Scopes { get; set; }

  /// <summary>
  /// Indica se o handler interativo usa PKCE na troca do código de autorização. Padrão: true.
  /// </summary>
  /// <remarks>
  /// O fluxo é sempre <c>code</c> (authorization code); PKCE é a proteção recomendada pelo OAuth 2.1 e
  /// deve ficar desligado apenas para provedores que ainda não o suportam.
  /// </remarks>
  public bool UsePkce { get; set; } = true;

  /// <summary>
  /// Caminho em que o provedor devolve o código de autorização. Padrão: <c>/signin-{nome}</c>, com o nome do
  /// provedor em minúsculas (ex.: <c>/signin-entra</c>).
  /// </summary>
  /// <remarks>
  /// Deve ser registrado no provedor como redirect URI, na forma <c>https://{host}{CallbackPath}</c>. Um valor
  /// informado vence o padrão. Cada provedor responde no próprio caminho: o registro falha quando dois provedores
  /// do pacote usariam o mesmo. Use <see cref="ResolveCallbackPath"/> para obter o caminho efetivo.
  /// </remarks>
  public string? CallbackPath { get; set; }

  /// <summary>
  /// Caminho em que o provedor devolve o navegador após o logout. Padrão: <c>/signout-callback-{nome}</c>, com o
  /// nome do provedor em minúsculas.
  /// </summary>
  /// <remarks>
  /// Deve ser registrado no provedor como endereço de retorno do logout, na forma
  /// <c>https://{host}{SignedOutCallbackPath}</c>. Um valor informado vence o padrão. Use
  /// <see cref="ResolveSignedOutCallbackPath"/> para obter o caminho efetivo.
  /// </remarks>
  public string? SignedOutCallbackPath { get; set; }

  /// <summary>
  /// Caminho em que o provedor pede o encerramento da sessão local quando o logout começa nele (front-channel
  /// logout). Padrão: <c>/signout-{nome}</c>, com o nome do provedor em minúsculas.
  /// </summary>
  /// <remarks>
  /// Registre no provedor, na forma <c>https://{host}{RemoteSignOutPath}</c>, quando a aplicação usa esse recurso.
  /// Um valor informado vence o padrão. Use <see cref="ResolveRemoteSignOutPath"/> para obter o caminho efetivo.
  /// </remarks>
  public string? RemoteSignOutPath { get; set; }

  /// <summary>
  /// Esquema em que a sessão é persistida após o login interativo. Padrão: nenhum (cookie <c>Cookies</c> do
  /// pacote).
  /// </summary>
  /// <remarks>
  /// Quando não informado, o pacote registra o esquema de cookie padrão do ASP.NET Core (<c>Cookies</c>) uma única
  /// vez, compartilhado por todos os provedores. Informe o nome de um esquema já registrado pela aplicação para
  /// reutilizá-lo — por exemplo, um cookie com <c>LoginPath</c> ou expiração personalizados.
  /// </remarks>
  public string? SignInScheme { get; set; }

  /// <summary>
  /// Indica se os tokens recebidos do provedor são guardados na sessão. Padrão: false.
  /// </summary>
  /// <remarks>
  /// Ligue apenas quando a aplicação precisa do access token para chamar outras APIs em nome do usuário.
  /// No handler interativo os tokens vão para o cookie, o que aumenta seu tamanho.
  /// </remarks>
  public bool SaveTokens { get; set; } = false;

  /// <summary>
  /// Indica se o handler interativo consulta o endpoint de userinfo para complementar as claims. Padrão: false.
  /// </summary>
  public bool GetClaimsFromUserInfoEndpoint { get; set; } = false;

  /// <summary>
  /// Exige HTTPS no endereço do documento de descoberta. Padrão: true.
  /// </summary>
  /// <remarks>
  /// Desligue somente em desenvolvimento, contra um provedor local. Quando ligado, <see cref="Authority"/> e
  /// <see cref="MetadataAddress"/> com <c>http://</c> são rejeitados no startup.
  /// </remarks>
  public bool RequireHttpsMetadata { get; set; } = true;

  /// <summary>
  /// Indica se as claims do token são renomeadas para os tipos legados do .NET (ex.: <c>sub</c> vira
  /// <c>ClaimTypes.NameIdentifier</c>). Padrão: false.
  /// </summary>
  /// <remarks>
  /// Desligado, as claims mantêm os nomes do OpenID Connect (<c>sub</c>, <c>email</c>, <c>name</c>...), que é o
  /// padrão Tooark. Ligue apenas para código legado que consulta os tipos <c>ClaimTypes.*</c>.
  /// </remarks>
  public bool MapInboundClaims { get; set; } = false;

  /// <summary>
  /// Claim usada como nome do usuário (<c>User.Identity.Name</c>). Padrão: <see cref="DefaultNameClaimType"/>.
  /// </summary>
  public string NameClaimType { get; set; } = DefaultNameClaimType;

  /// <summary>
  /// Claim usada como papel do usuário (<c>User.IsInRole</c>). Padrão: <see cref="DefaultRoleClaimType"/>.
  /// </summary>
  public string RoleClaimType { get; set; } = DefaultRoleClaimType;

  /// <summary>
  /// Emissores aceitos na validação do token, além do emissor publicado no documento de descoberta. Padrão:
  /// nenhum.
  /// </summary>
  /// <remarks>
  /// Quando não informado, apenas o emissor do documento de descoberta é aceito. Os presets podem derivar
  /// emissores adicionais; use <see cref="ResolveValidIssuers"/> para obter a lista efetiva.
  /// </remarks>
  public string[]? ValidIssuers { get; set; }

  /// <summary>
  /// Destinatários (audiences) aceitos na validação do token. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// No handler interativo o destinatário é sempre o <see cref="ClientId"/>; esta lista apenas o complementa.
  /// No handler de API, quando não informada, apenas o <see cref="ClientId"/> é aceito. Os presets podem
  /// derivar destinatários adicionais; use <see cref="ResolveValidAudiences"/> para obter a lista efetiva.
  /// </remarks>
  public string[]? ValidAudiences { get; set; }

  /// <summary>
  /// Tolerância de relógio, em segundos, na validação de expiração do token. Padrão: <see cref="DefaultClockSkewSeconds"/>.
  /// </summary>
  /// <remarks>
  /// O token é aceito até este tempo depois do <c>exp</c> e a partir deste tempo antes do <c>nbf</c>, nos dois
  /// handlers. Zero desliga a tolerância; um valor negativo falha no registro
  /// (<c>Options.OpenId.ClockSkew.Invalid;{valor}</c>).
  /// </remarks>
  public int ClockSkewSeconds { get; set; } = DefaultClockSkewSeconds;

  /// <summary>
  /// Valor do parâmetro <c>prompt</c> enviado ao provedor no login interativo (ex.: <c>login</c>, <c>select_account</c>).
  /// Padrão: nenhum (o parâmetro não é enviado).
  /// </summary>
  public string? Prompt { get; set; }

  /// <summary>
  /// Exige, no startup, um armazenamento de chaves do Data Protection configurado para o login interativo.
  /// Padrão: nenhum (aviso em contêiner).
  /// </summary>
  /// <remarks>
  /// <para>
  /// O <c>state</c> do OpenID Connect, o cookie de correlação e o cookie de sessão são protegidos com as chaves do
  /// Data Protection. Sem um repositório de chaves (<c>KeysPath</c> ou os callbacks do <c>AddTooarkDataProtection</c>,
  /// ou um <c>PersistKeysTo*</c>), o ASP.NET Core guarda as chaves no perfil do usuário ou na memória: em contêiner
  /// elas morrem com a instância, e recriar o contêiner, ou ter mais de uma réplica, derruba as sessões e os logins
  /// em andamento.
  /// </para>
  /// <list type="bullet">
  /// <item><description><c>null</c> (padrão): em contêiner, sem repositório de chaves, registra um aviso
  /// (<c>Warning</c>) uma vez no startup; fora de contêiner, nada;</description></item>
  /// <item><description><c>true</c>: sem repositório de chaves, o startup falha com
  /// <c>Options.OpenId.KeyStorageNotConfigured;{nome}</c>, dentro ou fora de contêiner;</description></item>
  /// <item><description><c>false</c>: nada, nem aviso, para quem aceita o risco.</description></item>
  /// </list>
  /// <para>
  /// Vale só para o login interativo (<c>AddTooarkOpenIdSso</c>, <c>AddTooarkEntraSso</c> e
  /// <c>AddTooarkGoogleSso</c>); os registros de API (<c>AddTooark*Bearer</c>) a ignoram, porque o <c>JwtBearer</c>
  /// não usa o Data Protection. Com mais de um provedor interativo, a trava vale quando algum informa <c>true</c>, e
  /// o aviso sai só quando nenhum informa valor. A conferência só vê se existe um repositório: um caminho local em
  /// cada réplica passa e continua sem compartilhar as chaves. Convive com a
  /// <c>DataProtection:RequirePersistentKeyStorage</c> do <c>Tooark.Securities</c>, e vale a mais restritiva.
  /// </para>
  /// <para>
  /// ⚠️ <b>Mudança prevista para a v6:</b> com o valor nulo, a trava passa a valer por padrão em contêiner, e um login
  /// interativo sem repositório de chaves deixa de subir. Quem não depende de chaves persistentes informa
  /// <c>false</c>, o que já pode ser feito nesta versão.
  /// </para>
  /// </remarks>
  public bool? RequirePersistentKeyStorage { get; set; }

  #endregion

  #region Callbacks

  /// <summary>
  /// Callback para configuração adicional do handler interativo, executado após os padrões Tooark. Padrão:
  /// nenhum.
  /// </summary>
  /// <remarks>
  /// Pode sobrescrever qualquer padrão. Só as conferências dos presets que compõem com ele rodam depois: a do
  /// <see cref="GoogleOptions.HostedDomain"/> e a da chave de assinatura do Entra com
  /// <see cref="EntraOptions.AllowAnyTenant"/> ou <see cref="EntraOptions.AllowedTenants"/>. Ao substituir <see cref="OpenIdConnectOptions.Events"/> por completo,
  /// componha com os handlers já registrados.
  /// </remarks>
  public Action<OpenIdConnectOptions>? ConfigureOpenIdConnect { get; set; }

  /// <summary>
  /// Callback para configuração adicional do handler de API, executado após os padrões Tooark. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Pode sobrescrever qualquer padrão. Só as conferências dos presets que compõem com ele rodam depois: a do
  /// <see cref="GoogleOptions.HostedDomain"/> e a da chave de assinatura do Entra com
  /// <see cref="EntraOptions.AllowAnyTenant"/> ou <see cref="EntraOptions.AllowedTenants"/>. Ao substituir <see cref="JwtBearerOptions.Events"/> por completo,
  /// componha com os handlers já registrados.
  /// </remarks>
  public Action<JwtBearerOptions>? ConfigureJwtBearer { get; set; }

  #endregion

  #region Resolve Methods

  /// <summary>
  /// Obtém os escopos efetivos: os configurados ou os padrão, sem repetição e sempre com <c>openid</c>.
  /// </summary>
  /// <returns>Lista de escopos solicitados ao provedor.</returns>
  public string[] ResolveScopes()
  {
    // Usa os escopos configurados, ou os padrão quando nada foi informado
    var source = Scopes is { Length: > 0 } ? Scopes : DefaultScopes;

    // Normaliza: remove vazios, espaços nas pontas e repetições
    var scopes = source
      .Where(scope => !string.IsNullOrWhiteSpace(scope))
      .Select(scope => scope.Trim())
      .Distinct(StringComparer.Ordinal)
      .ToList();

    // O escopo openid é o que caracteriza uma requisição OpenID Connect
    if (!scopes.Contains(OpenIdScope, StringComparer.Ordinal))
    {
      scopes.Insert(0, OpenIdScope);
    }

    return [.. scopes];
  }

  /// <summary>
  /// Obtém os emissores efetivos aceitos na validação do token, além do publicado no documento de descoberta.
  /// </summary>
  /// <returns>Lista de emissores, ou nulo para aceitar apenas o emissor do documento de descoberta.</returns>
  public virtual string[]? ResolveValidIssuers() => ValidIssuers is { Length: > 0 } ? ValidIssuers : null;

  /// <summary>
  /// Obtém os destinatários efetivos aceitos na validação do token pelo handler de API.
  /// </summary>
  /// <returns>Lista de destinatários; por padrão, apenas o <see cref="ClientId"/>.</returns>
  public virtual string[] ResolveValidAudiences() => ValidAudiences is { Length: > 0 } ? ValidAudiences : [ClientId!];

  /// <summary>
  /// Obtém o validador de emissor aplicado aos dois handlers, para provedores cujo emissor não cabe numa lista fixa.
  /// </summary>
  /// <returns>Validador, ou nulo para validar pela lista de emissores (<see cref="ResolveValidIssuers"/>).</returns>
  /// <remarks>
  /// Quando há validador, ele decide sozinho se o emissor do token é aceito, e a lista de emissores deixa de ser
  /// consultada. É aplicado antes de <see cref="ConfigureOpenIdConnect"/> e <see cref="ConfigureJwtBearer"/>, que
  /// podem substituí-lo em <c>TokenValidationParameters.IssuerValidator</c>. No provedor genérico não há validador.
  /// </remarks>
  public virtual IssuerValidator? ResolveIssuerValidator() => null;

  /// <summary>
  /// Obtém o caminho efetivo em que o provedor devolve o código de autorização: o configurado ou
  /// <c>/signin-{nome}</c>.
  /// </summary>
  /// <returns>Caminho de retorno do login.</returns>
  public string ResolveCallbackPath() => CallbackPath ?? $"/signin-{PathSegment()}";

  /// <summary>
  /// Obtém o caminho efetivo em que o provedor devolve o navegador após o logout: o configurado ou
  /// <c>/signout-callback-{nome}</c>.
  /// </summary>
  /// <returns>Caminho de retorno do logout.</returns>
  public string ResolveSignedOutCallbackPath() => SignedOutCallbackPath ?? $"/signout-callback-{PathSegment()}";

  /// <summary>
  /// Obtém o caminho efetivo em que o provedor pede o encerramento da sessão local: o configurado ou
  /// <c>/signout-{nome}</c>.
  /// </summary>
  /// <returns>Caminho do logout iniciado no provedor.</returns>
  public string ResolveRemoteSignOutPath() => RemoteSignOutPath ?? $"/signout-{PathSegment()}";

  /// <summary>
  /// Obtém o segmento que compõe os caminhos derivados: o nome do provedor em minúsculas.
  /// </summary>
  /// <returns>O nome em minúsculas, ou <c>oidc</c> quando o nome não foi definido.</returns>
  private string PathSegment() => (Name ?? UnnamedPathSegment).ToLowerInvariant();

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções no startup, para que uma configuração incompleta falhe antes do primeiro login.
  /// </summary>
  /// <param name="interactive">Indica se as opções alimentam o handler interativo (true) ou o de API (false).</param>
  /// <exception cref="InternalServerErrorException">Quando <see cref="ClientId"/> não está configurado.</exception>
  /// <exception cref="InternalServerErrorException">Quando nem <see cref="Authority"/> nem <see cref="MetadataAddress"/> estão configurados.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="Authority"/> ou <see cref="MetadataAddress"/> não é uma URL absoluta, ou usa HTTP com <see cref="RequireHttpsMetadata"/> ligado.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="ClockSkewSeconds"/> é negativo.</exception>
  /// <exception cref="InternalServerErrorException">Quando, no handler interativo, um caminho é derivado e <see cref="Name"/> tem caracteres que não cabem em um segmento de URL.</exception>
  /// <exception cref="InternalServerErrorException">Quando, no handler interativo, <see cref="CallbackPath"/>, <see cref="SignedOutCallbackPath"/> ou <see cref="RemoteSignOutPath"/> não começa com "/".</exception>
  public virtual void Validate(bool interactive)
  {
    // Sem o ClientId nenhum dos handlers consegue identificar a aplicação
    if (string.IsNullOrWhiteSpace(ClientId))
    {
      throw new InternalServerErrorException("Options.OpenId.ClientIdNotConfigured");
    }

    // O documento de descoberta vem da Authority ou de um endereço explícito
    if (string.IsNullOrWhiteSpace(Authority) && string.IsNullOrWhiteSpace(MetadataAddress))
    {
      throw new InternalServerErrorException("Options.OpenId.AuthorityNotConfigured");
    }

    // Endereços precisam ser absolutos e, salvo em desenvolvimento, HTTPS
    if (!string.IsNullOrWhiteSpace(Authority) && !IsValidEndpoint(Authority))
    {
      throw new InternalServerErrorException($"Options.OpenId.Authority.Invalid;{Authority}");
    }

    if (!string.IsNullOrWhiteSpace(MetadataAddress) && !IsValidEndpoint(MetadataAddress))
    {
      throw new InternalServerErrorException($"Options.OpenId.MetadataAddress.Invalid;{MetadataAddress}");
    }

    // Tolerância negativa não tem significado na validação de expiração
    if (ClockSkewSeconds < 0)
    {
      throw new InternalServerErrorException($"Options.OpenId.ClockSkew.Invalid;{ClockSkewSeconds}");
    }

    // Os caminhos de callback só existem no handler interativo
    if (interactive)
    {
      // Um caminho derivado leva o nome sem codificação: o que não cabe num segmento de URL falha aqui, e não
      // como redirect URI recusada pelo provedor
      var derived = CallbackPath is null || SignedOutCallbackPath is null || RemoteSignOutPath is null;

      if (derived && Name is not null && !Name.All(IsPathSegmentChar))
      {
        throw new InternalServerErrorException($"Options.OpenId.Name.Invalid;{Name}");
      }

      if (!IsValidPath(ResolveCallbackPath()))
      {
        throw new InternalServerErrorException($"Options.OpenId.CallbackPath.Invalid;{CallbackPath}");
      }

      if (!IsValidPath(ResolveSignedOutCallbackPath()))
      {
        throw new InternalServerErrorException($"Options.OpenId.SignedOutCallbackPath.Invalid;{SignedOutCallbackPath}");
      }

      if (!IsValidPath(ResolveRemoteSignOutPath()))
      {
        throw new InternalServerErrorException($"Options.OpenId.RemoteSignOutPath.Invalid;{RemoteSignOutPath}");
      }
    }
  }

  /// <summary>
  /// Verifica se o endereço é uma URL absoluta com esquema permitido por <see cref="RequireHttpsMetadata"/>.
  /// </summary>
  /// <param name="endpoint">Endereço a verificar.</param>
  /// <returns>True quando o endereço é aceitável.</returns>
  protected bool IsValidEndpoint(string endpoint) =>
    // HTTPS sempre; HTTP apenas quando explicitamente liberado
    OptionsGuard.IsHttpUrl(endpoint, RequireHttpsMetadata, out _);

  /// <summary>
  /// Verifica se o caminho é relativo à raiz da aplicação.
  /// </summary>
  /// <param name="path">Caminho a verificar.</param>
  /// <returns>True quando o caminho começa com "/".</returns>
  private static bool IsValidPath(string? path) => !string.IsNullOrWhiteSpace(path) && path.StartsWith('/');

  /// <summary>
  /// Verifica se o caractere pode compor um segmento de URL sem codificação.
  /// </summary>
  /// <param name="c">Caractere a verificar.</param>
  /// <returns>True para letras e dígitos ASCII e para <c>-</c>, <c>.</c>, <c>_</c> e <c>~</c>.</returns>
  private static bool IsPathSegmentChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~';

  #endregion

  #region Configure Handlers

  /// <summary>
  /// Aplica as opções ao handler interativo (<c>OpenIdConnect</c>) com os padrões Tooark:
  /// fluxo <c>code</c> com PKCE, claims com os nomes do OpenID Connect e validação de emissor e destinatário.
  /// </summary>
  /// <param name="target">Opções do handler <c>OpenIdConnect</c> a configurar.</param>
  /// <remarks>
  /// O callback <see cref="ConfigureOpenIdConnect"/> é executado depois dos padrões, para que o consumidor possa
  /// sobrescrever qualquer um deles. Só as conferências do preset que compõem com os validadores do consumidor vêm
  /// depois do callback, como a do emissor da chave de assinatura do Entra com
  /// <see cref="EntraOptions.AllowAnyTenant"/> ou <see cref="EntraOptions.AllowedTenants"/>. Os presets sobrescrevem este método para acrescentar comportamento.
  /// </remarks>
  public virtual void ConfigureHandler(OpenIdConnectOptions target)
  {
    // Identificação da aplicação e do provedor
    target.Authority = Authority;
    target.MetadataAddress = MetadataAddress;
    target.ClientId = ClientId;
    target.RequireHttpsMetadata = RequireHttpsMetadata;

    // Sem segredo nas opções, o handler fica com o que já tiver, como o de um Configure da aplicação registrado antes
    if (!string.IsNullOrWhiteSpace(ClientSecret))
    {
      target.ClientSecret = ClientSecret;
    }

    // Fluxo: authorization code com PKCE — o handler nasce em id_token (implícito), que o OAuth 2.1 abandonou
    target.ResponseType = OpenIdConnectResponseType.Code;
    target.UsePkce = UsePkce;

    // Caminhos de retorno, um conjunto por provedor, e sessão
    target.CallbackPath = ResolveCallbackPath();
    target.SignedOutCallbackPath = ResolveSignedOutCallbackPath();
    target.RemoteSignOutPath = ResolveRemoteSignOutPath();
    target.SignInScheme = SignInScheme ?? CookieAuthenticationDefaults.AuthenticationScheme;
    target.SaveTokens = SaveTokens;
    target.GetClaimsFromUserInfoEndpoint = GetClaimsFromUserInfoEndpoint;
    target.Prompt = Prompt;

    // Escopos: substitui os padrão do handler pelos efetivos
    target.Scope.Clear();

    foreach (var scope in ResolveScopes())
    {
      target.Scope.Add(scope);
    }

    // Claims com os nomes do OpenID Connect
    target.MapInboundClaims = MapInboundClaims;
    target.TokenValidationParameters.NameClaimType = NameClaimType;
    target.TokenValidationParameters.RoleClaimType = RoleClaimType;

    // Validação do token: o emissor do documento de descoberta é somado pelo handler aos informados aqui
    target.TokenValidationParameters.ValidateIssuer = true;
    target.TokenValidationParameters.ValidateAudience = true;
    target.TokenValidationParameters.ValidateLifetime = true;
    target.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(ClockSkewSeconds);

    var issuers = ResolveValidIssuers();

    if (issuers is not null)
    {
      target.TokenValidationParameters.ValidIssuers = issuers;
    }

    // O destinatário do id_token é o ClientId, que o handler já aplica; aqui só entra o que o consumidor somou
    if (ValidAudiences is { Length: > 0 })
    {
      target.TokenValidationParameters.ValidAudiences = ValidAudiences;
    }

    // Emissor que não cabe numa lista fixa: o validador do preset decide, antes do callback do consumidor
    var issuerValidator = ResolveIssuerValidator();

    if (issuerValidator is not null)
    {
      target.TokenValidationParameters.IssuerValidator = issuerValidator;
    }

    // O consumidor fala por último; depois dele vêm só as conferências do preset que compõem com as dele
    ConfigureOpenIdConnect?.Invoke(target);
    ComposeTokenValidation(target.TokenValidationParameters);
  }

  /// <summary>
  /// Aplica as opções ao handler de API (<c>JwtBearer</c>) com os padrões Tooark:
  /// claims com os nomes do OpenID Connect e validação de emissor, destinatário e expiração.
  /// </summary>
  /// <param name="target">Opções do handler <c>JwtBearer</c> a configurar.</param>
  /// <remarks>
  /// O callback <see cref="ConfigureJwtBearer"/> é executado depois dos padrões, para que o consumidor possa
  /// sobrescrever qualquer um deles. Só as conferências do preset que compõem com os validadores do consumidor vêm
  /// depois do callback, como a do emissor da chave de assinatura do Entra com
  /// <see cref="EntraOptions.AllowAnyTenant"/> ou <see cref="EntraOptions.AllowedTenants"/>. Os presets sobrescrevem este método para acrescentar comportamento.
  /// </remarks>
  public virtual void ConfigureHandler(JwtBearerOptions target)
  {
    // Identificação do provedor
    target.Authority = Authority;
    target.MetadataAddress = MetadataAddress!;
    target.RequireHttpsMetadata = RequireHttpsMetadata;
    target.SaveToken = SaveTokens;

    // Claims com os nomes do OpenID Connect
    target.MapInboundClaims = MapInboundClaims;
    target.TokenValidationParameters.NameClaimType = NameClaimType;
    target.TokenValidationParameters.RoleClaimType = RoleClaimType;

    // Validação do token: o emissor do documento de descoberta é somado pelo handler aos informados aqui
    target.TokenValidationParameters.ValidateIssuer = true;
    target.TokenValidationParameters.ValidateAudience = true;
    target.TokenValidationParameters.ValidateLifetime = true;
    target.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(ClockSkewSeconds);
    target.TokenValidationParameters.ValidAudiences = ResolveValidAudiences();

    var issuers = ResolveValidIssuers();

    if (issuers is not null)
    {
      target.TokenValidationParameters.ValidIssuers = issuers;
    }

    // Emissor que não cabe numa lista fixa: o validador do preset decide, antes do callback do consumidor
    var issuerValidator = ResolveIssuerValidator();

    if (issuerValidator is not null)
    {
      target.TokenValidationParameters.IssuerValidator = issuerValidator;
    }

    // O consumidor fala por último; depois dele vêm só as conferências do preset que compõem com as dele
    ConfigureJwtBearer?.Invoke(target);
    ComposeTokenValidation(target.TokenValidationParameters);
  }

  /// <summary>
  /// Acrescenta aos parâmetros de validação as conferências do preset que precisam compor com os validadores do
  /// consumidor, em vez de serem substituídas por eles.
  /// </summary>
  /// <param name="parameters">Parâmetros de validação do handler, depois do callback do consumidor.</param>
  /// <remarks>
  /// Roda nos dois handlers depois de <see cref="ConfigureOpenIdConnect"/> e <see cref="ConfigureJwtBearer"/>, para
  /// que a conferência guarde o validador que o consumidor informou e o chame. No provedor genérico não faz nada.
  /// </remarks>
  internal virtual void ComposeTokenValidation(TokenValidationParameters parameters)
  {
  }

  #endregion
}

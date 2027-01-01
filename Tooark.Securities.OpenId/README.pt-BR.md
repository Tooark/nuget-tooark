# Tooark.Securities.OpenId

Biblioteca que padroniza como os projetos Tooark configuram **autenticação OpenID Connect** no ASP.NET Core, com
presets de **SSO para Microsoft Entra ID e Google** e um caminho genérico para qualquer provedor OIDC (Keycloak,
Auth0, Okta...).

O pacote **configura os handlers nativos** do ASP.NET Core — `OpenIdConnect`, `JwtBearer` e cookie — e não
implementa nenhum fluxo do protocolo. Não há SDK de provedor, servidor de autorização, emissão de códigos nem
verificação PKCE própria: esse território é do OpenIddict, Duende e Keycloak. O valor está no **padrão de
configuração**: fluxo `code` com PKCE, validação de token e mapeamento de claims iguais em todos os projetos.

📖 **Documentação:** [Tooark.Securities.OpenId no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.securities.openid.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities.OpenId/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Presets](#-presets)
- [Provedor genérico e presets próprios](#-provedor-genérico-e-presets-próprios)
- [Componentes](#-componentes)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Dependências](#-dependências)
- [Boas Práticas](#-boas-práticas)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📖 Visão Geral

Cada provedor é lido da subseção **`OpenId:{nome}`** do `appsettings.json`, e o **nome vira o esquema de
autenticação** registrado no ASP.NET Core. Há dois handlers por provedor:

| Método                      | Handler         | Uso                                                   |
| --------------------------- | --------------- | ----------------------------------------------------- |
| `AddTooark{Provedor}Sso`    | `OpenIdConnect` | Login interativo pelo navegador, com sessão em cookie |
| `AddTooark{Provedor}Bearer` | `JwtBearer`     | API que valida o token emitido pelo provedor          |

Os padrões Tooark aplicados aos handlers:

- **Fluxo `code` com PKCE** — o pacote fixa `authorization code` e liga o PKCE.
- **Claims com os nomes do OpenID Connect** — `MapInboundClaims = false`: `sub`, `email` e `name` chegam como
  estão, sem virar `ClaimTypes.NameIdentifier` e afins.
- **Validação de emissor, destinatário e expiração** sempre ligada, com tolerância de relógio configurável.
- **HTTPS obrigatório** no documento de descoberta, salvo liberação explícita para desenvolvimento.
- **Caminhos de retorno por provedor** — `/signin-{nome}`, `/signout-callback-{nome}` e `/signout-{nome}`,
  derivados do nome do esquema, para que vários provedores convivam na mesma aplicação.
- **Falha no startup**: `ClientId`, `Authority`/tenant e segredo ausentes, endereços inválidos, tenant
  multi-tenant sem `ValidIssuers`, `AllowedTenants` nem `AllowAnyTenant` e caminhos de retorno repetidos entre
  provedores são reportados ao registrar, não no primeiro login.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Securities.OpenId
```

---

## ⚙️ Configuração

### appsettings.json

Todos os provedores ficam sob `OpenId`, um por subseção. Os presets têm nome padrão (`Entra`, `Google`); o
provedor genérico usa o nome que você passar ao registrar.

```json
{
  "OpenId": {
    "Entra": {
      "TenantId": "11111111-2222-3333-4444-555555555555",
      "ClientId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
      "ClientSecret": "segredo-do-registro-no-entra"
    },
    "Google": {
      "ClientId": "1234567890-abc.apps.googleusercontent.com",
      "ClientSecret": "segredo-do-console-do-google",
      "HostedDomain": "tooark.com"
    },
    "Keycloak": {
      "Authority": "https://sso.example.com/realms/tooark",
      "ClientId": "app-web",
      "ClientSecret": "segredo-do-client"
    }
  }
}
```

> Segredos vão para o Secret Manager, variáveis de ambiente ou cofre — nunca para o repositório. A chave de
> ambiente equivalente é `OpenId__Entra__ClientSecret`.

### Program.cs

```csharp
using Tooark.Securities.OpenId.Injections;

var builder = WebApplication.CreateBuilder(args);

// Login com Entra ID (aplicação web)
builder.Services.AddTooarkEntraSso(builder.Configuration);

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
```

Cada método aceita o nome do provedor e uma ação de configuração programática, aplicada por cima do
`appsettings.json`:

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration, "EntraCorp", options =>
{
  options.Scopes = ["openid", "profile", "email", "User.Read"];
  options.Prompt = "select_account";
});
```

### De onde vêm as opções

As opções do provedor vêm de dois lugares, ambos lidos no registro: a subseção `OpenId:{nome}` e a `Action` do
registro. Elas montam o handler ali e não passam pelo sistema de options:

- um `services.Configure` ou `PostConfigure` à parte do tipo de um provedor registrado (`EntraOptions`,
  `GoogleOptions` ou um preset próprio) ou de `OpenIdOptions`, com ou sem nome, impede o host de subir, com
  `Options.OpenId.ConfigureNotRead;{tipo}`, em vez de ser ignorado. Isso inclui um `Configure` que a aplicação fez só
  para ler o tipo pelo próprio `IOptions<T>`: leia a seção direto;
- uma fonte de configuração adicionada depois do registro que muda a subseção impede também, com
  `Options.OpenId.RegistrationOnly;{chave}`, como `Options.OpenId.RegistrationOnly;OpenId:Entra:ClientId`.

Sem host, como numa aplicação de console que monta o `ServiceProvider` por conta própria, isso é conferido quando as
opções do handler são montadas, no primeiro login ou na primeira requisição autenticada; para receber a falha logo
depois de montar o container, chame `provider.GetService<IStartupValidator>()?.Validate()`. Para ajustar o handler
depois do registro, use as opções nativas com o nome do provedor. O segredo de um preset é conferido no início da
aplicação, nas opções finais do handler, então pode vir de um cofre por esse caminho:

```csharp
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

builder.Services.AddTooarkEntraSso(builder.Configuration);

builder.Services.PostConfigure<OpenIdConnectOptions>("Entra", oidc =>
  oidc.ClientSecret = secretStore.Get("entra-client-secret"));
```

Sem segredo na subseção, na `Action` ou nas opções nativas, o host não sobe
(`Options.OpenId.ClientSecretNotConfigured`); sem host, a falha chega no primeiro login. O segredo da subseção ou da
`Action` vence um `services.Configure<OpenIdConnectOptions>` registrado antes do registro, e um `PostConfigure` vence
os dois. A fonte de configuração do `Tooark.Secrets`, adicionada antes do registro
(`builder.Configuration.AddTooarkSecretsAws()`, por exemplo), também leva o segredo à subseção.

### Propriedades de `OpenIdOptions`

Valem para os presets e para o provedor genérico. As colunas **SSO** e **Bearer** indicam em qual handler a
propriedade tem efeito.

| Propriedade                     | Tipo      | Padrão                     | SSO | Bearer | Descrição                                                                              |
| ------------------------------- | --------- | -------------------------- | :-: | :----: | -------------------------------------------------------------------------------------- |
| `Authority`                     | string?   | `null`                     |  ✔  |   ✔    | Endereço do emissor; a descoberta é lida em `/.well-known/openid-configuration`        |
| `MetadataAddress`               | string?   | `null`                     |  ✔  |   ✔    | Endereço explícito do documento de descoberta, quando fora do caminho padrão           |
| `ClientId`                      | string?   | `null`                     |  ✔  |   ✔    | Identificador da aplicação no provedor. **Obrigatório**                                |
| `ClientSecret`                  | string?   | `null`                     |  ✔  |        | Segredo da aplicação. Obrigatório nos presets; opcional no genérico (PKCE)             |
| `Scopes`                        | string[]? | `openid profile email`     |  ✔  |        | Escopos solicitados. `openid` é sempre incluído                                        |
| `UsePkce`                       | bool      | `true`                     |  ✔  |        | PKCE na troca do código. Desligue só para provedores sem suporte                       |
| `CallbackPath`                  | string?   | `/signin-{nome}`           |  ✔  |        | Redirect URI registrada no provedor: `https://{host}/signin-{nome}`                    |
| `SignedOutCallbackPath`         | string?   | `/signout-callback-{nome}` |  ✔  |        | Retorno após o logout no provedor                                                      |
| `RemoteSignOutPath`             | string?   | `/signout-{nome}`          |  ✔  |        | Logout iniciado no provedor (front-channel), quando usado                              |
| `SignInScheme`                  | string?   | `null`                     |  ✔  |        | Esquema da sessão. Nulo registra o cookie padrão (`Cookies`) uma única vez             |
| `SaveTokens`                    | bool      | `false`                    |  ✔  |   ✔    | Guarda os tokens na sessão (cookie maior). Ligue só se chamar outras APIs              |
| `GetClaimsFromUserInfoEndpoint` | bool      | `false`                    |  ✔  |        | Complementa as claims consultando o endpoint de userinfo                               |
| `RequireHttpsMetadata`          | bool      | `true`                     |  ✔  |   ✔    | Rejeita `http://` na Authority/MetadataAddress. Desligue só em desenvolvimento         |
| `MapInboundClaims`              | bool      | `false`                    |  ✔  |   ✔    | Renomeia claims para os tipos legados `ClaimTypes.*`. Ligue só para código legado      |
| `NameClaimType`                 | string    | `name`                     |  ✔  |   ✔    | Claim de `User.Identity.Name`. Presets: `preferred_username` (Entra), `email` (Google) |
| `RoleClaimType`                 | string    | `roles`                    |  ✔  |   ✔    | Claim de `User.IsInRole`                                                               |
| `ValidIssuers`                  | string[]? | `null`                     |  ✔  |   ✔    | Emissores aceitos, além do publicado na descoberta. Presets derivam os seus            |
| `ValidAudiences`                | string[]? | `null`                     |  ✔  |   ✔    | Destinatários aceitos. Bearer: padrão `ClientId`; Entra soma `api://{ClientId}`        |
| `ClockSkewSeconds`              | int       | `300`                      |  ✔  |   ✔    | Tolerância de relógio na validação de expiração                                        |
| `Prompt`                        | string?   | `null`                     |  ✔  |        | Parâmetro `prompt` da tela de login (`login`, `select_account`...)                     |
| `RequirePersistentKeyStorage`   | bool?     | `null`                     |  ✔  |        | Chaves: `null` avisa em contêiner, `true` falha sem elas no startup, `false` desliga   |
| `DisplayName`                   | string?   | nome do esquema            |  ✔  |        | Nome na lista de provedores externos de login. Presets: `Microsoft Entra ID`, `Google` |
| `ConfigureOpenIdConnect`        | Action?   | `null`                     |  ✔  |        | Callback sobre `OpenIdConnectOptions`, executado depois dos padrões Tooark             |
| `ConfigureJwtBearer`            | Action?   | `null`                     |     |   ✔    | Callback sobre `JwtBearerOptions`, executado depois dos padrões Tooark                 |

> Os emissores em `ValidIssuers` **somam-se** ao emissor do documento de descoberta, que o handler sempre
> aceita. Já `ValidAudiences` no handler interativo apenas complementa o `ClientId`, que é o destinatário do
> `id_token` por definição.

### Caminhos de retorno

Cada provedor do login interativo responde nos próprios caminhos, derivados do nome do esquema em minúsculas
(`Entra` → `/signin-entra`). Um valor informado na subseção do provedor vence o padrão.

| Propriedade             | Padrão                     | Registro no provedor                                             |
| ----------------------- | -------------------------- | ---------------------------------------------------------------- |
| `CallbackPath`          | `/signin-{nome}`           | Redirect URI: `https://{host}/signin-entra`                      |
| `SignedOutCallbackPath` | `/signout-callback-{nome}` | Endereço de retorno do logout                                    |
| `RemoteSignOutPath`     | `/signout-{nome}`          | URL de logout front-channel, quando a aplicação usa esse recurso |

- **Um dono por caminho.** O handler que recebe o retorno de outro provedor não consegue abrir o `state` dele
  e falha o login. Por isso o registro falha com `Options.OpenId.CallbackPath.Duplicate;{caminho};{esquema}`
  quando dois provedores registrados pelo pacote responderiam no mesmo caminho: qualquer dos três, informado
  ou derivado, comparado sem diferenciar maiúsculas; dois caminhos do mesmo provedor também contam. A mensagem
  aponta o provedor que já atende o caminho.
  Provedores que a aplicação registra direto com `AddOpenIdConnect` ficam fora dessa conferência.
- **Nome no caminho.** O nome entra no caminho sem codificação: quando algum caminho é derivado, ele só pode ter
  letras ASCII, dígitos, `-`, `.`, `_` e `~`. Um nome com espaço, barra ou acento falha no registro com
  `Options.OpenId.Name.Invalid;{nome}`; para usá-lo, informe os três caminhos.
- **Handler de API.** O `JwtBearer` não tem caminhos de retorno e não entra na conferência.

> **Vindo da 4.x:** todos os provedores usavam `/signin-oidc`, `/signout-callback-oidc` e `/signout-oidc`.
> Registre no provedor a nova redirect URI (`https://{host}/signin-entra`) ou fixe os caminhos antigos na
> subseção do provedor — com um provedor só, sem conflito:
>
> ```json
> {
>   "OpenId": {
>     "Entra": {
>       "CallbackPath": "/signin-oidc",
>       "SignedOutCallbackPath": "/signout-callback-oidc",
>       "RemoteSignOutPath": "/signout-oidc"
>     }
>   }
> }
> ```

### Esquemas padrão

O **primeiro provedor registrado** define os esquemas padrão do ASP.NET Core, e apenas quando a aplicação ainda
não os definiu:

| Método    | `DefaultScheme`                      | `DefaultChallengeScheme` |
| --------- | ------------------------------------ | ------------------------ |
| `*Sso`    | cookie (`SignInScheme` ou `Cookies`) | o provedor               |
| `*Bearer` | o provedor                           | —                        |

Para cenários mistos (site + API na mesma aplicação), registre os dois com nomes diferentes e aponte o esquema
nos endpoints de API com `[Authorize(AuthenticationSchemes = "EntraApi")]`, ou defina os padrões
explicitamente em `AddAuthentication(options => ...)` — o que a aplicação definir é preservado.

---

## 🔑 Presets

### Microsoft Entra ID — `EntraOptions`

| Propriedade      | Tipo      | Padrão                               | Descrição                                                                                      |
| ---------------- | --------- | ------------------------------------ | ---------------------------------------------------------------------------------------------- |
| `TenantId`       | string?   | `null`                               | GUID ou domínio do tenant. **Obrigatório**                                                     |
| `Instance`       | string    | `https://login.microsoftonline.com/` | Troque apenas para nuvens soberanas (`login.microsoftonline.us`...)                            |
| `AllowedTenants` | string[]? | `null`                               | Com `common`, `organizations` ou `consumers`, aceita só os tenants com os GUIDs listados       |
| `AllowAnyTenant` | bool      | `false`                              | Com `common`, `organizations` ou `consumers`, aceita qualquer tenant sem listar `ValidIssuers` |

Derivações do preset:

- `Authority` = `{Instance}{TenantId}/v2.0` (uma `Authority` explícita tem prioridade).
- `NameClaimType` = `preferred_username` (UPN/e-mail de login); `RoleClaimType` = `roles` (app roles).
- `ValidIssuers` = emissor v2 do tenant **e** emissor v1 (`https://sts.windows.net/{tenant}/`), na nuvem
  pública. APIs registradas sem `requestedAccessTokenVersion: 2` recebem tokens v1 — e o emissor v1 só confere
  quando `TenantId` é o **GUID**.
- `ValidAudiences` (Bearer) = `{ClientId}` **e** `api://{ClientId}`, o Application ID URI padrão. Um URI
  personalizado precisa ser informado em `ValidAudiences`.
- **Multi-tenant** (`TenantId` = `common`, `organizations` ou `consumers`): o documento de descoberta publica um
  emissor com o marcador `{tenantid}`, que nunca confere. O preset falha no startup sem exatamente uma destas
  saídas:

  | Saída            | Quem entra                                  |
  | ---------------- | ------------------------------------------- |
  | `ValidIssuers`   | Lista fechada, por URL de emissor           |
  | `AllowedTenants` | Lista fechada, por GUID do tenant (abaixo)  |
  | `AllowAnyTenant` | Qualquer organização, para um SaaS (abaixo) |

  Duas delas juntas também falham no startup.
- `ClientSecret` é obrigatório no SSO: o Entra não troca o código de uma aplicação web sem o segredo
  (`AADSTS7000218`).

Fora do escopo: Graph API, cache de token distribuído e fluxo on-behalf-of exigem o `Microsoft.Identity.Web`.
O critério para pacote próprio é "exige SDK do provedor" — nesse caso, um satélite `Tooark.Securities.Entra`.

#### Qualquer tenant — `AllowAnyTenant`

Com `AllowAnyTenant = true` e um apelido multi-tenant, o pacote confere o emissor de cada token contra o tenant
que o próprio token declara (claim `tid`), nos handlers interativo e de API. São aceitos, por igualdade exata,
`{Instance}{tid}/v2.0` e, na nuvem pública, o emissor v1 `https://sts.windows.net/{tid}/`. O apelido restringe o
tipo de conta:

| `TenantId`      | Aceita                                                                             |
| --------------- | ---------------------------------------------------------------------------------- |
| `common`        | Qualquer tenant, inclusive as contas pessoais da Microsoft                         |
| `organizations` | Qualquer organização; recusa as contas pessoais (`EntraOptions.ConsumersTenantId`) |
| `consumers`     | Só as contas pessoais                                                              |

- Um token sem `tid` no formato GUID, de um tipo de conta que o apelido recusa ou com emissor que não confere
  com o `tid` falha na validação (401 na API, falha remota no login), com `OpenId.Entra.Tenant.Invalid` ou
  `OpenId.Entra.Issuer.Invalid`.
- A chave que assinou o token também é conferida, como faz o `EnableAadSigningKeyIssuerValidation` do
  `Microsoft.IdentityModel.Validators`. O JWKS do Entra publica o emissor de cada chave (propriedade `issuer`, com
  o marcador `{tenantid}` nas chaves compartilhadas); o token é recusado com `OpenId.Entra.SigningKey.Invalid`
  quando esse emissor, com o marcador trocado pelo `tid` do token, não é o emissor do token. Uma chave exclusiva
  de um tenant, como as das contas pessoais, não assina por outro. A chave sem `issuer` no JWKS passa sem essa
  conferência. O emissor da chave também é aceito quando é igual ao emissor do documento de descoberta, com o
  marcador trocado: isso cobre o token v1 (`https://sts.windows.net/{tid}/`), cujo emissor nenhuma chave do JWKS v2
  publica. A conferência roda mesmo com `ValidateIssuerSigningKey` desligado.
- Não combina com `ValidIssuers`, com `AllowedTenants` nem com um tenant específico (GUID ou domínio): as três
  combinações falham no startup.
- O validador de emissor vai para `TokenValidationParameters.IssuerValidator` antes de `ConfigureOpenIdConnect` e
  `ConfigureJwtBearer`, que podem substituí-lo. A conferência da chave vai para
  `IssuerSigningKeyValidatorUsingConfiguration` depois deles e compõe com o que o callback deixar ali ou em
  `IssuerSigningKeyValidator`: a conferência roda primeiro, e o validador da aplicação em seguida.
- O registro do aplicativo no Entra precisa aceitar contas de outros diretórios.

> **"Qualquer tenant" é só autenticação.** Prova que o token é legítimo e veio do Entra, não que a organização é
> cliente. Quais tenants têm conta no SaaS continua sendo autorização da aplicação, pela claim `tid`
> (`EntraOptions.TenantIdClaimType`) — veja [SaaS multi-tenant com Entra](#saas-multi-tenant-com-entra).

#### Lista fechada de tenants — `AllowedTenants`

Para uma aplicação aberta a poucas organizações conhecidas, liste os GUIDs dos tenants delas com um apelido
multi-tenant:

```json
{
  "OpenId": {
    "Entra": {
      "TenantId": "organizations",
      "AllowedTenants": [ "11111111-1111-1111-1111-111111111111", "22222222-2222-2222-2222-222222222222" ],
      "ClientId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
      "ClientSecret": "segredo-do-registro-no-entra"
    }
  }
}
```

- O pacote lê o tenant do token (claim `tid`, um GUID) e recusa o tenant que não está na lista com
  `OpenId.Entra.Tenant.NotAllowed` (401 na API, falha remota no login). Depois valem as conferências do
  `AllowAnyTenant`: a regra do apelido (com `organizations`, as contas pessoais são recusadas mesmo se listadas),
  a igualdade exata do emissor com o emissor v2 do tenant ou, na nuvem pública, com o v1, e a conferência da
  chave que assinou o token.
- Em relação ao `ValidIssuers`: GUIDs em vez de URLs, os emissores v1 e v2 de cada tenant cobertos de uma vez, e
  a conferência da chave de assinatura, que o caminho do `ValidIssuers` não tem.
- Cada item é o GUID do tenant (`11111111-2222-3333-4444-555555555555`), sem diferenciar maiúsculas. Um item em
  branco, repetido ou que não é GUID falha no startup com `Options.OpenId.Entra.AllowedTenantInvalid;{valor}`.
  Uma lista vazia equivale a não informar.
- Não combina com um tenant específico, com `ValidIssuers` nem com `AllowAnyTenant`: cada combinação falha no
  startup.
- A lista é lida no registro. Um cadastro de clientes que muda com a aplicação no ar continua sendo autorização,
  com `AllowAnyTenant` e a política por `tid` — veja [SaaS multi-tenant com Entra](#saas-multi-tenant-com-entra).

### Google — `GoogleOptions`

| Propriedade    | Tipo    | Padrão | Descrição                                                                     |
| -------------- | ------- | ------ | ----------------------------------------------------------------------------- |
| `HostedDomain` | string? | `null` | Domínio do Google Workspace ao qual o login fica restrito (ex.: `tooark.com`) |

Derivações do preset:

- `Authority` = `https://accounts.google.com`.
- `NameClaimType` = `email`.
- `ValidIssuers` = `https://accounts.google.com` **e** `accounts.google.com` — o Google usa as duas formas.
- `HostedDomain`: enviado como parâmetro `hd` na tela de login **e conferido na claim `hd` do token**. A
  sugestão na tela não restringe nada por si só; contas de outro domínio e contas pessoais (sem a claim) são
  rejeitadas com `OpenId.HostedDomain.Invalid`. A conferência faz parte da validação do token, então vale mesmo
  quando a aplicação substitui `Events`, informa `EventsType` ou atribui `OnTokenValidated` depois do registro. Com
  `EventsType`, mude os `TokenValidationParameters` só no callback do pacote (`ConfigureOpenIdConnect` ou
  `ConfigureJwtBearer`): trocá-los, ou o `TypeValidator` deles, depois do registro remove a conferência. O parâmetro
  `hd` da tela de login é enviado por um evento e não vai com `EventsType`: nesse caso, informe-o em
  `ConfigureOpenIdConnect` com `oidc.AdditionalAuthorizationParameters["hd"] = "tooark.com"`.
- `ClientSecret` é obrigatório no SSO.
- **Bearer**: valida o `id_token` do Google (JWT com `aud` = `ClientId`). O access token do Google é opaco e
  não passa por este handler.

---

## 🧩 Provedor genérico e presets próprios

Para qualquer provedor OpenID Connect, informe a `Authority` e registre pelo nome:

```csharp
builder.Services.AddTooarkOpenIdSso(builder.Configuration, "Keycloak");
builder.Services.AddTooarkOpenIdBearer(builder.Configuration, "Keycloak");
```

Para um provedor com convenções próprias, herde de `OpenIdOptions` e sobrescreva o que precisar — é exatamente
como `EntraOptions` e `GoogleOptions` são construídos:

```csharp
public class KeycloakOptions : OpenIdOptions
{
  public string? BaseUrl { get; set; }
  public string? Realm { get; set; }

  // Deriva a Authority quando não informada
  public override string? Authority
  {
    get => base.Authority ?? (Realm is null ? null : $"{BaseUrl}/realms/{Realm}");
    set => base.Authority = value;
  }

  // Validações próprias, além das comuns
  public override void Validate(bool interactive)
  {
    if (string.IsNullOrWhiteSpace(Realm))
    {
      throw new InternalServerErrorException("Options.OpenId.Keycloak.RealmNotConfigured");
    }

    base.Validate(interactive);
  }

  // Comportamento extra no handler (o callback do consumidor já rodou dentro do base)
  public override void ConfigureHandler(OpenIdConnectOptions target)
  {
    base.ConfigureHandler(target);

    // As claim actions leem a resposta do userinfo: sem ela, não mapeiam nada
    target.GetClaimsFromUserInfoEndpoint = true;
    target.ClaimActions.MapJsonSubKey("realm_roles", "realm_access", "roles");
  }
}

builder.Services.AddTooarkOpenIdSso<KeycloakOptions>(builder.Configuration, "Keycloak");
```

O ASP.NET Core roda as `ClaimActions` só sobre o JSON do endpoint de userinfo, nunca sobre o token: o exemplo liga o
`GetClaimsFromUserInfoEndpoint`, e o Keycloak precisa incluir os papéis no userinfo (a chave "Add to userinfo" do
mapeador de papéis do realm).

Membros virtuais disponíveis: `Authority`, `ResolveValidIssuers()`, `ResolveValidAudiences()`,
`ResolveIssuerValidator()`, `Validate(bool interactive)`, `ConfigureHandler(OpenIdConnectOptions)` e
`ConfigureHandler(JwtBearerOptions)`. O validador de `ResolveIssuerValidator()` é aplicado aos dois handlers
antes dos callbacks do consumidor e, quando existe, decide sozinho o emissor aceito.

---

## 📦 Componentes

### Extensões de Injeção de Dependência

| Método                              | Handler         | Seção padrão    | Esquema padrão |
| ----------------------------------- | --------------- | --------------- | -------------- |
| `AddTooarkEntraSso()`               | `OpenIdConnect` | `OpenId:Entra`  | `Entra`        |
| `AddTooarkEntraBearer()`            | `JwtBearer`     | `OpenId:Entra`  | `Entra`        |
| `AddTooarkGoogleSso()`              | `OpenIdConnect` | `OpenId:Google` | `Google`       |
| `AddTooarkGoogleBearer()`           | `JwtBearer`     | `OpenId:Google` | `Google`       |
| `AddTooarkOpenIdSso()`              | `OpenIdConnect` | `OpenId:{nome}` | `{nome}`       |
| `AddTooarkOpenIdBearer()`           | `JwtBearer`     | `OpenId:{nome}` | `{nome}`       |
| `AddTooarkOpenIdSso<TOptions>()`    | `OpenIdConnect` | `OpenId:{nome}` | `{nome}`       |
| `AddTooarkOpenIdBearer<TOptions>()` | `JwtBearer`     | `OpenId:{nome}` | `{nome}`       |

Assinatura comum: `(IConfiguration configuration, string name, Action<TOptions>? configure = null)` — nos
presets, `name` tem valor padrão. Todos retornam `IServiceCollection`.

### Options

| Classe          | Descrição                                                                                     |
| --------------- | --------------------------------------------------------------------------------------------- |
| `OpenIdOptions` | Opções de um provedor OpenID Connect genérico; base dos presets                               |
| `EntraOptions`  | Preset do Microsoft Entra ID: `TenantId`, `Instance`, `AllowAnyTenant` e derivações do tenant |
| `GoogleOptions` | Preset do Google: `HostedDomain` e as convenções do Google                                    |

---

## 📝 Exemplos de Uso

### Aplicação web com login corporativo (Entra)

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration);
builder.Services.AddAuthorization();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/perfil", (ClaimsPrincipal user) => new
{
  Nome = user.Identity?.Name,                 // preferred_username
  Id = user.FindFirst("oid")?.Value,          // id do usuário no tenant
  Papeis = user.FindAll("roles").Select(claim => claim.Value)
}).RequireAuthorization();

app.MapGet("/login", () => Results.Challenge(
  new AuthenticationProperties { RedirectUri = "/" },
  ["Entra"]
));

app.MapGet("/logout", () => Results.SignOut(
  new AuthenticationProperties { RedirectUri = "/" },
  [CookieAuthenticationDefaults.AuthenticationScheme, "Entra"]
));
```

### Dois provedores na mesma aplicação

Os provedores compartilham o mesmo cookie; o primeiro registrado é o desafio padrão. Cada um responde nos
próprios [caminhos de retorno](#caminhos-de-retorno): registre `https://{host}/signin-entra` no Entra e
`https://{host}/signin-google` no Google. A tela de login escolhe o provedor pelo esquema:

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration);    // retorno em /signin-entra
builder.Services.AddTooarkGoogleSso(builder.Configuration);   // retorno em /signin-google

app.MapGet("/login/{provedor}", (string provedor) => Results.Challenge(
  new AuthenticationProperties { RedirectUri = "/" },
  [provedor]   // "Entra" ou "Google"
));
```

### API protegida por tokens do Entra

```csharp
builder.Services.AddTooarkEntraBearer(builder.Configuration);
builder.Services.AddAuthorization();

app.MapGet("/api/pedidos", () => Results.Ok()).RequireAuthorization();
```

### SaaS multi-tenant com Entra

```json
{
  "OpenId": {
    "Entra": {
      "TenantId": "organizations",
      "AllowAnyTenant": true,
      "ClientId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
      "ClientSecret": "segredo-do-registro-no-entra"
    }
  }
}
```

O login aceita qualquer organização; a política decide quais têm conta, pelo `tid`:

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration);

// Tenants com conta no SaaS; uma lista vazia não libera ninguém
var clientes = new HashSet<string>(
  builder.Configuration.GetSection("Clientes:Tenants").Get<string[]>() ?? [],
  StringComparer.OrdinalIgnoreCase);

builder.Services.AddAuthorization(options =>
  options.AddPolicy("Cliente", policy => policy.RequireAssertion(context =>
    context.User.FindFirst(EntraOptions.TenantIdClaimType)?.Value is { } tid && clientes.Contains(tid))));

app.MapGet("/painel", () => Results.Ok()).RequireAuthorization("Cliente");
```

Para um cadastro de clientes que muda com a aplicação no ar, consulte-o no `OnTokenValidated` (pelo
`ConfigureOpenIdConnect` ou `ConfigureJwtBearer`) e chame `context.Fail(...)` para um `tid` sem conta. Para um
conjunto pequeno e fixo de organizações, o [`AllowedTenants`](#lista-fechada-de-tenants--allowedtenants) resolve
na configuração, sem `AllowAnyTenant` e sem a política.

### Site e API na mesma aplicação (BFF)

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration);                  // OpenId:Entra    → cookie + desafio
builder.Services.AddTooarkEntraBearer(builder.Configuration, "EntraApi");   // OpenId:EntraApi → API

app.MapGet("/api/pedidos", () => Results.Ok())
  .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = "EntraApi" });
```

### Google restrito ao domínio da empresa

```json
{
  "OpenId": {
    "Google": {
      "ClientId": "1234567890-abc.apps.googleusercontent.com",
      "ClientSecret": "segredo",
      "HostedDomain": "tooark.com"
    }
  }
}
```

```csharp
builder.Services.AddTooarkGoogleSso(builder.Configuration);
```

### Cookie personalizado

Registre o cookie antes e informe `SignInScheme`; o pacote deixa de registrar o cookie padrão:

```csharp
builder.Services.AddAuthentication().AddCookie("AppCookie", options =>
{
  options.LoginPath = "/login";
  options.ExpireTimeSpan = TimeSpan.FromHours(8);
  options.SlidingExpiration = true;
});

builder.Services.AddTooarkEntraSso(builder.Configuration, configure: options => options.SignInScheme = "AppCookie");
```

### Ajuste fino do handler

O callback roda depois dos padrões Tooark, então pode sobrescrever qualquer um deles. Só as conferências do preset
que compõem com ele rodam depois: a do `hd` no Google e a da chave de assinatura do Entra com `AllowAnyTenant`.

```csharp
builder.Services.AddTooarkOpenIdSso(builder.Configuration, "Keycloak", options =>
{
  options.ConfigureOpenIdConnect = oidc =>
  {
    oidc.ResponseMode = OpenIdConnectResponseMode.Query;
    oidc.Events.OnTokenValidated = context =>
    {
      // enriquecer o principal, auditar o login...
      return Task.CompletedTask;
    };
  };
});
```

### Desenvolvimento contra um provedor local

```json
{
  "OpenId": {
    "Keycloak": {
      "Authority": "http://localhost:8080/realms/dev",
      "ClientId": "app-web",
      "RequireHttpsMetadata": false
    }
  }
}
```

### Várias instâncias ou contêineres

O cookie de sessão, os cookies de correlação e o `state` do login são protegidos pelo Data Protection do
ASP.NET Core. No padrão, cada instância tem as próprias chaves, e o login que começa numa instância e volta
por outra falha com `Correlation failed` ou `Unable to unprotect the message.State`. Compartilhe o key ring
com o `AddTooarkDataProtection` do
[`Tooark.Securities`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities/README.pt-BR.md):

```csharp
builder.Services.AddTooarkDataProtection(builder.Configuration);        // DataProtection → key ring compartilhado
builder.Services.AddTooarkEntraSso(builder.Configuration);              // OpenId:Entra    → cookie + desafio
```

```json
{
  "DataProtection": {
    "ApplicationName": "app-web",
    "RequirePersistentKeyStorage": true,
    "KeysPath": "/var/dataprotection/keys",
    "CertificatePath": "/var/dataprotection/certificado.pfx",
    "CertificatePassword": "senha-do-certificado"
  }
}
```

Com `RequirePersistentKeyStorage`, a aplicação não sobe sem o armazenamento das chaves. Os demais riscos de
várias instâncias estão em
[Clusters, contêineres e autoscale](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities/README.pt-BR.md#clusters-contêineres-e-autoscale).

Mesmo com uma instância só, recriar o contêiner sem armazenamento de chaves invalida todas as sessões e todos os
logins em andamento. Por isso os registros interativos (`AddTooarkOpenIdSso`, `AddTooarkEntraSso`,
`AddTooarkGoogleSso`) conferem no startup se há um armazenamento de chaves do Data Protection configurado
(`KeyManagementOptions.XmlRepository`), a mesma conferência da trava do `Tooark.Securities`.
`RequirePersistentKeyStorage`, na subseção do provedor (`OpenId:{nome}`), define o que acontece sem ele:

| Valor           | Em contêiner                                                        | Fora de contêiner |
| --------------- | ------------------------------------------------------------------- | ----------------- |
| `null` (padrão) | Um aviso no log, no startup                                         | Nada              |
| `true`          | O startup falha com `Options.OpenId.KeyStorageNotConfigured;{nome}` | Falha, igual      |
| `false`         | Nada, nem o aviso                                                   | Nada              |

```json
{
  "OpenId": {
    "Entra": {
      "TenantId": "11111111-1111-1111-1111-111111111111",
      "ClientId": "client-id",
      "RequirePersistentKeyStorage": true
    }
  }
}
```

- **Contêiner:** detectado por `DOTNET_RUNNING_IN_CONTAINER` (imagens oficiais do .NET) ou
  `KUBERNETES_SERVICE_HOST` (pod do Kubernetes), como no `Tooark.Securities`.
- **Quando roda:** no startup (`ValidateOnStart`), então vale um armazenamento registrado depois do provedor:
  `AddTooarkDataProtection` com `KeysPath` ou os callbacks de chaves, ou `services.AddDataProtection().PersistKeysTo*`.
  Sem host, roda no primeiro uso do Data Protection.
- **Mais de um provedor interativo:** o startup falha quando algum deles informa `true`. O aviso sai uma vez, com
  o nome dos provedores, e só quando nenhum deles informa `true` ou `false`.
- **O aviso** tem o nível `Warning` e a categoria `Tooark.Securities.OpenId.Options.OpenIdOptions`, que pode ser
  filtrada em `Logging:LogLevel`. Ele cita os provedores e a saída, e nada mais.
- **Com o `AddTooarkDataProtection`:** as duas travas conferem a mesma coisa, e vale a mais restritiva.
  `DataProtection:RequirePersistentKeyStorage: false` com `OpenId:{nome}:RequirePersistentKeyStorage: true` falha
  no startup.
- **API:** os registros `*Bearer` ignoram a opção, porque o handler `JwtBearer` não usa o Data Protection.
- **Limite:** a conferência só vê se existe um armazenamento de chaves. Um caminho local em cada réplica passa e
  continua sem compartilhar as chaves entre elas.

> ⚠️ **Previsto para a v6:** com a opção em `null`, a conferência deve passar a falhar no startup por padrão em
> contêiner, com `Options.OpenId.KeyStorageNotConfigured`, como o `AddTooarkDataProtection` já faz desde a v5. A
> aplicação que não depende de chaves persistentes informa `"RequirePersistentKeyStorage": false`; o valor já é
> aceito, então a mudança pode ser feita antes da v6.

---

## 📋 Dependências

| Pacote                                                                                                                                  | Versão | Descrição                                 |
| --------------------------------------------------------------------------------------------------------------------------------------- | ------ | ----------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                 | 5.x    | Exceções (`InternalServerErrorException`) |
| [`Microsoft.AspNetCore.Authentication.OpenIdConnect`](https://www.nuget.org/packages/Microsoft.AspNetCore.Authentication.OpenIdConnect) | 10.x   | Handler `OpenIdConnect` do ASP.NET Core   |
| [`Microsoft.AspNetCore.Authentication.JwtBearer`](https://www.nuget.org/packages/Microsoft.AspNetCore.Authentication.JwtBearer)         | 10.x   | Handler `JwtBearer` do ASP.NET Core       |

O pacote declara o framework compartilhado `Microsoft.AspNetCore.App`: ele existe para configurar os handlers
de autenticação do ASP.NET Core e não tem uso fora de uma aplicação ASP.NET Core.

---

## 🎯 Boas Práticas

1. **Um registro por aplicação no provedor** — site e API devem ter `ClientId` próprios; o BFF acima usa dois.
2. **Segredos fora do repositório** — Secret Manager em desenvolvimento, cofre ou variáveis de ambiente em
   produção (`OpenId__Entra__ClientSecret`).
3. **Tenant específico no Entra** — prefira o GUID do tenant a `common`/`organizations`; multi-tenant amplia a
   superfície de quem consegue autenticar. Com uma lista fechada, liste os tenants aceitos no `AllowedTenants`;
   com `AllowAnyTenant`, autorize por `tid` na aplicação.
4. **Confira o `hd` no Google** — `HostedDomain` faz isso; sem ele, qualquer conta Google entra.
5. **Não ligue `SaveTokens` sem necessidade** — os tokens vão para o cookie; ligue apenas quando a aplicação
   chama outras APIs em nome do usuário.
6. **Mantenha `MapInboundClaims = false`** — código novo consulta `sub`, `email`, `name`; ligue apenas para
   código legado preso aos `ClaimTypes.*`.
7. **`RequireHttpsMetadata = false` só em desenvolvimento** — e nunca no `appsettings.json` versionado; use
   `appsettings.Development.json`.
8. **Key ring compartilhado com mais de uma instância** — sem ele, o login falha quando o balanceador troca de
   instância no meio do fluxo. `RequirePersistentKeyStorage: true` no provedor impede a aplicação de subir sem
   armazenamento de chaves; veja [Várias instâncias ou contêineres](#várias-instâncias-ou-contêineres).

---

## ⚠️ Códigos de Erro e Soluções

Os erros de configuração são `InternalServerErrorException` lançadas **no registro** (`Program.cs`). A exceção é
`Options.OpenId.KeyStorageNotConfigured`, lançada **no startup**, quando o host sobe, porque o armazenamento de
chaves pode ser registrado depois do provedor. As rejeições de domínio, de tenant e de chave de assinatura
ocorrem na validação do token e resultam em falha de autenticação: 401 na API (`*Bearer`) e falha remota do
login no handler interativo (`*Sso`).

| Mensagem                                                          | Descrição                                                                 | Solução                                                                                   |
| ----------------------------------------------------------------- | ------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------- |
| `Options.Configuration.UnknownKey;OpenId:{nome};{chave}`          | Chave desconhecida na subseção do provedor (configuração estrita ligada)  | Corrija o nome da chave, ou tire-a da subseção                                            |
| `Options.OpenId.NameNotConfigured`                                | Nome do provedor vazio                                                    | Informe o nome (subseção e esquema) ao registrar                                          |
| `Options.OpenId.ClientIdNotConfigured`                            | `ClientId` ausente                                                        | Configure `ClientId` na subseção do provedor                                              |
| `Options.OpenId.ClientSecretNotConfigured`                        | `ClientSecret` ausente no SSO de um preset, conferido no início           | Informe-o na subseção, na `Action` ou num `PostConfigure<OpenIdConnectOptions>`           |
| `Options.OpenId.ConfigureNotRead;{tipo}`                          | `Configure` ou `PostConfigure` à parte das opções do provedor, não lido   | Use a subseção ou a `Action`, ou um `PostConfigure<OpenIdConnectOptions>` pelo nome       |
| `Options.OpenId.RegistrationOnly;{chave}`                         | A subseção mudou numa fonte de configuração adicionada depois             | Adicione a fonte antes do registro, ou informe o valor na `Action`                        |
| `Options.OpenId.AuthorityNotConfigured`                           | Sem `Authority` nem `MetadataAddress`                                     | Configure a `Authority` do provedor                                                       |
| `Options.OpenId.Authority.Invalid;{valor}`                        | `Authority` não é URL absoluta ou usa HTTP                                | Use `https://`; em desenvolvimento, `RequireHttpsMetadata = false`                        |
| `Options.OpenId.MetadataAddress.Invalid;{valor}`                  | `MetadataAddress` não é URL absoluta ou usa HTTP                          | Idem                                                                                      |
| `Options.OpenId.CallbackPath.Invalid;{valor}`                     | `CallbackPath` não começa com `/`                                         | Use um caminho relativo à raiz, ex.: `/signin-entra`                                      |
| `Options.OpenId.SignedOutCallbackPath.Invalid;{valor}`            | `SignedOutCallbackPath` não começa com `/`                                | Idem                                                                                      |
| `Options.OpenId.RemoteSignOutPath.Invalid;{valor}`                | `RemoteSignOutPath` não começa com `/`                                    | Idem                                                                                      |
| `Options.OpenId.CallbackPath.Duplicate;{caminho};{esquema}`       | Dois provedores do pacote no mesmo caminho                                | Informe um caminho próprio para um deles, ou deixe o derivado do nome                     |
| `Options.OpenId.Name.Invalid;{nome}`                              | Nome com caractere inválido em caminho derivado                           | Use letras, dígitos, `-`, `.`, `_` e `~`, ou informe os três caminhos                     |
| `Options.OpenId.ClockSkew.Invalid;{valor}`                        | `ClockSkewSeconds` negativo                                               | Use zero ou um valor positivo                                                             |
| `Options.OpenId.KeyStorageNotConfigured;{nome}`                   | `RequirePersistentKeyStorage = true` sem armazenamento de chaves          | Configure o armazenamento (`AddTooarkDataProtection`, `PersistKeysTo*`) ou use `false`    |
| `Options.OpenId.Entra.TenantIdNotConfigured`                      | `TenantId` ausente                                                        | Configure o GUID ou domínio do tenant                                                     |
| `Options.OpenId.Entra.Instance.Invalid;{valor}`                   | `Instance` não é URL HTTPS absoluta                                       | Use a instância da nuvem, ex.: `https://login.microsoftonline.com/`                       |
| `Options.OpenId.Entra.MultiTenantRequiresValidIssuers;{tenant}`   | Multi-tenant sem `ValidIssuers`, `AllowedTenants` nem `AllowAnyTenant`    | Liste os emissores ou tenants aceitos, ligue `AllowAnyTenant` ou use o GUID de um tenant  |
| `Options.OpenId.Entra.AllowAnyTenantRequiresMultiTenant;{tenant}` | `AllowAnyTenant` com um tenant específico                                 | Use `common`, `organizations` ou `consumers`, ou desligue `AllowAnyTenant`                |
| `Options.OpenId.Entra.AllowAnyTenantWithValidIssuers`             | `AllowAnyTenant` junto com `ValidIssuers`                                 | Escolha um: a lista fechada de emissores ou qualquer tenant                               |
| `Options.OpenId.Entra.AllowedTenantsRequiresMultiTenant;{tenant}` | `AllowedTenants` com um tenant específico                                 | Use `common`, `organizations` ou `consumers`, ou tire o `AllowedTenants`                  |
| `Options.OpenId.Entra.AllowedTenantsWithAllowAnyTenant`           | `AllowedTenants` junto com `AllowAnyTenant`                               | Escolha um: a lista fechada de tenants ou qualquer tenant                                 |
| `Options.OpenId.Entra.AllowedTenantsWithValidIssuers`             | `AllowedTenants` junto com `ValidIssuers`                                 | Escolha um: a lista de GUIDs de tenant ou a lista de emissores                            |
| `Options.OpenId.Entra.AllowedTenantInvalid;{valor}`               | Item em branco, repetido ou que não é GUID em `AllowedTenants`            | Use o GUID de cada tenant, uma vez só                                                     |
| `OpenId.HostedDomain.Invalid`                                     | Token de conta fora do `HostedDomain`                                     | Entrar com uma conta do domínio configurado                                               |
| `OpenId.Entra.Tenant.Invalid`                                     | Token sem `tid` GUID, ou de conta que o apelido recusa (`AllowAnyTenant`) | Entrar com uma conta aceita pelo `TenantId` configurado                                   |
| `OpenId.Entra.Tenant.NotAllowed`                                  | Token de um tenant fora do `AllowedTenants`                               | Entrar com uma conta de um tenant listado, ou incluir o tenant na lista                   |
| `OpenId.Entra.Issuer.Invalid`                                     | Emissor do token não confere com o `tid` dele (`AllowAnyTenant`)          | Confira a `Instance`; o token é de outra nuvem ou foi adulterado                          |
| `OpenId.Entra.SigningKey.Invalid`                                 | Chave que assinou o token é de outro tenant (`AllowAnyTenant`)            | O token foi assinado com a chave de outro tenant ou foi adulterado                        |

As recusas marcadas com `AllowAnyTenant` também ocorrem com `AllowedTenants`, que faz as mesmas conferências
depois da lista.

---

## 🤝 Contribuindo

Contribuições são bem-vindas! Comece pelo
[CONTRIBUTING.md](https://github.com/Tooark/nuget-tooark/blob/main/CONTRIBUTING.md) — ele cobre o fluxo de
desenvolvimento, as convenções de código e de commit e o checklist de pull request. Bugs e pedidos de
funcionalidade entram pelos [templates de issue](https://github.com/Tooark/nuget-tooark/issues/new/choose) do
repositório [Tooark](https://github.com/Tooark/nuget-tooark).

Ao participar, você concorda com o
[Código de Conduta](https://github.com/Tooark/nuget-tooark/blob/main/CODE_OF_CONDUCT.md).

---

## 🆘 Ajuda & Segurança

- ❓ **Dúvidas, bugs e ideias** — veja o
  [SUPPORT.md](https://github.com/Tooark/nuget-tooark/blob/main/SUPPORT.md) para escolher o canal certo
- 🔒 **Vulnerabilidades de segurança** — **não** abra issue pública; siga o
  [SECURITY.md](https://github.com/Tooark/nuget-tooark/blob/main/SECURITY.md)

---

## 💖 Apoie

Se o Tooark ajuda nos seus projetos, considere apoiar o desenvolvimento:

- 💙 [GitHub Sponsors](https://github.com/sponsors/paulosfjunior)
- ☕ [Ko-fi](https://ko-fi.com/paulosfjunior)

Cada contribuição ajuda a manter o projeto ativo e em evolução. Obrigado! 🙏

---

## 📄 Licença

Este projeto está licenciado sob a [Licença BSD 3-Clause](https://github.com/Tooark/nuget-tooark/blob/main/LICENSE).

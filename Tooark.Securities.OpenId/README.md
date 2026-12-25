# Tooark.Securities.OpenId

Library that standardizes how Tooark projects configure **OpenID Connect authentication** in ASP.NET Core, with
**SSO presets for Microsoft Entra ID and Google** and a generic path for any OIDC provider (Keycloak, Auth0,
Okta...).

The package **configures the native handlers** of ASP.NET Core — `OpenIdConnect`, `JwtBearer` and cookie — and
implements no protocol flow. There is no provider SDK, no authorization server, no code issuance and no PKCE
verification of its own: that territory belongs to OpenIddict, Duende and Keycloak. The value is in the
**configuration standard**: `code` flow with PKCE, token validation and claim mapping that are the same across
every project.

📖 **Docs:** [Tooark.Securities.OpenId on the site](https://tooark.com/nuget-tooark/packages/tooark.securities.openid.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities.OpenId/README.pt-BR.md)

---

## 📑 Contents

- [Overview](#-overview)
- [Installation](#-installation)
- [Configuration](#️-configuration)
- [Presets](#-presets)
- [Generic provider and custom presets](#-generic-provider-and-custom-presets)
- [Components](#-components)
- [Usage Examples](#-usage-examples)
- [Dependencies](#-dependencies)
- [Best Practices](#-best-practices)
- [Error Codes and Solutions](#️-error-codes-and-solutions)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 📖 Overview

Each provider is read from the **`OpenId:{name}`** subsection of `appsettings.json`, and the **name becomes the
authentication scheme** registered in ASP.NET Core. There are two handlers per provider:

| Method                      | Handler         | Usage                                                   |
| --------------------------- | --------------- | ------------------------------------------------------- |
| `AddTooark{Provider}Sso`    | `OpenIdConnect` | Interactive browser login, with the session in a cookie |
| `AddTooark{Provider}Bearer` | `JwtBearer`     | API that validates the token issued by the provider     |

The Tooark defaults applied to the handlers:

- **`code` flow with PKCE** — the package pins `authorization code` and turns PKCE on.
- **Claims with their OpenID Connect names** — `MapInboundClaims = false`: `sub`, `email` and `name` arrive as
  they are, without becoming `ClaimTypes.NameIdentifier` and the like.
- **Issuer, audience and lifetime validation** always on, with a configurable clock skew.
- **HTTPS required** for the discovery document, unless explicitly relaxed for development.
- **Callback paths per provider** — `/signin-{name}`, `/signout-callback-{name}` and `/signout-{name}`,
  derived from the scheme name, so several providers can live in the same application.
- **Fail at startup**: missing `ClientId`, `Authority`/tenant and secret, invalid addresses, a multi-tenant
  tenant without `ValidIssuers`, `AllowedTenants` or `AllowAnyTenant` and callback paths repeated across
  providers are reported on registration, not on the first login.

---

## 🔧 Installation

```bash
dotnet add package Tooark.Securities.OpenId
```

---

## ⚙️ Configuration

### appsettings.json

Every provider lives under `OpenId`, one per subsection. The presets have a default name (`Entra`, `Google`);
the generic provider uses the name you pass on registration.

```json
{
  "OpenId": {
    "Entra": {
      "TenantId": "11111111-2222-3333-4444-555555555555",
      "ClientId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
      "ClientSecret": "secret-from-the-entra-registration"
    },
    "Google": {
      "ClientId": "1234567890-abc.apps.googleusercontent.com",
      "ClientSecret": "secret-from-the-google-console",
      "HostedDomain": "tooark.com"
    },
    "Keycloak": {
      "Authority": "https://sso.example.com/realms/tooark",
      "ClientId": "app-web",
      "ClientSecret": "client-secret"
    }
  }
}
```

> Secrets go to the Secret Manager, environment variables or a vault — never to the repository. The
> equivalent environment key is `OpenId__Entra__ClientSecret`.

### Program.cs

```csharp
using Tooark.Securities.OpenId.Injections;

var builder = WebApplication.CreateBuilder(args);

// Login with Entra ID (web application)
builder.Services.AddTooarkEntraSso(builder.Configuration);

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
```

Every method accepts the provider name and a programmatic configuration action, applied on top of
`appsettings.json`:

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration, "EntraCorp", options =>
{
  options.Scopes = ["openid", "profile", "email", "User.Read"];
  options.Prompt = "select_account";
});
```

### Where the options come from

The provider options come from two places, both read at registration: the `OpenId:{name}` subsection and the `Action`
of the registration. They build the handler there and do not go through the options system:

- a separate `services.Configure` or `PostConfigure` of the type of a registered provider (`EntraOptions`,
  `GoogleOptions` or your own preset) or of `OpenIdOptions`, with or without a name, stops the host from starting with
  `Options.OpenId.ConfigureNotRead;{type}`, instead of being ignored. This includes a `Configure` the application made
  only to read the type through its own `IOptions<T>`: read the section directly instead;
- a configuration source added after the registration that changes the subsection stops it with
  `Options.OpenId.RegistrationOnly;{key}`, such as `Options.OpenId.RegistrationOnly;OpenId:Entra:ClientId`.

Without a host, as in a console application that builds the `ServiceProvider` itself, this is checked when the handler
options are built, on the first login or the first authenticated request; to get the failure right after building the
container, call `provider.GetService<IStartupValidator>()?.Validate()`. To adjust the handler after the registration,
use the native options with the provider name. The client secret of a preset is checked when the application starts,
on the final handler options, so it can come from a vault this way:

```csharp
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

builder.Services.AddTooarkEntraSso(builder.Configuration);

builder.Services.PostConfigure<OpenIdConnectOptions>("Entra", oidc =>
  oidc.ClientSecret = secretStore.Get("entra-client-secret"));
```

Without a secret in the subsection, the `Action` or the native options, the host does not start
(`Options.OpenId.ClientSecretNotConfigured`); without a host, the failure comes on the first login. A secret in the
subsection or the `Action` wins over a `services.Configure<OpenIdConnectOptions>` registered before the registration,
and a `PostConfigure` wins over both. The `Tooark.Secrets` configuration source, added before the registration
(`builder.Configuration.AddTooarkSecretsAws()`, for example), also brings the secret to the subsection.

### `OpenIdOptions` properties

Apply to the presets and to the generic provider. The **SSO** and **Bearer** columns show in which handler the
property takes effect.

| Property                        | Type      | Default                    | SSO | Bearer | Description                                                                            |
| ------------------------------- | --------- | -------------------------- | :-: | :----: | -------------------------------------------------------------------------------------- |
| `Authority`                     | string?   | `null`                     |  ✔  |   ✔    | Issuer address; discovery is read from `/.well-known/openid-configuration`             |
| `MetadataAddress`               | string?   | `null`                     |  ✔  |   ✔    | Explicit address of the discovery document, when outside the default path              |
| `ClientId`                      | string?   | `null`                     |  ✔  |   ✔    | Application identifier at the provider. **Required**                                   |
| `ClientSecret`                  | string?   | `null`                     |  ✔  |        | Application secret. Required in the presets; optional in the generic one (PKCE)        |
| `Scopes`                        | string[]? | `openid profile email`     |  ✔  |        | Requested scopes. `openid` is always included                                          |
| `UsePkce`                       | bool      | `true`                     |  ✔  |        | PKCE on the code exchange. Turn off only for providers without support                 |
| `CallbackPath`                  | string?   | `/signin-{name}`           |  ✔  |        | Redirect URI registered at the provider: `https://{host}/signin-{name}`                |
| `SignedOutCallbackPath`         | string?   | `/signout-callback-{name}` |  ✔  |        | Return after logging out at the provider                                               |
| `RemoteSignOutPath`             | string?   | `/signout-{name}`          |  ✔  |        | Logout started at the provider (front-channel), when used                              |
| `SignInScheme`                  | string?   | `null`                     |  ✔  |        | Session scheme. Null registers the default cookie (`Cookies`) once                     |
| `SaveTokens`                    | bool      | `false`                    |  ✔  |   ✔    | Keeps the tokens in the session (bigger cookie). Turn on only to call other APIs       |
| `GetClaimsFromUserInfoEndpoint` | bool      | `false`                    |  ✔  |        | Complements the claims by querying the userinfo endpoint                               |
| `RequireHttpsMetadata`          | bool      | `true`                     |  ✔  |   ✔    | Rejects `http://` in Authority/MetadataAddress. Turn off only in development           |
| `MapInboundClaims`              | bool      | `false`                    |  ✔  |   ✔    | Renames claims to the legacy `ClaimTypes.*` types. Turn on only for legacy code        |
| `NameClaimType`                 | string    | `name`                     |  ✔  |   ✔    | Claim of `User.Identity.Name`. Presets: `preferred_username` (Entra), `email` (Google) |
| `RoleClaimType`                 | string    | `roles`                    |  ✔  |   ✔    | Claim of `User.IsInRole`                                                               |
| `ValidIssuers`                  | string[]? | `null`                     |  ✔  |   ✔    | Accepted issuers, besides the one published in discovery. Presets derive their own     |
| `ValidAudiences`                | string[]? | `null`                     |  ✔  |   ✔    | Accepted audiences. Bearer: default `ClientId`; Entra adds `api://{ClientId}`          |
| `ClockSkewSeconds`              | int       | `300`                      |  ✔  |   ✔    | Clock skew tolerance in lifetime validation                                            |
| `Prompt`                        | string?   | `null`                     |  ✔  |        | `prompt` parameter of the login screen (`login`, `select_account`...)                  |
| `RequirePersistentKeyStorage`   | bool?     | `null`                     |  ✔  |        | Key storage: `null` warns in container, `true` fails without it, `false` turns it off  |
| `DisplayName`                   | string?   | scheme name                |  ✔  |        | Name in the external login provider lists. Presets: `Microsoft Entra ID`, `Google`     |
| `ConfigureOpenIdConnect`        | Action?   | `null`                     |  ✔  |        | Callback over `OpenIdConnectOptions`, run after the Tooark defaults                    |
| `ConfigureJwtBearer`            | Action?   | `null`                     |     |   ✔    | Callback over `JwtBearerOptions`, run after the Tooark defaults                        |

> The issuers in `ValidIssuers` **add to** the issuer of the discovery document, which the handler always
> accepts. `ValidAudiences` in the interactive handler only complements the `ClientId`, which is the audience of
> the `id_token` by definition.

### Callback paths

Each interactive login provider answers on its own paths, derived from the lowercased scheme name
(`Entra` → `/signin-entra`). A value set in the provider subsection takes precedence over the default.

| Property                | Default                    | Registration at the provider                                     |
| ----------------------- | -------------------------- | ---------------------------------------------------------------- |
| `CallbackPath`          | `/signin-{name}`           | Redirect URI: `https://{host}/signin-entra`                      |
| `SignedOutCallbackPath` | `/signout-callback-{name}` | Post-logout return address                                       |
| `RemoteSignOutPath`     | `/signout-{name}`          | Front-channel logout URL, when the application uses that feature |

- **One owner per path.** The handler that receives another provider's callback cannot unprotect its `state`
  and fails the login. That is why registration fails with `Options.OpenId.CallbackPath.Duplicate;{path};{scheme}`
  when two providers registered by the package would answer on the same path: any of the three, set or
  derived, compared case-insensitively; two paths of the same provider count as well. The message names the
  provider that already handles the path.
  Providers the application registers directly with `AddOpenIdConnect` are not covered by this check.
- **Name in the path.** The name goes into the path without encoding: when any path is derived, it may only
  contain ASCII letters, digits, `-`, `.`, `_` and `~`. A name with a space, a slash or an accent fails on
  registration with `Options.OpenId.Name.Invalid;{name}`; to use it, set the three paths.
- **API handler.** `JwtBearer` has no callback paths and is not part of the check.

> **Coming from 4.x:** every provider used `/signin-oidc`, `/signout-callback-oidc` and `/signout-oidc`.
> Register the new redirect URI at the provider (`https://{host}/signin-entra`) or pin the old paths in the
> provider subsection — with a single provider, there is no conflict:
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

### Default schemes

The **first registered provider** sets the ASP.NET Core default schemes, and only when the application has not
set them yet:

| Method    | `DefaultScheme`                      | `DefaultChallengeScheme` |
| --------- | ------------------------------------ | ------------------------ |
| `*Sso`    | cookie (`SignInScheme` or `Cookies`) | the provider             |
| `*Bearer` | the provider                         | —                        |

For mixed scenarios (site + API in the same application), register both with different names and point to the
scheme in the API endpoints with `[Authorize(AuthenticationSchemes = "EntraApi")]`, or set the defaults
explicitly in `AddAuthentication(options => ...)` — whatever the application sets is preserved.

---

## 🔑 Presets

### Microsoft Entra ID — `EntraOptions`

| Property         | Type      | Default                              | Description                                                                                      |
| ---------------- | --------- | ------------------------------------ | ------------------------------------------------------------------------------------------------ |
| `TenantId`       | string?   | `null`                               | Tenant GUID or domain. **Required**                                                              |
| `Instance`       | string    | `https://login.microsoftonline.com/` | Change only for sovereign clouds (`login.microsoftonline.us`...)                                 |
| `AllowedTenants` | string[]? | `null`                               | With `common`, `organizations` or `consumers`, accepts only the tenants with the listed GUIDs    |
| `AllowAnyTenant` | bool      | `false`                              | With `common`, `organizations` or `consumers`, accepts any tenant without listing `ValidIssuers` |

Preset derivations:

- `Authority` = `{Instance}{TenantId}/v2.0` (an explicit `Authority` takes precedence).
- `NameClaimType` = `preferred_username` (UPN/login email); `RoleClaimType` = `roles` (app roles).
- `ValidIssuers` = the tenant's v2 issuer **and** the v1 issuer (`https://sts.windows.net/{tenant}/`), in the
  public cloud. APIs registered without `requestedAccessTokenVersion: 2` receive v1 tokens — and the v1 issuer
  only matches when `TenantId` is the **GUID**.
- `ValidAudiences` (Bearer) = `{ClientId}` **and** `api://{ClientId}`, the default Application ID URI. A custom
  URI must be provided in `ValidAudiences`.
- **Multi-tenant** (`TenantId` = `common`, `organizations` or `consumers`): the discovery document publishes an
  issuer with the `{tenantid}` placeholder, which never matches. The preset fails at startup without exactly one
  of these ways out:

  | Way out          | Who gets in                           |
  | ---------------- | ------------------------------------- |
  | `ValidIssuers`   | A closed list, by issuer URL          |
  | `AllowedTenants` | A closed list, by tenant GUID (below) |
  | `AllowAnyTenant` | Any organization, for a SaaS (below)  |

  Two of them together also fail at startup.
- `ClientSecret` is required for SSO: Entra does not exchange the code of a web application without the secret
  (`AADSTS7000218`).

Out of scope: Graph API, distributed token cache and the on-behalf-of flow require `Microsoft.Identity.Web`.
The criterion for a package of its own is "requires the provider SDK" — in that case, a `Tooark.Securities.Entra`
satellite.

#### Any tenant — `AllowAnyTenant`

With `AllowAnyTenant = true` and a multi-tenant alias, the package checks the issuer of each token against the
tenant the token itself declares (`tid` claim), in both the interactive and the API handler. It accepts, by
exact match, `{Instance}{tid}/v2.0` and, in the public cloud, the v1 issuer `https://sts.windows.net/{tid}/`.
The alias restricts the kind of account:

| `TenantId`      | Accepts                                                                        |
| --------------- | ------------------------------------------------------------------------------ |
| `common`        | Any tenant, including Microsoft personal accounts                              |
| `organizations` | Any organization; rejects personal accounts (`EntraOptions.ConsumersTenantId`) |
| `consumers`     | Personal accounts only                                                         |

- A token without a GUID `tid`, from a kind of account the alias rejects or with an issuer that does not match
  its `tid` fails validation (401 in the API, remote failure on login), with `OpenId.Entra.Tenant.Invalid` or
  `OpenId.Entra.Issuer.Invalid`.
- The key that signed the token is checked too, like `EnableAadSigningKeyIssuerValidation` from
  `Microsoft.IdentityModel.Validators` does. The Entra JWKS publishes the issuer of each key (the `issuer`
  property, with the `{tenantid}` placeholder in the shared keys); the token is rejected with
  `OpenId.Entra.SigningKey.Invalid` when that issuer, with the placeholder replaced by the token's `tid`, is not the
  token issuer. A key exclusive to one tenant, such as the personal accounts' keys, does not sign for another. A
  key without `issuer` in the JWKS passes without this check. The key issuer is also accepted when it equals the
  issuer of the discovery document, with the placeholder replaced: that covers the v1 token
  (`https://sts.windows.net/{tid}/`), whose issuer no key of the v2 JWKS publishes. The check runs even with
  `ValidateIssuerSigningKey` off.
- It does not combine with `ValidIssuers`, with `AllowedTenants` nor with a specific tenant (GUID or domain): the
  three combinations fail at startup.
- The issuer validator goes into `TokenValidationParameters.IssuerValidator` before `ConfigureOpenIdConnect` and
  `ConfigureJwtBearer`, which can replace it. The signing key check goes into
  `IssuerSigningKeyValidatorUsingConfiguration` after them and composes with what the callback leaves there or in
  `IssuerSigningKeyValidator`: the check runs first, then the application's validator.
- The app registration in Entra must accept accounts from other directories.

> **"Any tenant" is authentication only.** It proves the token is legitimate and came from Entra, not that the
> organization is a customer. Which tenants have an account in the SaaS stays an authorization decision of the
> application, by the `tid` claim (`EntraOptions.TenantIdClaimType`) — see
> [Multi-tenant SaaS with Entra](#multi-tenant-saas-with-entra).

#### Closed list of tenants — `AllowedTenants`

For an application open to a few known organizations, list the GUIDs of their tenants with a multi-tenant alias:

```json
{
  "OpenId": {
    "Entra": {
      "TenantId": "organizations",
      "AllowedTenants": [ "11111111-1111-1111-1111-111111111111", "22222222-2222-2222-2222-222222222222" ],
      "ClientId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
      "ClientSecret": "secret-from-the-entra-registration"
    }
  }
}
```

- The package reads the tenant from the token (`tid` claim, a GUID) and rejects a tenant that is not in the list
  with `OpenId.Entra.Tenant.NotAllowed` (401 in the API, remote failure on login). After that, the checks of
  `AllowAnyTenant` apply: the alias rule (with `organizations`, personal accounts are rejected even when listed),
  the exact match of the issuer with the tenant's v2 issuer or, in the public cloud, its v1 issuer, and the check
  of the key that signed the token.
- Compared with `ValidIssuers`: GUIDs instead of URLs, the v1 and v2 issuers of each tenant covered at once, and
  the signing key check, which the `ValidIssuers` path does not have.
- Each item is the tenant GUID (`11111111-2222-3333-4444-555555555555`), case-insensitive. A blank, repeated or
  non-GUID item fails at startup with `Options.OpenId.Entra.AllowedTenantInvalid;{value}`. An empty list is the
  same as not providing it.
- It does not combine with a specific tenant, with `ValidIssuers` nor with `AllowAnyTenant`: each combination
  fails at startup.
- The list is read on registration. A customer registry that changes while the application is running stays an
  authorization decision, with `AllowAnyTenant` and the `tid` policy — see
  [Multi-tenant SaaS with Entra](#multi-tenant-saas-with-entra).

### Google — `GoogleOptions`

| Property       | Type    | Default | Description                                                            |
| -------------- | ------- | ------- | ---------------------------------------------------------------------- |
| `HostedDomain` | string? | `null`  | Google Workspace domain the login is restricted to (e.g. `tooark.com`) |

Preset derivations:

- `Authority` = `https://accounts.google.com`.
- `NameClaimType` = `email`.
- `ValidIssuers` = `https://accounts.google.com` **and** `accounts.google.com` — Google uses both forms.
- `HostedDomain`: sent as the `hd` parameter on the login screen **and checked against the token's `hd` claim**.
  The hint on the screen restricts nothing by itself; accounts from another domain and personal accounts
  (without the claim) are rejected with `OpenId.HostedDomain.Invalid`. The check is part of the token validation, so
  it holds even when the application replaces `Events`, sets `EventsType` or assigns `OnTokenValidated` after the
  registration. With `EventsType`, change the `TokenValidationParameters` only in the package callback
  (`ConfigureOpenIdConnect` or `ConfigureJwtBearer`): replacing them, or their `TypeValidator`, after the registration
  removes the check. The `hd` parameter of the login screen is sent by an event and is not sent with `EventsType`: in
  that case, set it in `ConfigureOpenIdConnect` with `oidc.AdditionalAuthorizationParameters["hd"] = "tooark.com"`.
- `ClientSecret` is required for SSO.
- **Bearer**: validates Google's `id_token` (JWT with `aud` = `ClientId`). Google's access token is opaque and
  does not go through this handler.

---

## 🧩 Generic provider and custom presets

For any OpenID Connect provider, provide the `Authority` and register by name:

```csharp
builder.Services.AddTooarkOpenIdSso(builder.Configuration, "Keycloak");
builder.Services.AddTooarkOpenIdBearer(builder.Configuration, "Keycloak");
```

For a provider with its own conventions, inherit from `OpenIdOptions` and override what you need — that is
exactly how `EntraOptions` and `GoogleOptions` are built:

```csharp
public class KeycloakOptions : OpenIdOptions
{
  public string? BaseUrl { get; set; }
  public string? Realm { get; set; }

  // Derives the Authority when not provided
  public override string? Authority
  {
    get => base.Authority ?? (Realm is null ? null : $"{BaseUrl}/realms/{Realm}");
    set => base.Authority = value;
  }

  // Own validations, besides the common ones
  public override void Validate(bool interactive)
  {
    if (string.IsNullOrWhiteSpace(Realm))
    {
      throw new InternalServerErrorException("Options.OpenId.Keycloak.RealmNotConfigured");
    }

    base.Validate(interactive);
  }

  // Extra behavior on the handler (the consumer callback already ran inside base)
  public override void ConfigureHandler(OpenIdConnectOptions target)
  {
    base.ConfigureHandler(target);

    // The claim actions read the userinfo response: without it, they map nothing
    target.GetClaimsFromUserInfoEndpoint = true;
    target.ClaimActions.MapJsonSubKey("realm_roles", "realm_access", "roles");
  }
}

builder.Services.AddTooarkOpenIdSso<KeycloakOptions>(builder.Configuration, "Keycloak");
```

ASP.NET Core runs the `ClaimActions` only on the JSON of the userinfo endpoint, never on the token: the example turns
`GetClaimsFromUserInfoEndpoint` on, and Keycloak must include the roles in the userinfo (the "Add to userinfo" switch
of the realm roles mapper).

Available virtual members: `Authority`, `ResolveValidIssuers()`, `ResolveValidAudiences()`,
`ResolveIssuerValidator()`, `Validate(bool interactive)`, `ConfigureHandler(OpenIdConnectOptions)` and
`ConfigureHandler(JwtBearerOptions)`. The validator from `ResolveIssuerValidator()` is applied to both handlers
before the consumer callbacks and, when there is one, alone decides which issuer is accepted.

---

## 📦 Components

### Dependency Injection Extensions

| Method                              | Handler         | Default section | Default scheme |
| ----------------------------------- | --------------- | --------------- | -------------- |
| `AddTooarkEntraSso()`               | `OpenIdConnect` | `OpenId:Entra`  | `Entra`        |
| `AddTooarkEntraBearer()`            | `JwtBearer`     | `OpenId:Entra`  | `Entra`        |
| `AddTooarkGoogleSso()`              | `OpenIdConnect` | `OpenId:Google` | `Google`       |
| `AddTooarkGoogleBearer()`           | `JwtBearer`     | `OpenId:Google` | `Google`       |
| `AddTooarkOpenIdSso()`              | `OpenIdConnect` | `OpenId:{name}` | `{name}`       |
| `AddTooarkOpenIdBearer()`           | `JwtBearer`     | `OpenId:{name}` | `{name}`       |
| `AddTooarkOpenIdSso<TOptions>()`    | `OpenIdConnect` | `OpenId:{name}` | `{name}`       |
| `AddTooarkOpenIdBearer<TOptions>()` | `JwtBearer`     | `OpenId:{name}` | `{name}`       |

Common signature: `(IConfiguration configuration, string name, Action<TOptions>? configure = null)` — in the
presets, `name` has a default value. All of them return `IServiceCollection`.

### Options

| Class           | Description                                                                                    |
| --------------- | ---------------------------------------------------------------------------------------------- |
| `OpenIdOptions` | Options of a generic OpenID Connect provider; base of the presets                              |
| `EntraOptions`  | Microsoft Entra ID preset: `TenantId`, `Instance`, `AllowAnyTenant` and the tenant derivations |
| `GoogleOptions` | Google preset: `HostedDomain` and Google's conventions                                         |

---

## 📝 Usage Examples

### Web application with corporate login (Entra)

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration);
builder.Services.AddAuthorization();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/profile", (ClaimsPrincipal user) => new
{
  Name = user.Identity?.Name,                 // preferred_username
  Id = user.FindFirst("oid")?.Value,          // user id in the tenant
  Roles = user.FindAll("roles").Select(claim => claim.Value)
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

### Two providers in the same application

The providers share the same cookie; the first registered is the default challenge. Each one answers on its
own [callback paths](#callback-paths): register `https://{host}/signin-entra` at Entra and
`https://{host}/signin-google` at Google. The login screen picks the provider by scheme:

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration);    // callback on /signin-entra
builder.Services.AddTooarkGoogleSso(builder.Configuration);   // callback on /signin-google

app.MapGet("/login/{provider}", (string provider) => Results.Challenge(
  new AuthenticationProperties { RedirectUri = "/" },
  [provider]   // "Entra" or "Google"
));
```

### API protected by Entra tokens

```csharp
builder.Services.AddTooarkEntraBearer(builder.Configuration);
builder.Services.AddAuthorization();

app.MapGet("/api/orders", () => Results.Ok()).RequireAuthorization();
```

### Multi-tenant SaaS with Entra

```json
{
  "OpenId": {
    "Entra": {
      "TenantId": "organizations",
      "AllowAnyTenant": true,
      "ClientId": "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee",
      "ClientSecret": "secret-from-the-entra-registration"
    }
  }
}
```

The login accepts any organization; the policy decides which ones have an account, by `tid`:

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration);

// Tenants with an account in the SaaS; an empty list lets nobody in
var customers = new HashSet<string>(
  builder.Configuration.GetSection("Customers:Tenants").Get<string[]>() ?? [],
  StringComparer.OrdinalIgnoreCase);

builder.Services.AddAuthorization(options =>
  options.AddPolicy("Customer", policy => policy.RequireAssertion(context =>
    context.User.FindFirst(EntraOptions.TenantIdClaimType)?.Value is { } tid && customers.Contains(tid))));

app.MapGet("/dashboard", () => Results.Ok()).RequireAuthorization("Customer");
```

For a customer registry that changes while the application is running, query it in `OnTokenValidated` (through
`ConfigureOpenIdConnect` or `ConfigureJwtBearer`) and call `context.Fail(...)` for a `tid` without an account.
For a small, fixed set of organizations, [`AllowedTenants`](#closed-list-of-tenants--allowedtenants) does it in
the configuration, without `AllowAnyTenant` and without the policy.

### Site and API in the same application (BFF)

```csharp
builder.Services.AddTooarkEntraSso(builder.Configuration);                  // OpenId:Entra    → cookie + challenge
builder.Services.AddTooarkEntraBearer(builder.Configuration, "EntraApi");   // OpenId:EntraApi → API

app.MapGet("/api/orders", () => Results.Ok())
  .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = "EntraApi" });
```

### Google restricted to the company domain

```json
{
  "OpenId": {
    "Google": {
      "ClientId": "1234567890-abc.apps.googleusercontent.com",
      "ClientSecret": "secret",
      "HostedDomain": "tooark.com"
    }
  }
}
```

```csharp
builder.Services.AddTooarkGoogleSso(builder.Configuration);
```

### Custom cookie

Register the cookie first and provide `SignInScheme`; the package stops registering the default cookie:

```csharp
builder.Services.AddAuthentication().AddCookie("AppCookie", options =>
{
  options.LoginPath = "/login";
  options.ExpireTimeSpan = TimeSpan.FromHours(8);
  options.SlidingExpiration = true;
});

builder.Services.AddTooarkEntraSso(builder.Configuration, configure: options => options.SignInScheme = "AppCookie");
```

### Fine-tuning the handler

The callback runs after the Tooark defaults, so it can override any of them. Only the preset checks that compose
with it run afterwards: the Google `hd` check and the Entra signing key check with `AllowAnyTenant`.

```csharp
builder.Services.AddTooarkOpenIdSso(builder.Configuration, "Keycloak", options =>
{
  options.ConfigureOpenIdConnect = oidc =>
  {
    oidc.ResponseMode = OpenIdConnectResponseMode.Query;
    oidc.Events.OnTokenValidated = context =>
    {
      // enrich the principal, audit the login...
      return Task.CompletedTask;
    };
  };
});
```

### Development against a local provider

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

### Multiple instances or containers

The session cookie, the correlation cookies and the login `state` are protected by ASP.NET Core Data
Protection. By default each instance has its own keys, and a login that starts on one instance and comes back
through another fails with `Correlation failed` or `Unable to unprotect the message.State`. Share the key ring
with `AddTooarkDataProtection` from
[`Tooark.Securities`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities/README.md):

```csharp
builder.Services.AddTooarkDataProtection(builder.Configuration);        // DataProtection → shared key ring
builder.Services.AddTooarkEntraSso(builder.Configuration);              // OpenId:Entra    → cookie + challenge
```

```json
{
  "DataProtection": {
    "ApplicationName": "app-web",
    "RequirePersistentKeyStorage": true,
    "KeysPath": "/var/dataprotection/keys",
    "CertificatePath": "/var/dataprotection/certificate.pfx",
    "CertificatePassword": "certificate-password"
  }
}
```

With `RequirePersistentKeyStorage`, the application does not start without the key storage. The other risks of
multiple instances are in
[Clusters, containers and autoscaling](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities/README.md#clusters-containers-and-autoscaling).

Even with a single instance, recreating the container without a key storage invalidates every session and every
login in progress. That is why the interactive registrations (`AddTooarkOpenIdSso`, `AddTooarkEntraSso`,
`AddTooarkGoogleSso`) check on startup that a Data Protection key storage is configured
(`KeyManagementOptions.XmlRepository`), the same check as the `Tooark.Securities` guard.
`RequirePersistentKeyStorage`, in the provider subsection (`OpenId:{name}`), sets what happens without one:

| Value            | In a container                                                     | Outside a container |
| ---------------- | ------------------------------------------------------------------ | ------------------- |
| `null` (default) | A warning in the log on startup                                    | Nothing             |
| `true`           | Startup fails with `Options.OpenId.KeyStorageNotConfigured;{name}` | Fails, the same     |
| `false`          | Nothing, not even the warning                                      | Nothing             |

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

- **Container:** detected by `DOTNET_RUNNING_IN_CONTAINER` (official .NET images) or `KUBERNETES_SERVICE_HOST`
  (Kubernetes pod), as in `Tooark.Securities`.
- **When it runs:** on startup (`ValidateOnStart`), so a storage registered after the provider counts:
  `AddTooarkDataProtection` with `KeysPath` or the key callbacks, or `services.AddDataProtection().PersistKeysTo*`.
  Without a host, it runs on the first use of Data Protection.
- **More than one interactive provider:** the startup fails when any of them sets `true`. The warning comes out
  once, naming the providers, and only when none of them sets `true` or `false`.
- **The warning** has the `Warning` level and the category `Tooark.Securities.OpenId.Options.OpenIdOptions`, which
  can be filtered in `Logging:LogLevel`. It names the providers and the way out, nothing else.
- **With `AddTooarkDataProtection`:** the two guards check the same thing, and the stricter one wins.
  `DataProtection:RequirePersistentKeyStorage: false` with `OpenId:{name}:RequirePersistentKeyStorage: true` fails
  on startup.
- **API:** the `*Bearer` registrations ignore the option, because the `JwtBearer` handler does not use Data
  Protection.
- **Limit:** the check only sees that a key storage exists. A local path on each replica passes and still does not
  share the keys between them.

> ⚠️ **Planned for v6:** with the option in `null`, the check is planned to fail on startup by default in a
> container, with `Options.OpenId.KeyStorageNotConfigured`, as `AddTooarkDataProtection` already does since v5. An
> application that does not depend on persistent keys sets `"RequirePersistentKeyStorage": false`; the value is
> already accepted, so the change can be made before v6.

---

## 📋 Dependencies

| Package                                                                                                                                 | Version | Description                                 |
| --------------------------------------------------------------------------------------------------------------------------------------- | ------- | ------------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                 | 5.x     | Exceptions (`InternalServerErrorException`) |
| [`Microsoft.AspNetCore.Authentication.OpenIdConnect`](https://www.nuget.org/packages/Microsoft.AspNetCore.Authentication.OpenIdConnect) | 10.x    | ASP.NET Core `OpenIdConnect` handler        |
| [`Microsoft.AspNetCore.Authentication.JwtBearer`](https://www.nuget.org/packages/Microsoft.AspNetCore.Authentication.JwtBearer)         | 10.x    | ASP.NET Core `JwtBearer` handler            |

The package declares the `Microsoft.AspNetCore.App` shared framework: it exists to configure the ASP.NET Core
authentication handlers and has no use outside an ASP.NET Core application.

---

## 🎯 Best Practices

1. **One registration per application at the provider** — site and API must have their own `ClientId`; the BFF
   above uses two.
2. **Secrets out of the repository** — Secret Manager in development, a vault or environment variables in
   production (`OpenId__Entra__ClientSecret`).
3. **A specific tenant in Entra** — prefer the tenant GUID over `common`/`organizations`; multi-tenant widens the
   surface of who can authenticate. With a closed list, list the accepted tenants in `AllowedTenants`; with
   `AllowAnyTenant`, authorize by `tid` in the application.
4. **Check `hd` in Google** — `HostedDomain` does that; without it, any Google account gets in.
5. **Do not turn on `SaveTokens` without need** — the tokens go into the cookie; turn it on only when the
   application calls other APIs on behalf of the user.
6. **Keep `MapInboundClaims = false`** — new code reads `sub`, `email`, `name`; turn it on only for legacy code
   tied to `ClaimTypes.*`.
7. **`RequireHttpsMetadata = false` only in development** — and never in the versioned `appsettings.json`; use
   `appsettings.Development.json`.
8. **A shared key ring with more than one instance** — without it, the login fails when the load balancer
   switches instances in the middle of the flow. `RequirePersistentKeyStorage: true` in the provider keeps the
   application from starting without a key storage; see [Multiple instances or containers](#multiple-instances-or-containers).

---

## ⚠️ Error Codes and Solutions

Configuration errors are `InternalServerErrorException`s thrown **on registration** (`Program.cs`). The exception
is `Options.OpenId.KeyStorageNotConfigured`, thrown **on startup**, when the host starts, because the key storage
can be registered after the provider. The domain, tenant and signing key rejections happen during token
validation and result in an authentication failure: 401 in the API (`*Bearer`) and a remote login failure in the
interactive handler (`*Sso`).

| Message                                                           | Description                                                                         | Solution                                                                                |
| ----------------------------------------------------------------- | ----------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------- |
| `Options.Configuration.UnknownKey;OpenId:{name};{key}`            | Unknown key in the provider subsection (strict configuration on)                    | Fix the key name, or remove it from the subsection                                      |
| `Options.OpenId.NameNotConfigured`                                | Empty provider name                                                                 | Provide the name (subsection and scheme) on registration                                |
| `Options.OpenId.ClientIdNotConfigured`                            | Missing `ClientId`                                                                  | Configure `ClientId` in the provider subsection                                         |
| `Options.OpenId.ClientSecretNotConfigured`                        | Missing `ClientSecret` in a preset's SSO, checked at start on the handler options   | Set it in the subsection, the `Action` or a `PostConfigure<OpenIdConnectOptions>`       |
| `Options.OpenId.ConfigureNotRead;{type}`                          | A separate `Configure` or `PostConfigure` of the provider options, not read         | Use the subsection or the `Action`, or `PostConfigure<OpenIdConnectOptions>` by name    |
| `Options.OpenId.RegistrationOnly;{key}`                           | The subsection changed in a configuration source added after the registration       | Add the source before the registration, or set the value in the `Action`                |
| `Options.OpenId.AuthorityNotConfigured`                           | Neither `Authority` nor `MetadataAddress`                                           | Configure the provider's `Authority`                                                    |
| `Options.OpenId.Authority.Invalid;{value}`                        | `Authority` is not an absolute URL or uses HTTP                                     | Use `https://`; in development, `RequireHttpsMetadata = false`                          |
| `Options.OpenId.MetadataAddress.Invalid;{value}`                  | `MetadataAddress` is not an absolute URL or uses HTTP                               | Same as above                                                                           |
| `Options.OpenId.CallbackPath.Invalid;{value}`                     | `CallbackPath` does not start with `/`                                              | Use a root-relative path, e.g. `/signin-entra`                                          |
| `Options.OpenId.SignedOutCallbackPath.Invalid;{value}`            | `SignedOutCallbackPath` does not start with `/`                                     | Same as above                                                                           |
| `Options.OpenId.RemoteSignOutPath.Invalid;{value}`                | `RemoteSignOutPath` does not start with `/`                                         | Same as above                                                                           |
| `Options.OpenId.CallbackPath.Duplicate;{path};{scheme}`           | Two providers of the package on the same path                                       | Set a path of its own for one of them, or keep the one derived from the name            |
| `Options.OpenId.Name.Invalid;{name}`                              | Name with a character not valid in a derived path                                   | Use letters, digits, `-`, `.`, `_` and `~`, or set the three paths                      |
| `Options.OpenId.ClockSkew.Invalid;{value}`                        | Negative `ClockSkewSeconds`                                                         | Use zero or a positive value                                                            |
| `Options.OpenId.KeyStorageNotConfigured;{name}`                   | `RequirePersistentKeyStorage = true` without a Data Protection key storage          | Configure the key storage (`AddTooarkDataProtection`, `PersistKeysTo*`) or set `false`  |
| `Options.OpenId.Entra.TenantIdNotConfigured`                      | Missing `TenantId`                                                                  | Configure the tenant GUID or domain                                                     |
| `Options.OpenId.Entra.Instance.Invalid;{value}`                   | `Instance` is not an absolute HTTPS URL                                             | Use the cloud instance, e.g. `https://login.microsoftonline.com/`                       |
| `Options.OpenId.Entra.MultiTenantRequiresValidIssuers;{tenant}`   | Multi-tenant tenant without `ValidIssuers`, `AllowedTenants` or `AllowAnyTenant`    | List the accepted issuers or tenants, turn on `AllowAnyTenant` or use a tenant GUID     |
| `Options.OpenId.Entra.AllowAnyTenantRequiresMultiTenant;{tenant}` | `AllowAnyTenant` with a specific tenant                                             | Use `common`, `organizations` or `consumers`, or turn `AllowAnyTenant` off              |
| `Options.OpenId.Entra.AllowAnyTenantWithValidIssuers`             | `AllowAnyTenant` together with `ValidIssuers`                                       | Pick one: the closed list of issuers or any tenant                                      |
| `Options.OpenId.Entra.AllowedTenantsRequiresMultiTenant;{tenant}` | `AllowedTenants` with a specific tenant                                             | Use `common`, `organizations` or `consumers`, or remove `AllowedTenants`                |
| `Options.OpenId.Entra.AllowedTenantsWithAllowAnyTenant`           | `AllowedTenants` together with `AllowAnyTenant`                                     | Pick one: the closed list of tenants or any tenant                                      |
| `Options.OpenId.Entra.AllowedTenantsWithValidIssuers`             | `AllowedTenants` together with `ValidIssuers`                                       | Pick one: the list of tenant GUIDs or the list of issuers                               |
| `Options.OpenId.Entra.AllowedTenantInvalid;{value}`               | Blank, repeated or non-GUID item in `AllowedTenants`                                | Use the GUID of each tenant, once                                                       |
| `OpenId.HostedDomain.Invalid`                                     | Token from an account outside `HostedDomain`                                        | Sign in with an account of the configured domain                                        |
| `OpenId.Entra.Tenant.Invalid`                                     | Token without a GUID `tid`, or from an account the alias rejects (`AllowAnyTenant`) | Sign in with an account accepted by the configured `TenantId`                           |
| `OpenId.Entra.Tenant.NotAllowed`                                  | Token from a tenant outside `AllowedTenants`                                        | Sign in with an account of a listed tenant, or add the tenant to the list               |
| `OpenId.Entra.Issuer.Invalid`                                     | Token issuer does not match its `tid` (`AllowAnyTenant`)                            | Check `Instance`; the token is from another cloud or was tampered with                  |
| `OpenId.Entra.SigningKey.Invalid`                                 | Token signed with a key whose JWKS `issuer` is another tenant's (`AllowAnyTenant`)  | The token was signed with another tenant's key or was tampered with                     |

The rejections marked `AllowAnyTenant` also happen with `AllowedTenants`, which runs the same checks after the
list.

---

## 🤝 Contributing

Contributions are welcome! Start with
[CONTRIBUTING.md](https://github.com/Tooark/nuget-tooark/blob/main/CONTRIBUTING.md) — it covers the development
workflow, the coding and commit conventions and the pull request checklist. Bugs and feature requests go through
the [issue templates](https://github.com/Tooark/nuget-tooark/issues/new/choose) of the
[Tooark](https://github.com/Tooark/nuget-tooark) repository.

By participating you agree to the
[Code of Conduct](https://github.com/Tooark/nuget-tooark/blob/main/CODE_OF_CONDUCT.md).

---

## 🆘 Help & Security

- ❓ **Questions, bugs, feature ideas** — see
  [SUPPORT.md](https://github.com/Tooark/nuget-tooark/blob/main/SUPPORT.md) for the right channel
- 🔒 **Security vulnerabilities** — do **not** open a public issue; follow
  [SECURITY.md](https://github.com/Tooark/nuget-tooark/blob/main/SECURITY.md)

---

## 💖 Support

If Tooark helps your projects, consider supporting its development:

- 💙 [GitHub Sponsors](https://github.com/sponsors/paulosfjunior)
- ☕ [Ko-fi](https://ko-fi.com/paulosfjunior)

Every contribution helps keep the project maintained and improving. Thank you! 🙏

---

## 📄 License

This project is licensed under the [BSD 3-Clause License](https://github.com/Tooark/nuget-tooark/blob/main/LICENSE).

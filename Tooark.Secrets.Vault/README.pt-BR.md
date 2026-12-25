# Tooark.Secrets.Vault

Provedor do [`Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Secrets) sobre o
**HashiCorp Vault** e o **OpenBao**: carrega os segredos do KV versão 2 no `IConfiguration` e implementa o
`ISecretService` sobre eles. O OpenBao mantém a API do Vault, então o mesmo pacote atende os dois.

O cliente é próprio, sobre a API HTTP, sem biblioteca de terceiros: cobre a leitura e a listagem do KV e a
autenticação por token, AppRole ou Kubernetes.

O modelo, as opções comuns e a conversão de nomes em chaves estão no
[README do `Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md). Este
README trata do que é próprio do Vault.

📖 **Documentação:** [Tooark.Secrets.Vault no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.secrets.vault.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets.Vault/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Autenticação](#-autenticação)
- [Política de acesso](#-política-de-acesso)
- [Comportamento no Vault](#-comportamento-no-vault)
- [Dependências](#-dependências)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Secrets.Vault
```

---

## ⚙️ Configuração

### appsettings.json

```json
{
  "Secrets": {
    "Address": "https://vault.empresa.com:8200",
    "Path": "arkuest/prod",
    "AuthMethod": "Kubernetes",
    "Role": "arkuest"
  }
}
```

### Program.cs

```csharp
using Tooark.Secrets.Vault.Injections;

// Segredos do KV na configuração, por cima do appsettings.json
builder.Configuration.AddTooarkSecretsVault();

// Leitura de segredos em execução, com cache
builder.Services.AddTooarkSecretsVault(builder.Configuration);
```

O `AddTooarkSecretsVault` do `IConfigurationBuilder` exige o `Path`. O do `IServiceCollection` registra o
`ISecretService`, que lê qualquer caminho do KV.

O registro do `IServiceCollection` lê a seção com a [configuração
estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita): uma chave
desconhecida falha ali. Os valores, com as variáveis `VAULT_*` e `BAO_*`, são conferidos no início da aplicação
(`ValidateOnStart`), com as opções finais: a seção, a `Action` e qualquer `services.Configure<VaultSecretsOptions>` ou
`PostConfigure` da aplicação. Um valor inválido impede o host de subir; sem host, a falha chega na primeira injeção do
serviço. Para receber a falha logo depois de montar o container, chame
`provider.GetService<IStartupValidator>()?.Validate()`. Só o primeiro registro vale: uma segunda chamada confere a
própria seção e não troca as opções nem o serviço.

Criar o `VaultSecretService` direto, sem o registro, valida as opções do mesmo jeito e falha com as mesmas chaves de
mensagem, como `Options.Secrets.Vault.AddressNotConfigured`. As variáveis `VAULT_*` e `BAO_*` só entram pelo registro
e pela fonte de configuração; o construtor usa as opções como vieram.

Para uma CA privada, um proxy ou um certificado de cliente (mTLS), crie o serviço com o seu handler:
`new VaultSecretService(handler, options)`. As chamadas ao cofre passam por ele; o handler continua seu, não é
descartado com o serviço, e vale o tempo de vida das conexões dele. O registro não usa esse construtor, mesmo com um
`HttpMessageHandler` no contêiner: registre o serviço antes do `AddTooarkSecretsVault`, que mantém o primeiro
`ISecretService` e continua registrando e validando as opções.

A fonte de configuração aceita o mesmo handler: `AddTooarkSecretsVault(handler, configure)`. A ação é obrigatória
nessa sobrecarga (passe `null` quando não usar), para que uma chamada com um argumento só nunca fique ambígua entre as
duas. O handler é usado só durante a carga e não é descartado depois dela.

```csharp
using Microsoft.Extensions.Options;
using Tooark.Secrets.Interfaces;
using Tooark.Secrets.Vault;
using Tooark.Secrets.Vault.Injections;
using Tooark.Secrets.Vault.Options;

var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
handler.SslOptions.RemoteCertificateValidationCallback = ValidarComACaDaEmpresa;

// A fonte de configuração e o serviço passam pelo mesmo handler
builder.Configuration.AddTooarkSecretsVault(handler, null);

builder.Services.AddSingleton<ISecretService>(provider =>
  new VaultSecretService(handler, provider.GetRequiredService<IOptions<VaultSecretsOptions>>()));
builder.Services.AddTooarkSecretsVault(builder.Configuration);
```

### De onde vêm as opções do `ISecretService`

As opções do `ISecretService` se somam a partir de três lugares e são conferidas juntas no início da aplicação. O
valor conferido no início vale até a aplicação reiniciar: uma recarga da configuração depois do início, como a de um
`appsettings.json` editado com a aplicação no ar, não chega às opções, nem pelo `IOptionsMonitor<T>`, nem aos
serviços, não é conferida e não derruba a aplicação.

**1. A seção** (`appsettings.json` ou as variáveis de ambiente `VAULT_ADDR` e `VAULT_TOKEN`, ou `BAO_ADDR` e
`BAO_TOKEN`):

```csharp
builder.Services.AddTooarkSecretsVault(builder.Configuration);
```

**2. A `Action` do registro**, que roda depois da leitura da seção:

```csharp
builder.Services.AddTooarkSecretsVault(builder.Configuration,
    options => options.Address = "https://cofre.empresa.com:8200");
```

**3. Um `services.Configure` ou `PostConfigure` à parte**:

```csharp
using Tooark.Secrets.Vault.Options;

builder.Services.AddTooarkSecretsVault(builder.Configuration);

// tokenStore: de onde a aplicação lê o token do cofre
builder.Services.PostConfigure<VaultSecretsOptions>(options => options.Token = tokenStore.Read());
```

Um `services.Configure` registrado antes do `AddTooarkSecretsVault` roda antes da leitura da seção: uma chave que
também está na seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima
dela.

A fonte de configuração (`builder.Configuration.AddTooarkSecretsVault()`) lê o cofre na montagem da configuração,
antes de o contêiner existir: ela não enxerga um `services.Configure` e confere as próprias opções ao ser adicionada.
Informe as opções dela na seção ou na `Action` dela.

### Propriedades de `VaultSecretsOptions`

Além das [opções comuns](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md#propriedades-de-secretsoptions):

| Propriedade             | Tipo    | Padrão                | Para que serve                                                                             |
| ----------------------- | ------- | --------------------- | ------------------------------------------------------------------------------------------ |
| `Address`               | string? | `null`                | Endereço do cofre; sem ele, `VAULT_ADDR` ou `BAO_ADDR`. Obrigatório                        |
| `Namespace`             | string? | `null`                | Namespace no Vault Enterprise ou no OpenBao; sem ele, `VAULT_NAMESPACE` ou `BAO_NAMESPACE` |
| `Mount`                 | string  | `secret`              | Caminho de montagem do KV versão 2                                                         |
| `Path`                  | string? | `null`                | Caminho no KV carregado na configuração, lido recursivamente                               |
| `AuthMethod`            | string  | `Token`               | Como a aplicação se autentica: `Token`, `AppRole` ou `Kubernetes`                          |
| `AuthMount`             | string? | `null`                | Caminho de montagem do método de autenticação; sem ele, `approle` ou `kubernetes`          |
| `Token`                 | string? | `null`                | Token, no método `Token`; sem ele, `VAULT_TOKEN` ou `BAO_TOKEN`                            |
| `RoleId`                | string? | `null`                | Role ID, no método `AppRole`                                                               |
| `SecretId`              | string? | `null`                | Secret ID, no método `AppRole`                                                             |
| `Role`                  | string? | `null`                | Role do cofre, no método `Kubernetes`                                                      |
| `KubernetesTokenPath`   | string  | token do pod (abaixo) | Arquivo com o token da conta de serviço enviado no login do método `Kubernetes`            |
| `RequestTimeoutSeconds` | int     | `100`                 | Tempo máximo de cada chamada HTTP ao cofre, em segundos                                    |

Endereço, token e namespace ausentes na configuração e no ajuste por código vêm das variáveis de ambiente do cliente
de linha de comando: primeiro as `VAULT_*`, depois as `BAO_*`. Um valor informado vale por cima delas.

- **`Address`**: ausente nos três lugares, a aplicação não sobe, com `Options.Secrets.Vault.AddressNotConfigured`; um
  valor que não é uma URL `http` ou `https` absoluta também impede, com `Options.Secrets.Vault.AddressInvalid;{valor}`.
  Um caminho no endereço é mantido: com `https://proxy.empresa.com/vault`, as chamadas vão para
  `https://proxy.empresa.com/vault/v1/...`.
- **`Namespace`**: vai no cabeçalho `X-Vault-Namespace` de todas as chamadas, inclusive a do login, e o KV e o método
  de autenticação são procurados dentro desse namespace.
- **`Mount`**: as leituras vão para `/v1/{Mount}/data/{caminho}` e as listagens para `/v1/{Mount}/metadata/{caminho}`,
  na fonte e no `ISecretService`. Só o KV versão 2 é suportado. Barras nas pontas são ignoradas (`/kv/` vale `kv`); um
  valor vazio, só com barras, com um trecho em branco ou com `.` e `..` impede a aplicação de subir, com
  `Options.Secrets.Vault.MountInvalid;{valor}`.
- **`Path`**: percorrido até 10 níveis abaixo dele, e cada campo de um segredo vira uma chave (veja
  [Comportamento no Vault](#-comportamento-no-vault)). Obrigatório para a fonte de configuração; sem ele, a aplicação
  não sobe, com `Options.Secrets.SourceNotConfigured`. O `ISecretService` não usa o `Path` e lê qualquer caminho do KV.
- **`AuthMethod`**: comparado sem diferenciar maiúsculas de minúsculas; outro valor impede a aplicação de subir, com
  `Options.Secrets.Vault.AuthMethodInvalid;{valor}`. Cada método exige as próprias credenciais nas opções finais:
  `Token` (`Options.Secrets.Vault.TokenNotConfigured`), `RoleId` e `SecretId`
  (`Options.Secrets.Vault.AppRoleNotConfigured`) ou `Role` (`Options.Secrets.Vault.KubernetesRoleNotConfigured`). A
  fonte de configuração e o `ISecretService` fazem cada um o próprio login. Veja [Autenticação](#-autenticação).
- **`AuthMount`**: o login vai para `/v1/auth/{AuthMount}/login`. Informe quando o método foi habilitado em outro
  caminho, como um caminho por cluster Kubernetes. Não é usado no método `Token`, mas é conferido em qualquer método:
  segue a mesma regra do `Mount`, com `Options.Secrets.Vault.AuthMountInvalid;{valor}`.
- **`Token`**: vai direto em cada chamada e não é renovado: quando expira ou é revogado, as leituras falham com
  `Secrets.AccessDenied`. Entregue pelo ambiente, e nunca pelo `appsettings.json` versionado.
- **`SecretId`**: é a credencial do login; entregue pelo ambiente. O mesmo Secret ID é usado em cada login, inclusive
  nos novos logins depois que o token expira, e a fonte e o `ISecretService` fazem um login cada: um Secret ID de uso
  único ou de validade curta faz um desses logins falhar, com `Secrets.Vault.LoginFailed`.
- **`KubernetesTokenPath`**: padrão `/var/run/secrets/kubernetes.io/serviceaccount/token`. O arquivo é lido a cada
  login, então um token que o Kubernetes renova no arquivo vale no login seguinte. A existência dele não é conferida
  com as opções: sem o arquivo, o login falha com `Secrets.Vault.KubernetesTokenNotFound;{caminho}`.
- **`RequestTimeoutSeconds`**: vale para cada login, leitura e listagem, na fonte e no `ISecretService`, com o handler
  padrão ou com o seu. Passado o prazo sem resposta, a chamada falha com `Secrets.OperationFailed`, com o
  `TaskCanceledException` na `InnerException`. O padrão, 100, é o do `HttpClient` do .NET. No `ISecretService`, é o
  prazo de cada chamada além do `CancellationToken` de quem chama: diminua para uma leitura desistir antes quando o
  cofre não responde. Na fonte, a carga inteira também para em `TimeoutSeconds` (30 por padrão), e vale o prazo que
  acabar primeiro. Aceita de 1 a 300 segundos; fora disso, a aplicação não sobe, com
  `Options.Secrets.Vault.RequestTimeoutInvalid;1;300`.

---

## 🔑 Autenticação

| Método       | Quando usar                        | Como funciona                                                                   |
| ------------ | ---------------------------------- | ------------------------------------------------------------------------------- |
| `Kubernetes` | Aplicação em um cluster Kubernetes | O token da conta de serviço do pod vai no login; nenhum segredo na configuração |
| `AppRole`    | Máquina, VM ou pipeline            | Role ID na configuração e Secret ID entregue pelo ambiente de implantação       |
| `Token`      | Desenvolvimento e testes           | O token vai direto nas requisições, sem login                                   |

O token de AppRole e de Kubernetes é obtido no primeiro uso. Quando o cofre o recusa, por ter expirado ou sido
revogado, o cliente faz um novo login e repete a requisição uma vez. O token do método `Token` não se renova.

---

## 🔒 Política de acesso

A política da identidade precisa ler os segredos e listar as pastas do caminho:

```hcl
path "secret/data/arkuest/prod/*" {
  capabilities = ["read"]
}

path "secret/data/arkuest/prod" {
  capabilities = ["read"]
}

path "secret/metadata/arkuest/prod/*" {
  capabilities = ["list"]
}

path "secret/metadata/arkuest/prod" {
  capabilities = ["list"]
}
```

---

## 🧭 Comportamento no Vault

- **Um campo, uma chave** — o campo `SecretKey` do segredo `arkuest/prod/Storage` vira `Storage:SecretKey`; os campos
  do segredo no próprio `Path` ficam na raiz.
- **Leitura recursiva** — o `Path` é percorrido pasta a pasta, até 10 níveis. Um caminho que é segredo e pasta ao
  mesmo tempo tem os dois lidos.
- **Campos em JSON** — o valor de um campo fica como texto, mesmo quando é JSON, salvo com `ExpandJson`. Um campo que
  não é texto (número, objeto) chega no formato JSON.
- **Versão atual** — vale a versão atual de cada segredo; um segredo excluído é ignorado.
- **`ISecretService`** — o nome é o caminho no KV, e o valor é o objeto JSON com os campos; o `GetFieldAsync` lê um
  campo. Um nome com o trecho `.` ou `..` é recusado com `Secrets.NameInvalid`, sem chamar o cofre. Num nome montado com
  um valor de fora, confira também se o valor tem `/`: ele leva a leitura para um nível abaixo do caminho.

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão | Descrição                      |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------ | ------------------------------ |
| [`Tooark.Secrets`](https://www.nuget.org/packages/Tooark.Secrets)                                                                               | 5.x    | Modelo e fonte de configuração |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x   | Registro no container          |

Não há cliente de terceiros: as chamadas ao cofre usam o `HttpClient` do .NET. Sem um handler seu, as conexões são
recicladas a cada 5 minutos, para que uma troca de DNS do cofre (failover, um nó novo) passe a valer sem reinício.

---

## ⚠️ Códigos de Erro e Soluções

Os erros comuns estão no
[README do `Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md#️-códigos-de-erro-e-soluções).
A falha ao carregar a fonte chega como `Secrets.LoadFailed;Vault`, com o erro do cofre na `InnerException`.

| Mensagem                                            | Descrição                                                          | Solução                                                           |
| --------------------------------------------------- | ------------------------------------------------------------------ | ----------------------------------------------------------------- |
| `Options.Secrets.Vault.AddressNotConfigured`        | Sem endereço nem `VAULT_ADDR`/`BAO_ADDR`                           | Configure `Secrets:Address`                                       |
| `Options.Secrets.Vault.AddressInvalid;{valor}`      | Endereço não é URL `http` ou `https` absoluta                      | Use o endereço completo, com a porta                              |
| `Options.Secrets.Vault.MountInvalid;{valor}`        | `Mount` vazio, só com barras, com trecho em branco ou com `.`/`..` | Informe o caminho em que o KV foi habilitado, como `secret`       |
| `Options.Secrets.Vault.AuthMountInvalid;{valor}`    | `AuthMount` com a mesma falha                                      | Informe o caminho do método de autenticação, como `k8s-cluster-a` |
| `Options.Secrets.Vault.AuthMethodInvalid;{valor}`   | Método de autenticação desconhecido                                | Use `Token`, `AppRole` ou `Kubernetes`                            |
| `Options.Secrets.Vault.TokenNotConfigured`          | Método `Token` sem token nem `VAULT_TOKEN`/`BAO_TOKEN`             | Informe o token pelo ambiente                                     |
| `Options.Secrets.Vault.AppRoleNotConfigured`        | Método `AppRole` sem Role ID ou Secret ID                          | Informe os dois                                                   |
| `Options.Secrets.Vault.KubernetesRoleNotConfigured` | Método `Kubernetes` sem `Role`                                     | Informe a role configurada no cofre                               |
| `Options.Secrets.Vault.RequestTimeoutInvalid;1;300` | `RequestTimeoutSeconds` fora de 1 a 300                            | Use um valor de 1 a 300 segundos                                  |
| `Secrets.Vault.LoginFailed`                         | O cofre recusou o login                                            | Confira a role, o Role ID e o Secret ID                           |
| `Secrets.Vault.KubernetesTokenNotFound;{caminho}`   | O token da conta de serviço não existe                             | Confira `automountServiceAccountToken` e o caminho                |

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

# Tooark.Secrets.Aws

Provedor do [`Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Secrets) sobre a AWS: carrega
os segredos do **Secrets Manager** e os parâmetros do **Parameter Store** no `IConfiguration`, e implementa o
`ISecretService` sobre o Secrets Manager.

O modelo, as opções comuns e a conversão de nomes em chaves estão no
[README do `Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md). Este
README trata do que é próprio da AWS.

📖 **Documentação:** [Tooark.Secrets.Aws no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.secrets.aws.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets.Aws/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Permissões](#-permissões)
- [Comportamento na AWS](#-comportamento-na-aws)
- [Dependências](#-dependências)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Secrets.Aws
```

---

## ⚙️ Configuração

### appsettings.json

```json
{
  "Secrets": {
    "Region": "sa-east-1",
    "SecretsPrefix": "arkuest/prod",
    "ParametersPath": "/arkuest/prod"
  }
}
```

### Program.cs

```csharp
using Tooark.Secrets.Aws.Injections;

// Segredos e parâmetros na configuração, por cima do appsettings.json
builder.Configuration.AddTooarkSecretsAws();

// Leitura de segredos em execução, com cache
builder.Services.AddTooarkSecretsAws(builder.Configuration);
```

O `AddTooarkSecretsAws` do `IConfigurationBuilder` exige `SecretsPrefix`, `ParametersPath` ou os dois. O do
`IServiceCollection` registra o `ISecretService` e o cliente do Secrets Manager como `IAmazonSecretsManager`; um
cliente já registrado pela aplicação é mantido.

O registro do `IServiceCollection` lê a seção com a [configuração
estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita): uma chave
desconhecida falha ali. Os valores e o perfil são conferidos no início da aplicação (`ValidateOnStart`), com as opções
finais: a seção, a `Action` e qualquer `services.Configure<AwsSecretsOptions>` ou `PostConfigure` da aplicação. Um
valor inválido impede o host de subir; sem host, a falha chega na primeira injeção do serviço. Para receber a falha
logo depois de montar o container, chame `provider.GetService<IStartupValidator>()?.Validate()`. Só o primeiro
registro vale: uma segunda chamada confere a própria seção e não troca as opções nem o serviço.

### De onde vêm as opções do `ISecretService`

As opções do `ISecretService` se somam a partir de três lugares e são conferidas juntas no início da aplicação. O
valor conferido no início vale até a aplicação reiniciar: uma recarga da configuração depois do início, como a de um
`appsettings.json` editado com a aplicação no ar, não chega às opções, nem pelo `IOptionsMonitor<T>`, nem aos
serviços, não é conferida e não derruba a aplicação.

**1. A seção** (`appsettings.json` ou as variáveis de ambiente `Secrets__Region` e `Secrets__Profile`):

```csharp
builder.Services.AddTooarkSecretsAws(builder.Configuration);
```

**2. A `Action` do registro**, que roda depois da leitura da seção:

```csharp
builder.Services.AddTooarkSecretsAws(builder.Configuration,
    options => options.Region = "sa-east-1");
```

**3. Um `services.Configure` ou `PostConfigure` à parte**:

```csharp
using Tooark.Secrets.Aws.Options;

builder.Services.AddTooarkSecretsAws(builder.Configuration);

// awsRegion: a região que a aplicação lê de outro lugar
builder.Services.PostConfigure<AwsSecretsOptions>(options => options.Region = awsRegion);
```

Um `services.Configure` registrado antes do `AddTooarkSecretsAws` roda antes da leitura da seção: uma chave que também
está na seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima dela.

A fonte de configuração (`builder.Configuration.AddTooarkSecretsAws()`) lê o cofre na montagem da configuração, antes
de o contêiner existir: ela não enxerga um `services.Configure` e confere as próprias opções ao ser adicionada.
Informe as opções dela na seção ou na `Action` dela.

### Propriedades de `AwsSecretsOptions`

Além das [opções comuns](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md#propriedades-de-secretsoptions):

| Propriedade      | Tipo    | Padrão | Para que serve                                                                                  |
| ---------------- | ------- | ------ | ----------------------------------------------------------------------------------------------- |
| `Region`         | string? | `null` | Região do Secrets Manager e do Parameter Store, como `sa-east-1`; sem ela, vale a do ambiente   |
| `ServiceUrl`     | string? | `null` | Endereço de um serviço compatível, como o LocalStack                                            |
| `Profile`        | string? | `null` | Perfil da AWS de onde vêm as credenciais, como `dev-sso`; para o login SSO no desenvolvimento   |
| `SecretsPrefix`  | string? | `null` | Prefixo do nome dos segredos do Secrets Manager carregados na configuração, como `arkuest/prod` |
| `ParametersPath` | string? | `null` | Caminho dos parâmetros do Parameter Store carregados na configuração, como `/arkuest/prod`      |

- **`Region`**: segredos e parâmetros são lidos só dessa região, na fonte de configuração e no `ISecretService`. Sem
  valor, a região vem do ambiente: a variável `AWS_REGION`, o perfil da AWS em uso ou os metadados da instância no
  EC2. Com `ServiceUrl`, vale só para a assinatura das requisições. Com `Profile` e sem `Region` nem `ServiceUrl`,
  vale a região do perfil. Um valor fora do formato da AWS (`us-east-1`, `sa-east-1`) impede a aplicação de subir, com
  `Options.Secrets.Aws.RegionInvalid;{valor}`; com `ServiceUrl`, vale qualquer valor que caiba num nome de host, como
  `auto`.
- **`ServiceUrl`**: os dois serviços passam a ser chamados nesse endereço, na fonte e no `ISecretService`. Precisa ser
  uma URL `http` ou `https` absoluta; outro valor impede a aplicação de subir, com
  `Options.Secrets.Aws.ServiceUrlInvalid;{valor}`.
- **`Profile`**: as credenciais dos dois serviços vêm só desse perfil dos arquivos da AWS (`~/.aws/config` e
  `~/.aws/credentials`), na fonte e no `ISecretService`, e a cadeia não é consultada. É o caminho para o login único
  (SSO) no desenvolvimento, que a cadeia do AWS SDK recusa (veja abaixo); vale também para perfis com chaves e com
  role, mas não para os que pedem código de MFA. Um perfil que não existe ou que não forma uma credencial impede a
  aplicação de subir, mesmo com a fonte opcional (`Options.Secrets.Aws.ProfileNotFound`,
  `Options.Secrets.Aws.ProfileInvalid`).
- **`SecretsPrefix`**: cada segredo abaixo do prefixo vira uma chave (`arkuest/prod/Storage/SecretKey` vira
  `Storage:SecretKey`). O prefixo respeita o limite de um nível e diferencia maiúsculas de minúsculas; o segredo com o
  nome exato do prefixo só entra com `ExpandJson`. Cada segredo encontrado custa uma leitura no startup, dentro de
  `TimeoutSeconds`. Sem valor, nenhum segredo é carregado. O `ISecretService` não usa o prefixo: lê qualquer nome ou
  ARN.
- **`ParametersPath`**: o caminho é lido recursivamente (`/arkuest/prod/Storage/Bucket` vira `Storage:Bucket`), e a
  barra inicial é opcional. Parâmetros `SecureString` chegam descriptografados. Sem valor, nenhum parâmetro é
  carregado. Os parâmetros só entram pela fonte de configuração.

Sem `Profile`, a credencial vem da **cadeia de credenciais da AWS**, nesta ordem: as variáveis `AWS_ACCESS_KEY_ID` e
`AWS_SECRET_ACCESS_KEY`, o web identity do EKS (IRSA), o perfil da AWS em uso (`~/.aws/credentials` ou
`~/.aws/config`), as credenciais do contêiner (role da tarefa no ECS ou EKS Pod Identity) e o perfil da instância no
EC2. Não há chave de acesso nas opções: a credencial do cofre não pode vir do cofre.

O pacote já traz o `AWSSDK.SecurityToken`, o `AWSSDK.SSO` e o `AWSSDK.SSOOIDC`, que o AWS SDK carrega em tempo de
execução: o web identity do EKS (IRSA) e os perfis que assumem uma role (`role_arn`) funcionam sem pacote extra na
aplicação.

**Login único (SSO) no desenvolvimento.** A cadeia de credenciais do AWS SDK recusa perfis SSO (`The profile [...] is
an SSO profile. This type of profile is not allowed here`), com ou sem os pacotes, inclusive pelo `AWS_PROFILE`. Para
usar um perfil SSO, informe `Profile`: as credenciais dos dois serviços passam a vir só dele, com o token que o
`aws sso login` deixa em cache. Com o token vencido, a carga falha com `No valid SSO Token could be found` até um novo
login.

```json
// appsettings.Development.json
{
  "Secrets": { "SecretsPrefix": "arkuest/dev", "Profile": "dev-sso" }
}
```

---

## 🔑 Permissões

A identidade da aplicação precisa de:

| Permissão                       | Recurso                                    | Para                                        |
| ------------------------------- | ------------------------------------------ | ------------------------------------------- |
| `secretsmanager:ListSecrets`    | `*` (a ação não aceita recurso específico) | Listar os segredos do prefixo               |
| `secretsmanager:GetSecretValue` | ARN dos segredos do prefixo                | Ler os segredos e o `ISecretService`        |
| `ssm:GetParametersByPath`       | ARN do caminho dos parâmetros              | Listar e ler os parâmetros                  |
| `kms:Decrypt`                   | Chave KMS própria, quando usada            | Segredos e `SecureString` com chave própria |

---

## 🟧 Comportamento na AWS

- **Secrets Manager** — o prefixo filtra a listagem na AWS e depois é conferido com o limite de um nível. Um segredo
  agendado para exclusão não aparece, e um excluído entre a listagem e a leitura é ignorado. Segredo binário é lido
  como texto UTF-8.
- **Segredo "chave e valor"** — o Secrets Manager guarda esse tipo como JSON. Com `ExpandJson`, cada par vira uma
  chave; sem ele, a chave recebe o JSON inteiro.
- **Parameter Store** — o caminho é lido recursivamente, com `SecureString` descriptografado. Um `StringList` chega
  como o texto separado por vírgulas.
- **Nome igual** — com o mesmo nome num segredo e num parâmetro, o segredo vence.
- **`ISecretService`** — o nome é o do segredo ou o ARN dele; segredo inexistente devolve nulo.

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão | Descrição                                   |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------ | ------------------------------------------- |
| [`Tooark.Secrets`](https://www.nuget.org/packages/Tooark.Secrets)                                                                               | 5.x    | Modelo e fonte de configuração              |
| [`AWSSDK.SecretsManager`](https://www.nuget.org/packages/AWSSDK.SecretsManager)                                                                 | 4.x    | Cliente do Secrets Manager                  |
| [`AWSSDK.SimpleSystemsManagement`](https://www.nuget.org/packages/AWSSDK.SimpleSystemsManagement)                                               | 4.x    | Cliente do Parameter Store                  |
| [`AWSSDK.SecurityToken`](https://www.nuget.org/packages/AWSSDK.SecurityToken)                                                                   | 4.x    | Credenciais do STS (IRSA e perfil com role) |
| [`AWSSDK.SSO`](https://www.nuget.org/packages/AWSSDK.SSO)                                                                                       | 4.x    | Credenciais do login único (SSO)            |
| [`AWSSDK.SSOOIDC`](https://www.nuget.org/packages/AWSSDK.SSOOIDC)                                                                               | 4.x    | Token do login único (SSO)                  |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x   | Registro no container                       |

---

## ⚠️ Códigos de Erro e Soluções

Os erros comuns estão no
[README do `Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md#️-códigos-de-erro-e-soluções).
A falha ao carregar a fonte chega como `Secrets.LoadFailed;AWS`, com o erro da AWS na `InnerException`.

| Mensagem                                        | Descrição                                                                          | Solução                                                      |
| ----------------------------------------------- | ---------------------------------------------------------------------------------- | ------------------------------------------------------------ |
| `Options.Secrets.Aws.ServiceUrlInvalid;{valor}` | `ServiceUrl` não é uma URL `http` ou `https` absoluta                              | Use o endereço completo, como `http://localhost:4566`        |
| `Options.Secrets.Aws.RegionInvalid;{valor}`     | Região fora do formato da AWS, ou, com `ServiceUrl`, que não cabe num nome de host | Use o formato `us-east-1`, ou um valor do serviço compatível |
| `Options.Secrets.Aws.ProfileNotFound;{perfil}`  | `Profile` não existe nos arquivos da AWS                                           | Confira o nome em `~/.aws/config` e o `AWS_CONFIG_FILE`      |
| `Options.Secrets.Aws.ProfileInvalid;{perfil}`   | O perfil não forma uma credencial (role sem perfil de origem, por exemplo)         | Corrija o perfil; a mensagem do SDK vem na exceção interna   |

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

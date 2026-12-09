# Tooark.Secrets.Gcp

Provedor do [`Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Secrets) sobre o Google Cloud:
carrega os segredos do **Secret Manager** e os parâmetros do **Parameter Manager** no `IConfiguration`, e implementa o
`ISecretService` sobre o Secret Manager.

O modelo, as opções comuns e a conversão de nomes em chaves estão no
[README do `Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md). Este
README trata do que é próprio do Google Cloud.

📖 **Documentação:** [Tooark.Secrets.Gcp no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.secrets.gcp.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets.Gcp/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Permissões](#-permissões)
- [Comportamento no Google Cloud](#-comportamento-no-google-cloud)
- [Dependências](#-dependências)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Secrets.Gcp
```

---

## ⚙️ Configuração

### appsettings.json

```json
{
  "Secrets": {
    "ProjectId": "arkuest",
    "SecretsPrefix": "arkuest-prod",
    "ParametersPrefix": "arkuest-prod"
  }
}
```

### Program.cs

```csharp
using Tooark.Secrets.Gcp.Injections;

// Segredos e parâmetros na configuração, por cima do appsettings.json
builder.Configuration.AddTooarkSecretsGcp();

// Leitura de segredos em execução, com cache
builder.Services.AddTooarkSecretsGcp(builder.Configuration);
```

O `AddTooarkSecretsGcp` do `IConfigurationBuilder` exige `SecretsPrefix`, `ParametersPrefix` ou os dois. O do
`IServiceCollection` registra o `ISecretService`; o cliente do Secret Manager é criado no primeiro uso, e um
`SecretManagerServiceClient` já registrado pela aplicação é usado no lugar dele.

O registro do `IServiceCollection` lê a seção com a [configuração
estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita): uma chave
desconhecida falha ali. Os valores são conferidos no início da aplicação (`ValidateOnStart`), com as opções finais: a
seção, a `Action` e qualquer `services.Configure<GcpSecretsOptions>` ou `PostConfigure` da aplicação. Um valor
inválido impede o host de subir; sem host, a falha chega na primeira injeção do serviço. Para receber a falha logo
depois de montar o container, chame `provider.GetService<IStartupValidator>()?.Validate()`. Só o primeiro registro
vale: uma segunda chamada confere a própria seção e não troca as opções nem o serviço.

Criar o `GcpSecretService` direto, sem o registro, também valida as opções: sem `ProjectId`, falha com
`Options.Secrets.Gcp.ProjectIdNotConfigured`.

### De onde vêm as opções do `ISecretService`

As opções do `ISecretService` se somam a partir de três lugares e são conferidas juntas no início da aplicação. O
valor conferido no início vale até a aplicação reiniciar: uma recarga da configuração depois do início, como a de um
`appsettings.json` editado com a aplicação no ar, não chega às opções, nem pelo `IOptionsMonitor<T>`, nem aos
serviços, não é conferida e não derruba a aplicação.

**1. A seção** (`appsettings.json` ou a variável de ambiente `Secrets__ProjectId`):

```csharp
builder.Services.AddTooarkSecretsGcp(builder.Configuration);
```

**2. A `Action` do registro**, que roda depois da leitura da seção:

```csharp
builder.Services.AddTooarkSecretsGcp(builder.Configuration,
    options => options.ProjectId = "meu-projeto");
```

**3. Um `services.Configure` ou `PostConfigure` à parte**:

```csharp
using Tooark.Secrets.Gcp.Options;

builder.Services.AddTooarkSecretsGcp(builder.Configuration);

// projectId: o projeto que a aplicação lê de outro lugar
builder.Services.PostConfigure<GcpSecretsOptions>(options => options.ProjectId = projectId);
```

Um `services.Configure` registrado antes do `AddTooarkSecretsGcp` roda antes da leitura da seção: uma chave que também
está na seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima dela.

A fonte de configuração (`builder.Configuration.AddTooarkSecretsGcp()`) lê o cofre na montagem da configuração, antes
de o contêiner existir: ela não enxerga um `services.Configure` e confere as próprias opções ao ser adicionada.
Informe as opções dela na seção ou na `Action` dela.

### Propriedades de `GcpSecretsOptions`

Além das [opções comuns](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md#propriedades-de-secretsoptions):

| Propriedade        | Tipo    | Padrão | Para que serve                                                                                  |
| ------------------ | ------- | ------ | ----------------------------------------------------------------------------------------------- |
| `ProjectId`        | string? | `null` | ID do projeto do Google Cloud onde ficam os segredos e os parâmetros. Obrigatório               |
| `SecretsPrefix`    | string? | `null` | Prefixo do nome dos segredos do Secret Manager carregados na configuração                       |
| `ParametersPrefix` | string? | `null` | Prefixo do nome dos parâmetros do Parameter Manager (local `global`) carregados na configuração |

- **`ProjectId`**: vale para a fonte de configuração e para o `ISecretService`, que só lê segredos desse projeto. Não
  é deduzido da credencial nem do ambiente: sem valor, a aplicação não sobe, com
  `Options.Secrets.Gcp.ProjectIdNotConfigured`.
- **`SecretsPrefix`**: a carga lista todos os segredos do projeto e lê a versão `latest`, a criada por último, de cada
  um que passa pelo prefixo; quando essa versão está desabilitada ou o segredo não tem versão, ele fica de fora, sem
  erro. O prefixo respeita o limite de um nível e diferencia maiúsculas de minúsculas; o segredo com o nome exato do
  prefixo só entra com `ExpandJson`. Sem valor, nenhum segredo é carregado.
- **`ParametersPrefix`**: de cada parâmetro vale a versão habilitada criada por último, já renderizada, com as
  referências a segredos do Secret Manager resolvidas; um parâmetro sem versão habilitada fica de fora. Sem valor,
  nenhum parâmetro é carregado. Os parâmetros só entram pela fonte de configuração.

A credencial vem sempre do **Application Default Credentials**: a conta de serviço do Cloud Run, do GKE ou do Compute
Engine, a variável `GOOGLE_APPLICATION_CREDENTIALS` ou o `gcloud auth application-default login` em desenvolvimento.
Não há chave nas opções: a credencial do cofre não pode vir do cofre.

### Nomes com sublinhado duplo

O Google aceita só letras, dígitos, `_` e `-` no nome, então os níveis usam `__`:

| Segredo ou parâmetro                        | Chave                       |
| ------------------------------------------- | --------------------------- |
| `arkuest-prod__Jwt__Secret`                 | `Jwt:Secret`                |
| `arkuest-prod__Storage__CredentialsJson`    | `Storage:CredentialsJson`   |
| `arkuest-prod__OpenId__Entra__ClientSecret` | `OpenId:Entra:ClientSecret` |
| `arkuest-prod`, com `ExpandJson`            | as chaves do documento JSON |

---

## 🔑 Permissões

A identidade da aplicação precisa de:

| Papel ou permissão                                | Para                                        |
| ------------------------------------------------- | ------------------------------------------- |
| `roles/secretmanager.viewer` no projeto           | Listar os segredos do prefixo               |
| `roles/secretmanager.secretAccessor` nos segredos | Ler os segredos e o `ISecretService`        |
| Listar parâmetros, listar e renderizar versões    | Carregar os parâmetros do Parameter Manager |

Um parâmetro que referencia segredos do Secret Manager é renderizado com a identidade do próprio parâmetro, que
precisa ler esses segredos.

---

## 🟦 Comportamento no Google Cloud

- **Secret Manager** — vale a versão `latest` de cada segredo, a criada por último. Quando ela está desabilitada,
  mesmo com versões anteriores habilitadas, ou o segredo não tem versão, ele é ignorado.
- **Parameter Manager** — vale a versão habilitada criada por último, porque o Parameter Manager não tem o apelido
  `latest`. A versão é **renderizada**: as referências a segredos do Secret Manager chegam resolvidas. Só o local
  `global` é lido.
- **Parâmetro em JSON** — com `ExpandJson`, um parâmetro no formato JSON vira várias chaves. Os parâmetros em YAML
  chegam como texto.
- **Nome igual** — com o mesmo nome num segredo e num parâmetro, o segredo vence.
- **`ISecretService`** — o nome é o identificador do segredo no projeto das opções; segredo inexistente, ou com a
  versão `latest` desabilitada, devolve nulo.
- **Cancelamento** — quando quem chama cancela o `CancellationToken`, a leitura lança `OperationCanceledException`,
  com o erro do gRPC na `InnerException`, como nos provedores da AWS e do Vault. Um `Cancelled` do Google com o token
  ainda ativo é falha, `Secrets.OperationFailed`.

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão | Descrição                      |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------ | ------------------------------ |
| [`Tooark.Secrets`](https://www.nuget.org/packages/Tooark.Secrets)                                                                               | 5.x    | Modelo e fonte de configuração |
| [`Google.Cloud.SecretManager.V1`](https://www.nuget.org/packages/Google.Cloud.SecretManager.V1)                                                 | 3.x    | Cliente do Secret Manager      |
| [`Google.Cloud.ParameterManager.V1`](https://www.nuget.org/packages/Google.Cloud.ParameterManager.V1)                                           | 1.x    | Cliente do Parameter Manager   |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x   | Registro no container          |

---

## ⚠️ Códigos de Erro e Soluções

Os erros comuns estão no
[README do `Tooark.Secrets`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Secrets/README.pt-BR.md#️-códigos-de-erro-e-soluções).
A falha ao carregar a fonte chega como `Secrets.LoadFailed;Google Cloud`, com o erro do Google na `InnerException`.

| Mensagem                                     | Descrição                                       | Solução                                                |
| -------------------------------------------- | ----------------------------------------------- | ------------------------------------------------------ |
| `Options.Secrets.Gcp.ProjectIdNotConfigured` | `ProjectId` ausente                             | Configure `Secrets:ProjectId`                          |
| `Options.Secrets.Gcp.CredentialsUnavailable` | Sem Application Default Credentials no ambiente | Rode com uma conta de serviço ou configure o ADC local |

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

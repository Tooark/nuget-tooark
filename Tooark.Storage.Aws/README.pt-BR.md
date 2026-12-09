# Tooark.Storage.Aws

Provedor do [`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Storage) sobre o
**Amazon S3** e serviços compatíveis com a API do S3, como MinIO, LocalStack e Cloudflare R2. Implementa o
`IStorageService` com upload (multipart para conteúdos grandes), download em streaming, exclusão, metadados e **URLs
pré-assinadas** de leitura e escrita, e o `IDirectUploadService` com **upload direto do navegador em partes** e
**formulários POST pré-assinados** com limite de tamanho e tipo.

O contrato, as opções comuns e os erros compartilhados estão no
[README do `Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md). Este
README trata do que é próprio da AWS.

📖 **Documentação:** [Tooark.Storage.Aws no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.storage.aws.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Aws/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Credenciais](#-credenciais)
- [Serviços compatíveis](#-serviços-compatíveis)
- [Comportamento no S3](#-comportamento-no-s3)
- [Upload direto e CORS](#-upload-direto-e-cors)
- [Dependências](#-dependências)
- [Boas Práticas](#-boas-práticas)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Storage.Aws
```

---

## ⚙️ Configuração

### appsettings.json

```json
{
  "Storage": {
    "Bucket": "minha-aplicacao-arquivos",
    "Region": "sa-east-1",
    "SignedUrlExpirationMinutes": 15
  }
}
```

### Program.cs

```csharp
using Tooark.Storage.Aws.Injections;

builder.Services.AddTooarkStorageAws(builder.Configuration);

// Com ajuste no código, aplicado por cima da seção
builder.Services.AddTooarkStorageAws(builder.Configuration, options => options.Bucket = "outro-bucket");
```

A seção é lida no registro com a [configuração
estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita): uma chave
desconhecida falha ali. Os valores e o perfil são conferidos no início da aplicação (`ValidateOnStart`), com as opções
finais: a seção, a `Action` e qualquer `services.Configure<AwsStorageOptions>` ou `PostConfigure` da aplicação. Uma
configuração incompleta ou um perfil que não existe impedem o host de subir; sem host, como numa aplicação de console
que monta o `ServiceProvider` por conta própria, a falha chega na primeira injeção do serviço. Para receber a falha
logo depois de montar o container, chame `provider.GetService<IStartupValidator>()?.Validate()`. Na 5.0.0 os valores
eram conferidos no registro, só com a seção e a `Action`, e o cliente saía dessas opções: as chaves informadas num
`Configure` à parte eram ignoradas sem erro, e a `SecretKey` informada à parte, com a `AccessKey` na seção, fazia o
registro falhar.

O cliente do S3 é montado com as opções finais e registrado como `IAmazonS3`, com uma instância para toda a aplicação,
e atende o `IStorageService` e o `IDirectUploadService`. Só o primeiro registro vale: uma segunda chamada confere a
própria seção e não troca as opções nem o cliente.

### De onde vêm as opções

As opções se somam a partir de três lugares e são conferidas juntas no início da aplicação. O valor conferido no
início vale até a aplicação reiniciar: uma recarga da configuração depois do início, como a de um `appsettings.json`
editado com a aplicação no ar, não chega às opções, nem pelo `IOptionsMonitor<T>`, nem aos serviços, não é conferida e
não derruba a aplicação.

**1. A seção** (`appsettings.json`, as variáveis de ambiente `Storage__AccessKey` e `Storage__SecretKey`, ou um cofre
carregado na configuração):

```csharp
builder.Services.AddTooarkStorageAws(builder.Configuration);
```

**2. A `Action` do registro**, que roda depois da leitura da seção:

```csharp
builder.Services.AddTooarkStorageAws(builder.Configuration, options => options.Region = "sa-east-1");
```

**3. Um `services.Configure` ou `PostConfigure` à parte**:

```csharp
using Tooark.Storage.Aws.Options;

builder.Services.AddTooarkStorageAws(builder.Configuration);

// secretStore: o cliente da aplicação para o cofre de segredos
builder.Services.PostConfigure<AwsStorageOptions>(options =>
{
    options.AccessKey = secretStore.Get("s3-access-key");
    options.SecretKey = secretStore.Get("s3-secret-key");
});
```

Um `services.Configure` registrado antes do `AddTooarkStorageAws` roda antes da leitura da seção: uma chave que também
está na seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima dela.

### Propriedades de `AwsStorageOptions`

Além das
[opções comuns](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md#propriedades-de-storageoptions)
(`Bucket`, `SignedUrlExpirationMinutes` e as de upload, como `UploadPartSizeMegabytes`):

| Propriedade      | Tipo    | Padrão  | Para que serve                                                                                |
| ---------------- | ------- | ------- | --------------------------------------------------------------------------------------------- |
| `Region`         | string? | `null`  | Região do bucket, como `sa-east-1`; sem ela, vale a do ambiente                               |
| `AccessKey`      | string? | `null`  | Chave de acesso; sem ela e `SecretKey`, as credenciais vêm da cadeia da AWS                   |
| `SecretKey`      | string? | `null`  | Chave secreta do par de `AccessKey`                                                           |
| `SessionToken`   | string? | `null`  | Token de sessão de uma credencial temporária, junto com as duas chaves                        |
| `Profile`        | string? | `null`  | Perfil da AWS de onde vêm as credenciais, como `dev-sso`; para o login SSO no desenvolvimento |
| `ServiceUrl`     | string? | `null`  | Endereço de um serviço compatível com o S3 (MinIO, LocalStack, Cloudflare R2)                 |
| `ForcePathStyle` | bool    | `false` | Bucket no caminho da URL (`host/bucket/chave`) em vez do subdomínio                           |

- **`Region`**: sem `ServiceUrl`, define a região da AWS para onde as requisições vão e com que região elas e as URLs
  assinadas são assinadas. Sem valor, a região vem do ambiente: a variável `AWS_REGION`, o perfil da AWS em uso ou os
  metadados da instância no EC2. Com `ServiceUrl`, vale só para a assinatura: informe a região que o serviço
  compatível confere. Com `Profile` e sem `Region` nem `ServiceUrl`, vale a região do perfil. Um valor fora do formato da AWS
  (`us-east-1`, `sa-east-1`) impede a aplicação de subir, com `Options.Storage.Aws.RegionInvalid;{valor}`; com
  `ServiceUrl`, valores próprios do serviço, como `auto` no Cloudflare R2, são aceitos.
- **`AccessKey`** e **`SecretKey`**: com as duas, o cliente usa só elas, e a cadeia de credenciais do ambiente não é
  consultada (veja [Credenciais](#-credenciais)). Só uma das duas impede a aplicação de subir, com
  `Options.Storage.Aws.CredentialsIncomplete`. Uma chave de longa duração não expira nem é trocada pela AWS: guarde-a
  num cofre de segredos ou numa variável de ambiente.
- **`SessionToken`**: faz as duas chaves valerem como credencial temporária (as de um `AssumeRole`, por exemplo). Sem
  as duas chaves, impede a aplicação de subir. Não é renovado: quando a sessão expira, as operações passam a falhar e
  as URLs assinadas com ela deixam de valer, mesmo antes da validade pedida.
- **`Profile`**: as credenciais vêm só desse perfil dos arquivos da AWS (`~/.aws/config` e `~/.aws/credentials`), e a
  cadeia não é consultada. É o caminho para o login único (SSO) no desenvolvimento, que a cadeia do AWS SDK recusa
  (veja [Credenciais](#-credenciais)); vale também para perfis com chaves e com role, mas não para os que pedem código
  de MFA. Um perfil que não existe ou que não forma uma credencial impede a aplicação de subir
  (`Options.Storage.Aws.ProfileNotFound`, `Options.Storage.Aws.ProfileInvalid`), e junto com as chaves também
  (`Options.Storage.Aws.ProfileWithKeys`).
- **`ServiceUrl`**: as requisições e as URLs assinadas passam a usar esse endereço, em geral com `ForcePathStyle` em
  `true`. Precisa ser uma URL `http` ou `https` absoluta; outro valor impede a aplicação de subir, com
  `Options.Storage.Aws.ServiceUrlInvalid;{valor}`. Veja [Serviços compatíveis](#-serviços-compatíveis).
- **`ForcePathStyle`**: vale para as requisições e para as URLs assinadas. Com o bucket `arquivos` num MinIO em
  `http://localhost:9000`, a URL é `http://localhost:9000/arquivos/chave` com `true` e
  `http://arquivos.localhost:9000/chave` com `false`, que só funciona se esse nome resolver no DNS.

---

## 🔑 Credenciais

Sem `AccessKey`, `SecretKey` e `Profile`, as credenciais vêm da **cadeia de credenciais da AWS**, nesta ordem: as
variáveis `AWS_ACCESS_KEY_ID` e `AWS_SECRET_ACCESS_KEY`, o web identity do EKS (IRSA), o perfil da AWS em uso
(`~/.aws/credentials` ou `~/.aws/config`), as credenciais do contêiner (role da tarefa no ECS ou EKS Pod Identity) e o
perfil da instância no EC2. **É o caminho recomendado em produção**: nenhuma chave fica na configuração, e a
credencial temporária da role é renovada sem intervenção.

O pacote já traz os pacotes de credencial que o AWS SDK carrega em tempo de execução: o `AWSSDK.SecurityToken`, usado
pelo web identity do EKS (IRSA) e pelos perfis que assumem uma role (`role_arn`), e o `AWSSDK.SSO` e o
`AWSSDK.SSOOIDC`, usados por um perfil SSO informado em `Profile`. Nenhum deles exige pacote extra na aplicação.

**Login único (SSO) no desenvolvimento.** A cadeia de credenciais do AWS SDK recusa perfis SSO (`The profile [...] is
an SSO profile. This type of profile is not allowed here`), com ou sem os pacotes, inclusive pelo `AWS_PROFILE`. Para
usar um perfil SSO, informe `Profile`: as credenciais passam a vir só dele, com o token que o `aws sso login` deixa
em cache. Com o token vencido, a primeira chamada falha com `No valid SSO Token could be found` até um novo login.

```json
// appsettings.Development.json
{
  "Storage": { "Bucket": "meu-bucket", "Profile": "dev-sso" }
}
```

Com as chaves nas opções, elas têm prioridade. Uma chave sem a outra nas opções finais impede a aplicação de subir:
cair na cadeia padrão em silêncio faria a aplicação usar outra identidade.

A identidade precisa de `s3:PutObject`, `s3:GetObject` e `s3:DeleteObject` nos objetos do bucket, e de `s3:ListBucket`
no bucket. O upload grande e o upload direto precisam também de `s3:AbortMultipartUpload` e
`s3:ListMultipartUploadParts` nos objetos: o primeiro descarta um multipart que falhou ou foi abandonado, o segundo
deixa a conclusão conferir as partes que o S3 recebeu. Sem o `s3:ListBucket`, o S3 responde 403, e não 404, para um
objeto que não existe: o `ExistsAsync` lança `Storage.AccessDenied` em vez de devolver `false`, e o `DownloadAsync`
lança o mesmo erro em vez de `Storage.ObjectNotFound`.

### Cliente próprio

Se a aplicação registra o próprio `IAmazonS3` antes, por exemplo com o `AddAWSService<IAmazonS3>()` do
`AWSSDK.Extensions.NETCore.Setup`, o dela é usado. Nesse caso, `Region`, credenciais, `ServiceUrl` e
`ForcePathStyle` das opções não se aplicam; `Bucket`, `SignedUrlExpirationMinutes` e as opções de upload continuam
valendo. O `UploadAsync` usa o envio em partes do AWS SDK, que lê o `Config` do cliente: um `IAmazonS3` simulado nos
testes da aplicação precisa do `Config` configurado (`new AmazonS3Config()`).

---

## 🔌 Serviços compatíveis

`ServiceUrl` aponta o cliente para outro serviço com a API do S3. Com ele, o endereço define o destino e `Region`
vale só para a assinatura das requisições. O MinIO local, por exemplo:

```json
{
  "Storage": {
    "Bucket": "arquivos",
    "ServiceUrl": "http://localhost:9000",
    "ForcePathStyle": true,
    "AccessKey": "minioadmin",
    "SecretKey": "minioadmin"
  }
}
```

Guarde as chaves de desenvolvimento no `appsettings.Development.json` ou no Secret Manager, e nunca no
`appsettings.json` versionado.

O upload direto em partes funciona nos serviços compatíveis com `ServiceUrl` e `ForcePathStyle`: as URLs das partes e a
conclusão usam o mesmo endereço. O formulário POST pré-assinado depende do serviço: o **Cloudflare R2 não o aceita** (a
documentação de URLs pré-assinadas dele lista os formulários POST como não suportados), então no R2 use o upload direto,
cuja conferência de tamanho acontece na conclusão; confira o suporte dos demais serviços antes de contar com o
formulário. O serviço compatível também precisa de CORS para a origem da página, expondo o cabeçalho `ETag`.

---

## 🪣 Comportamento no S3

- **Download em streaming** — `DownloadAsync` devolve o stream da resposta do S3, sem carregar o arquivo em memória.
  Fechar o stream libera a conexão.
- **Exclusão com uma consulta antes** — o S3 responde sucesso ao excluir um objeto que não existe. Para devolver
  `false` nesse caso, `DeleteAsync` consulta os metadados antes, o que custa uma chamada a mais.
- **Bucket inexistente na consulta de metadados** — a resposta da consulta não tem corpo, então `ExistsAsync`,
  `GetInfoAsync` e `DeleteAsync` (que consulta antes) não distinguem bucket e objeto inexistentes: dão `false`, `null`
  e `false`. Nas demais operações, o bucket inexistente lança `Storage.BucketNotFound`.
- **URL pré-assinada com Signature V4** — até 7 dias. Com credenciais temporárias (role), a URL deixa de valer quando
  a sessão expira, mesmo antes da validade pedida.
- **Upload em partes** — o `UploadAsync` usa o envio em partes do AWS SDK (`TransferUtility`). Abaixo do
  `UploadPartSizeMegabytes` (16 MiB por padrão), o objeto sai num `PutObject`; a partir dele, e sempre que o stream não
  permite busca, sai em multipart com partes desse tamanho, e o SDK aborta o multipart quando o envio falha. Um stream
  que permite busca é enviado desde o início e lido parte a parte, e o tamanho volta em `Size`; um que não permite
  guarda uma parte em memória, chega no máximo a tamanho da parte × 10.000 e volta com `Size` nulo.
- **Stream de quem chamou** — nunca é fechado pelo serviço, nem pelo multipart do SDK para um stream sem busca, que
  fecha o stream que recebe: o serviço entrega a ele um invólucro.
- **Cache-Control** — o `UploadAsync` grava o `CacheControl` das opções, e o upload direto e o formulário, o da chamada
  ou o das opções. Sem nenhum, o S3 não guarda `Cache-Control`, e navegadores e CDNs aplicam as próprias regras.

---

## 📤 Upload direto e CORS

### Modo Parts

O `StartUploadAsync` cria um multipart com o tipo e o `Cache-Control` do pedido e assina, localmente, uma URL de
`UploadPart` por parte (`PUT`, com `uploadId` e `partNumber` na assinatura). A sessão vem no modo `Parts`, com a URL, a
posição e o tamanho de cada parte.

- **Tamanho da parte** — o `UploadPartSizeMegabytes`, aumentado em MiB inteiros quando o arquivo passaria das 10.000
  partes do S3. O S3 aceita partes de 5 MiB a 5 GiB, menos a última, que pode ser menor.
- **Validade das URLs** — o `UploadSessionExpirationMinutes` (60 por padrão) ou o `Expiration` do pedido: o navegador
  precisa enviar todas as partes antes do `ExpiresAt`. Com credenciais temporárias (role), as URLs deixam de valer
  quando a sessão da credencial expira, mesmo antes disso.
- **Conclusão** — o `CompleteUploadAsync` lista as partes que o S3 recebeu (`ListParts`, todas as páginas) e confere
  que cada parte informada existe com o mesmo ETag e que os tamanhos somam o tamanho registrado. As URLs das partes não
  limitam o tamanho de cada parte, então é essa conferência que impede um objeto maior: menos bytes lançam
  `Storage.UploadIncomplete`, mais bytes `Storage.UploadSizeMismatch`, e uma parte não recebida
  `Storage.UploadPartsInvalid`, sempre sem concluir. Depois, junta as partes, em ordem, e devolve os dados do objeto.
- **Abort** — o `AbortUploadAsync` descarta o multipart e as partes já enviadas, que o S3 cobra até lá. Um upload já
  concluído ou abortado devolve `false`. Abrir a sessão também aborta o multipart se a assinatura falhar.

### CORS do bucket

O navegador envia as partes com `PUT` de outra origem e precisa ler o `ETag` de cada resposta, que o S3 só expõe com o
`ExposeHeaders`. O formulário precisa do `POST`, e a URL de escrita, do `PUT`:

```json
[
  {
    "AllowedOrigins": ["https://app.exemplo.com"],
    "AllowedMethods": ["GET", "PUT", "POST"],
    "AllowedHeaders": ["*"],
    "ExposeHeaders": ["ETag"],
    "MaxAgeSeconds": 3000
  }
]
```

```bash
aws s3api put-bucket-cors --bucket arquivos-da-aplicacao --cors-configuration '{"CORSRules": [ ... ]}'
```

### Uploads abandonados

Um upload que o navegador nunca termina mantém as partes cobradas até ser abortado. Além de chamar o
`AbortUploadAsync`, inclua uma regra de ciclo de vida que aborta os multiparts incompletos depois de alguns dias:

```json
{
  "Rules": [
    {
      "ID": "abortar-multipart-incompleto",
      "Status": "Enabled",
      "Filter": {},
      "AbortIncompleteMultipartUpload": { "DaysAfterInitiation": 2 }
    }
  ]
}
```

### Formulário POST pré-assinado

O `CreateUploadFormAsync` usa o POST pré-assinado do AWS SDK, assinado localmente com a Signature V4. A política fixa o
bucket, a chave, o `Content-Type` e o `Cache-Control` (igualdade exata) e o tamanho (`content-length-range` de 1 byte
ao `MaxSize`). O S3 aceita um POST de até 5 GiB: um `MaxSize` maior é reduzido a 5 GiB, e o `UploadFormDto.MaxSize`
mostra o valor assinado. No sucesso, o S3 responde `204 No Content`.

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão | Descrição                                   |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------ | ------------------------------------------- |
| [`Tooark.Storage`](https://www.nuget.org/packages/Tooark.Storage)                                                                               | 5.x    | Contrato e validações comuns                |
| [`AWSSDK.S3`](https://www.nuget.org/packages/AWSSDK.S3)                                                                                         | 4.x    | Cliente do Amazon S3                        |
| [`AWSSDK.SecurityToken`](https://www.nuget.org/packages/AWSSDK.SecurityToken)                                                                   | 4.x    | Credenciais do STS (IRSA e perfil com role) |
| [`AWSSDK.SSO`](https://www.nuget.org/packages/AWSSDK.SSO)                                                                                       | 4.x    | Credenciais do login único (SSO)            |
| [`AWSSDK.SSOOIDC`](https://www.nuget.org/packages/AWSSDK.SSOOIDC)                                                                               | 4.x    | Token do login único (SSO)                  |
| [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)   | 10.x   | Leitura das opções da configuração          |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x   | Registro no container                       |

---

## 🎯 Boas Práticas

1. **Role em vez de chave** — em ECS, EKS ou EC2, deixe `AccessKey` e `SecretKey` vazias e dê a permissão à role.
2. **Permissão só no bucket da aplicação** — restrinja a política ao ARN do bucket, e não a `s3:*` em `*`.
3. **Bucket privado** — mantenha o Block Public Access ligado e entregue os arquivos por URL pré-assinada.
4. **CORS para o upload direto** — a URL de escrita, o formulário e as partes só funcionam no navegador com uma regra
   de CORS no bucket para a origem da página; o upload direto precisa também do `ExposeHeaders: ["ETag"]`.
5. **Regra de ciclo de vida para o multipart** — aborte os multiparts incompletos depois de alguns dias, para um upload
   abandonado não ser cobrado para sempre.

---

## ⚠️ Códigos de Erro e Soluções

Os erros de configuração são `InternalServerErrorException` lançadas **no início da aplicação**, com as opções finais,
ou, sem host, na primeira injeção do serviço; uma chave desconhecida na seção falha no registro
(`AddTooarkStorageAws`). Os erros das operações estão no
[README do `Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md#️-códigos-de-erro-e-soluções).

| Mensagem                                        | Descrição                                                                          | Solução                                                                   |
| ----------------------------------------------- | ---------------------------------------------------------------------------------- | ------------------------------------------------------------------------- |
| `Options.Storage.Aws.CredentialsIncomplete`     | Só uma das chaves, ou token de sessão sem as chaves                                | Informe as duas chaves, ou nenhuma para usar a cadeia padrão              |
| `Options.Storage.Aws.ServiceUrlInvalid;{valor}` | `ServiceUrl` não é uma URL `http` ou `https` absoluta                              | Use o endereço completo, como `http://localhost:9000`                     |
| `Options.Storage.Aws.RegionInvalid;{valor}`     | Região fora do formato da AWS, ou, com `ServiceUrl`, que não cabe num nome de host | Use o formato `us-east-1`, ou um valor do serviço compatível, como `auto` |
| `Options.Storage.Aws.ProfileNotFound;{perfil}`  | `Profile` não existe nos arquivos da AWS                                           | Confira o nome em `~/.aws/config` e o `AWS_CONFIG_FILE`                   |
| `Options.Storage.Aws.ProfileInvalid;{perfil}`   | O perfil não forma uma credencial (role sem perfil de origem, por exemplo)         | Corrija o perfil; a mensagem do SDK vem na exceção interna                |
| `Options.Storage.Aws.ProfileWithKeys`           | `Profile` junto com `AccessKey`/`SecretKey`                                        | Use um dos dois                                                           |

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

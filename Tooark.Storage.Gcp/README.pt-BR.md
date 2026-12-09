# Tooark.Storage.Gcp

Provedor do [`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Storage) sobre o **Google Cloud
Storage**. Implementa o `IStorageService` com upload em blocos, download em streaming, exclusão, metadados e **URLs
assinadas V4** de leitura e escrita, e o `IDirectUploadService` com **sessões resumíveis para o upload direto do
navegador** e **formulários POST V4** com limite de tamanho e tipo.

O contrato, as opções comuns e os erros compartilhados estão no
[README do `Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md). Este
README trata do que é próprio do Google Cloud.

📖 **Documentação:** [Tooark.Storage.Gcp no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.storage.gcp.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Gcp/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Credenciais e assinatura de URL](#-credenciais-e-assinatura-de-url)
- [Comportamento no Google Cloud Storage](#-comportamento-no-google-cloud-storage)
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
dotnet add package Tooark.Storage.Gcp
```

---

## ⚙️ Configuração

### appsettings.json

No Cloud Run, no GKE ou no Compute Engine, basta o bucket: a credencial vem da conta de serviço do ambiente.

```json
{
  "Storage": {
    "Bucket": "minha-aplicacao-arquivos",
    "SignedUrlExpirationMinutes": 15
  }
}
```

### Program.cs

```csharp
using Tooark.Storage.Gcp.Injections;

builder.Services.AddTooarkStorageGcp(builder.Configuration);

// Com ajuste no código, aplicado por cima da seção
builder.Services.AddTooarkStorageGcp(builder.Configuration, options => options.Bucket = "outro-bucket");
```

A seção é lida no registro com a [configuração
estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita): uma chave
desconhecida falha ali. Os valores são conferidos no início da aplicação (`ValidateOnStart`), com as opções finais: a
seção, a `Action` e qualquer `services.Configure<GcpStorageOptions>` ou `PostConfigure` da aplicação. Um valor
inválido impede o host de subir; sem host, como numa aplicação de console que monta o `ServiceProvider` por conta
própria, a falha chega na primeira injeção do serviço. Para receber a falha logo depois de montar o container, chame
`provider.GetService<IStartupValidator>()?.Validate()`. Na 5.0.0 os valores eram conferidos no registro, só com a
seção e a `Action`, e a credencial saía dessas opções: uma chave informada num `Configure` à parte era ignorada sem
erro.

A credencial é carregada das opções finais no primeiro uso, e o cliente é registrado como `StorageClient`, com uma
instância para toda a aplicação. A carga que falha não fica guardada: o uso seguinte tenta de novo, então um arquivo
de chave que ainda não estava pronto ou uma credencial do ambiente indisponível não exige reiniciar a aplicação. Só o
primeiro registro vale: uma segunda chamada confere a própria seção e não troca as opções, a credencial nem o cliente.

### De onde vêm as opções

As opções se somam a partir de três lugares e são conferidas juntas no início da aplicação. O valor conferido no
início vale até a aplicação reiniciar: uma recarga da configuração depois do início, como a de um `appsettings.json`
editado com a aplicação no ar, não chega às opções, nem pelo `IOptionsMonitor<T>`, nem aos serviços, não é conferida e
não derruba a aplicação.

**1. A seção** (`appsettings.json`, a variável de ambiente `Storage__CredentialsJson`, ou um cofre carregado na
configuração):

```csharp
builder.Services.AddTooarkStorageGcp(builder.Configuration);
```

**2. A `Action` do registro**, que roda depois da leitura da seção:

```csharp
builder.Services.AddTooarkStorageGcp(builder.Configuration,
    options => options.CredentialsPath = "/var/secrets/gcs/chave.json");
```

**3. Um `services.Configure` ou `PostConfigure` à parte**:

```csharp
using Tooark.Storage.Gcp.Options;

builder.Services.AddTooarkStorageGcp(builder.Configuration);

// secretStore: o cliente da aplicação para o cofre de segredos
builder.Services.PostConfigure<GcpStorageOptions>(options => options.CredentialsJson = secretStore.Get("gcs-key"));
```

Um `services.Configure` registrado antes do `AddTooarkStorageGcp` roda antes da leitura da seção: uma chave que também
está na seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima dela.

### Propriedades de `GcpStorageOptions`

Além das
[opções comuns](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md#propriedades-de-storageoptions)
(`Bucket`, `SignedUrlExpirationMinutes` e as de upload, como `UploadPartSizeMegabytes`):

| Propriedade       | Tipo    | Padrão | Para que serve                                                                                    |
| ----------------- | ------- | ------ | ------------------------------------------------------------------------------------------------- |
| `CredentialsJson` | string? | `null` | Conteúdo, em JSON, da chave de uma conta de serviço, para um cofre que entrega a chave como texto |
| `CredentialsPath` | string? | `null` | Caminho do arquivo com a chave de uma conta de serviço                                            |

Informe uma das duas, ou nenhuma para usar o Application Default Credentials. As duas juntas impedem a aplicação de
subir, com `Options.Storage.Gcp.CredentialsAmbiguous`.

- **`CredentialsJson`**: com ela, as operações usam essa conta de serviço e as URLs são assinadas localmente, com a
  chave privada. O conteúdo só é lido no primeiro uso do storage: um JSON malformado ou de outro tipo de credencial
  não impede a aplicação de subir, e o primeiro uso lança `Options.Storage.Gcp.CredentialsInvalid`.
- **`CredentialsPath`**: para uma chave entregue como arquivo, como um volume de segredo montado no contêiner; tem o
  mesmo efeito de `CredentialsJson`. O arquivo precisa existir no início da aplicação, senão ela não sobe, com
  `Options.Storage.Gcp.CredentialsNotFound;{caminho}`; um caminho relativo parte do diretório de trabalho do processo.
  O conteúdo é lido no primeiro uso e fica guardado: um arquivo trocado depois disso só vale com a aplicação
  reiniciada.

---

## 🔑 Credenciais e assinatura de URL

Sem `CredentialsJson` e `CredentialsPath`, a credencial vem do **Application Default Credentials** (ADC): a variável
`GOOGLE_APPLICATION_CREDENTIALS`, o `gcloud auth application-default login` ou a conta de serviço do Cloud Run, do
GKE ou do Compute Engine. **É o caminho recomendado em produção**: nenhuma chave fica na configuração.

Com `CredentialsJson` ou `CredentialsPath`, **só chave de conta de serviço** é aceita. Carregar qualquer tipo de
credencial de um JSON externo é o que o Google desaconselha, porque o JSON pode apontar para outra origem de token.

A assinatura da URL depende da credencial:

| Credencial                                           | Assina URL?                                                                                 |
| ---------------------------------------------------- | ------------------------------------------------------------------------------------------- |
| Chave de conta de serviço (`CredentialsJson`/`Path`) | Sim, localmente, com a chave privada                                                        |
| Conta de serviço do Cloud Run, GKE ou Compute Engine | Sim, pela API IAM Credentials (`signBlob`)                                                  |
| `gcloud auth application-default login` (usuário)    | Não: `GetSignedUrlAsync` lança `Storage.SigningNotSupported`; as demais operações funcionam |

O formulário de upload (`CreateUploadFormAsync`) é assinado como as URLs e precisa da mesma credencial. A sessão do
upload direto não: o servidor a abre com uma escrita comum.

Para assinar com a conta de serviço do ambiente, ela precisa do papel **Service Account Token Creator**
(`roles/iam.serviceAccountTokenCreator`) sobre si mesma, e a API IAM Service Account Credentials precisa estar
ativa no projeto. Sem isso, a credencial é criada, mas o Google recusa a assinatura quando ela é pedida, e a chamada
falha com `Storage.SigningNotSupported`, como numa credencial que não assina.

A identidade precisa de **Storage Object Admin** (`roles/storage.objectAdmin`) no bucket, ou das permissões
`storage.objects.create`, `storage.objects.get` e `storage.objects.delete`. Abrir uma sessão de upload direto precisa
de `storage.objects.create` (e de `storage.objects.delete` para substituir um objeto existente), e a conclusão, de
`storage.objects.get` (a consulta à sessão não precisa de permissão: a URI da sessão é a credencial).

### Cliente próprio

Se a aplicação registra o próprio `StorageClient` antes, o dela é usado nas operações e nas sessões de upload direto, e
a credencial das opções vale só para assinar URLs e formulários.

---

## 📁 Comportamento no Google Cloud Storage

- **Download em streaming** — o cliente do Google escreve o objeto num stream de destino; o serviço roda esse download
  em segundo plano sobre um pipe e devolve o lado de leitura assim que o primeiro bloco (256 KiB) chega, sem guardar o
  arquivo em memória. O download só avança conforme o stream é lido. Objeto inexistente ou acesso negado saem do
  `DownloadAsync`; uma falha depois disso, inclusive a verificação de integridade do Google no fim do conteúdo, sai da
  leitura, como `Storage.DownloadFailed`. Fechar o stream antes do fim cancela o download. O stream não permite busca e
  não tem `Length`.
- **Exclusão em uma chamada** — `DeleteAsync` devolve `false` quando o objeto não existia, sem consulta antes.
- **Bucket e objeto inexistentes** — o Google responde 404 para os dois, e só a mensagem os diferencia. O serviço
  lança `Storage.BucketNotFound` para o bucket e trata o objeto como inexistente.
- **URL assinada V4** — até 7 dias, com o verbo (`GET` ou `PUT`) dentro da assinatura: a URL de leitura não serve
  para escrever.
- **Upload em blocos** — o `UploadAsync` usa o upload resumível do cliente do Google com blocos do
  `UploadPartSizeMegabytes` (16 MiB por padrão): até esse tamanho, o conteúdo sai num bloco; acima, em vários, e cada
  bloco fica em memória enquanto é enviado. O stream de quem chamou não é fechado, um que permite busca é enviado desde
  o início, e o tamanho volta em `Size`, informado pelo Google.
- **Cache-Control** — o `UploadAsync` grava o `CacheControl` das opções, e o upload direto e o formulário, o da chamada
  ou o das opções. Sem nenhum, vale a regra do Google: segundo a documentação de metadados dele, um objeto de leitura
  pública sem `Cache-Control` é servido com `public, max-age=3600`.

---

## 📤 Upload direto e CORS

### Modo Resumable

O `StartUploadAsync` abre uma **sessão de upload resumível pelo servidor**, com a credencial da própria aplicação,
declarando o tamanho exato (`X-Upload-Content-Length`), o tipo do conteúdo, o `Cache-Control` e a `Origin` da página.
A sessão vem no modo `Resumable`, com a `SessionUri`, que também é o `UploadId`.

Por que o servidor abre a sessão, em vez de uma URL assinada com o método `RESUMABLE` que o navegador usaria para
abri-la:

- **Tamanho exato** — o Google recusa um conteúdo de tamanho diferente do declarado, então a sessão não cria um objeto
  maior que o pedido. Uma URL assinada não carrega o `X-Upload-Content-Length`, que não é um cabeçalho `x-goog-`.
- **Tipo e `Cache-Control` fixos** — vão nos metadados do objeto da sessão, e não na requisição do navegador.
- **Sem permissão de assinatura** — abrir a sessão é uma escrita comum; funciona até com a credencial do
  `gcloud auth application-default login`, que não assina.
- **CORS pela origem** — a URI da sessão é da API JSON, que responde CORS sozinha, sem consultar a configuração do
  bucket, mas só à `Origin` enviada na abertura da sessão. Sem `Origin`, o Google não inclui os cabeçalhos de CORS, e só
  um cliente fora do navegador usa a sessão.

O navegador envia blocos de `PartSize` bytes (um número inteiro de MiB, então sempre múltiplo dos 256 KiB que o Google
exige), em sequência, com `PUT` e `Content-Range: bytes {primeiro}-{último}/{total}`. Cada bloco intermediário é
respondido com `308` e um cabeçalho `Range: bytes=0-{último gravado}`: o próximo bloco começa depois do byte gravado, e
não depois dos bytes enviados. O último bloco responde `200` ou `201` e cria o objeto.

- **Retomada** — depois de uma falha de rede ou de recarregar a página, um `PUT` com corpo vazio e
  `Content-Range: bytes */{total}` devolve `308` com o `Range` gravado (ou sem ele, quando nada foi gravado), ou
  `200`/`201` quando o upload já terminou. O Google ignora os bytes reenviados numa posição já gravada.
- **Validade** — a sessão vale **uma semana**, prazo fixado pelo Google; o `UploadSessionExpirationMinutes` e o
  `Expiration` do pedido não se aplicam, e o `ExpiresAt` mostra a semana. A URI da sessão dá acesso de escrita à chave
  sem outra credencial: guarde o `UploadId` como um segredo e entregue-o só por HTTPS.
- **Conclusão** — o último bloco já criou o objeto. O `CompleteUploadAsync` não recebe partes: pergunta à própria
  sessão se ela terminou, com o mesmo `PUT` vazio e `Content-Range: bytes */*`, e por isso o objeto conferido é o que
  esta sessão criou, nunca um objeto antigo na mesma chave. A sessão que ainda espera conteúdo falha com
  `Storage.UploadIncomplete`; a cancelada ou vencida, com `Storage.UploadNotFound`. A sessão terminada responde com o
  objeto dela, que precisa ter o bucket e a chave registrados (senão, `Storage.UploadIdInvalid`) e o tamanho
  (`Storage.UploadSizeMismatch`). Em seguida, o objeto atual da chave precisa ser a mesma geração: um objeto apagado ou
  trocado depois do upload falha com `Storage.UploadNotFound`. Concluir de novo a mesma sessão devolve o mesmo
  objeto.
- **Abort** — o `AbortUploadAsync` cancela a sessão com um `DELETE` na URI dela (o Google responde `499`); uma sessão
  já terminada, cancelada ou vencida devolve `false`. O `DELETE` e a conclusão só aceitam um `UploadId` com o mesmo
  esquema, host e porta do cliente do Google e no caminho de upload do bucket da chamada
  (`/upload/storage/v1/b/{bucket}/o`), com o `upload_id` como parâmetro de verdade: a credencial do cliente nunca vai a
  um endereço escolhido por terceiros nem alcança outro objeto do host (`Storage.UploadIdInvalid`). A URI da sessão nem
  sempre traz a chave; quando traz (`name`), ela precisa ser a da chamada. A própria URI é a credencial da sessão no
  Google, que a cancela para quem a tiver.

### CORS do bucket

A URI da sessão não precisa do CORS do bucket. O **formulário de upload** e a **URL de escrita** vão para a API XML, que
só responde CORS segundo a configuração do bucket:

```json
[
  {
    "origin": ["https://app.exemplo.com"],
    "method": ["GET", "PUT", "POST"],
    "responseHeader": ["Content-Type"],
    "maxAgeSeconds": 3600
  }
]
```

```bash
gcloud storage buckets update gs://arquivos-da-aplicacao --cors-file=cors.json
```

### Formulário POST assinado

O `CreateUploadFormAsync` assina uma política POST V4 (`UrlSigner.PostPolicy`) que fixa o bucket, a chave, o
`content-type` e o `cache-control` (igualdade exata) e o tamanho (`content-length-range` de 1 byte ao `MaxSize`). A
assinatura depende da credencial, como nas URLs assinadas: sem uma que assine, o formulário lança
`Storage.SigningNotSupported`. O Google nomeia os campos em minúsculas (`content-type`); o navegador os envia como vêm,
e o arquivo vai por último.

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão | Descrição                          |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------ | ---------------------------------- |
| [`Tooark.Storage`](https://www.nuget.org/packages/Tooark.Storage)                                                                               | 5.x    | Contrato e validações comuns       |
| [`Google.Cloud.Storage.V1`](https://www.nuget.org/packages/Google.Cloud.Storage.V1)                                                             | 5.x    | Cliente do Google Cloud Storage    |
| [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)   | 10.x   | Leitura das opções da configuração |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x   | Registro no container              |

---

## 🎯 Boas Práticas

1. **Conta de serviço do ambiente em vez de chave** — no Cloud Run e no GKE, deixe as credenciais vazias e dê os
   papéis à conta de serviço da aplicação.
2. **Chave em cofre, nunca no repositório** — quando precisar de chave, entregue o JSON pelo Secret Manager em
   `CredentialsJson` (`Storage__CredentialsJson`).
3. **Uniform bucket-level access** — controle o acesso pelo IAM do bucket, e não por ACL de objeto.
4. **CORS para o upload direto** — a URL de escrita e o formulário só funcionam no navegador com uma configuração de
   CORS no bucket para a origem da página; a sessão do upload direto precisa da `Origin` da página no
   `DirectUploadRequest.Origin`.

---

## ⚠️ Códigos de Erro e Soluções

Os erros de configuração são `InternalServerErrorException`. Os de opções saem **no início da aplicação**, com as
opções finais, ou, sem host, na primeira injeção do serviço; uma chave desconhecida na seção, no registro
(`AddTooarkStorageGcp`); os de credencial, **no primeiro uso**, quando ela é carregada. Os erros comuns das operações
estão no
[README do `Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md#️-códigos-de-erro-e-soluções).

| Mensagem                                            | Quando       | Descrição                                                                         | Solução                                                                      |
| --------------------------------------------------- | ------------ | --------------------------------------------------------------------------------- | ---------------------------------------------------------------------------- |
| `Options.Storage.Gcp.CredentialsAmbiguous`          | Início       | `CredentialsJson` e `CredentialsPath` juntos                                      | Informe só um dos dois                                                       |
| `Options.Storage.Gcp.CredentialsNotFound;{caminho}` | Início       | O arquivo de `CredentialsPath` não existe                                         | Confira o caminho e o volume montado                                         |
| `Options.Storage.Gcp.CredentialsInvalid`            | Primeiro uso | O JSON não é uma chave de conta de serviço válida                                 | Use a chave JSON gerada para a conta de serviço                              |
| `Options.Storage.Gcp.CredentialsUnavailable`        | Primeiro uso | Sem chave nas opções e sem ADC no ambiente                                        | Informe a chave ou configure o Application Default Credentials               |
| `Storage.SigningNotSupported`                       | Assinatura   | A credencial não assina (credencial de usuário), ou o Google recusou a assinatura | Use uma chave de conta de serviço ou conceda o Service Account Token Creator |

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

# Tooark.Storage

Biblioteca com as abstrações de **storage de objetos em nuvem** da família Tooark: o contrato `IStorageService`
(upload, download, exclusão, metadados e URL assinada), o contrato `IDirectUploadService` (upload direto do navegador e
formulários assinados), os DTOs, as opções comuns e as classes base dos provedores. O pacote **não tem SDK de
nuvem**: cada provedor fica no próprio pacote, e a aplicação carrega só o SDK da nuvem que usa.

| Pacote                                                                                      | Provedor                                                 | SDK                       |
| ------------------------------------------------------------------------------------------- | -------------------------------------------------------- | ------------------------- |
| [`Tooark.Storage.Aws`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Storage.Aws) | Amazon S3 e serviços compatíveis (MinIO, LocalStack, R2) | `AWSSDK.S3`               |
| [`Tooark.Storage.Gcp`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Storage.Gcp) | Google Cloud Storage                                     | `Google.Cloud.Storage.V1` |

O Azure Blob Storage está previsto como `Tooark.Storage.Azure`.

📖 **Documentação:** [Tooark.Storage no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.storage.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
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

- **Um contrato para qualquer nuvem** — o código da aplicação depende só do `IStorageService`. Trocar a AWS pelo
  Google Cloud muda o registro no `Program.cs`, e não o código que envia e baixa arquivos.
- **Arquivos grandes com as mesmas chamadas** — o `UploadAsync` manda conteúdos grandes em partes (multipart do S3,
  upload resumível em blocos do Google Cloud), e o `DownloadAsync` entrega em streaming nos dois provedores, sem
  carregar o arquivo na memória.
- **Upload direto do navegador, um backend só** — o `IDirectUploadService` abre uma sessão de upload e devolve o modo
  dela: **Parts** na AWS, **Resumable** no Google Cloud. O código do backend é o mesmo nos dois; o front-end segue o
  modo.
- **Formulário assinado com limites** — o `CreateUploadFormAsync` gera um formulário POST em que o próprio storage
  confere a chave, o tamanho, o tipo do conteúdo e o `Cache-Control`.
- **URLs assinadas de leitura e escrita** — a de leitura entrega um arquivo privado sem expor o bucket; a de escrita
  deixa o navegador enviar o arquivo direto ao storage, sem passar pela API.
- **Erros do Tooark** — objeto inexistente é `NotFoundException`; bucket inexistente, acesso negado e falhas do
  provedor são `InternalServerErrorException`, com a exceção do SDK guardada em `InnerException`.
- **Validação antes do provedor** — chave em branco ou longa demais, falta de bucket, validade fora do intervalo,
  tamanho acima do limite e tipo de conteúdo inválido são recusados antes de qualquer chamada à nuvem.
- **Um provedor por aplicação** — as opções ficam na seção `Storage`, e cada operação pode apontar outro bucket.

---

## 🔧 Instalação

Instale o pacote do provedor, que traz este:

```bash
dotnet add package Tooark.Storage.Aws
# ou
dotnet add package Tooark.Storage.Gcp
```

O agregador `Tooark` traz só este pacote, com as abstrações, e nenhum provedor: uma aplicação usa uma nuvem, e não faz
sentido carregar os dois SDKs em todo consumidor do agregador.

---

## ⚙️ Configuração

### appsettings.json

As opções comuns ficam na seção `Storage`, junto com as do provedor
([AWS](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Aws/README.pt-BR.md#️-configuração),
[Google Cloud](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Gcp/README.pt-BR.md#️-configuração)):

```json
{
  "Storage": {
    "Bucket": "arquivos-da-aplicacao",
    "SignedUrlExpirationMinutes": 15,
    "UploadPartSizeMegabytes": 16,
    "MaxUploadSizeMegabytes": 5120,
    "UploadSessionExpirationMinutes": 60,
    "CacheControl": "private, max-age=31536000, immutable"
  }
}
```

### Propriedades de `StorageOptions`

| Propriedade                      | Tipo    | Padrão | Para que serve                                                                                                 |
| -------------------------------- | ------- | ------ | -------------------------------------------------------------------------------------------------------------- |
| `Bucket`                         | string? | `null` | Bucket das operações que não informam um                                                                       |
| `SignedUrlExpirationMinutes`     | int     | `5`    | Validade das URLs e formulários assinados pedidos sem validade, de 1 a 10080 minutos (7 dias)                  |
| `UploadPartSizeMegabytes`        | int     | `16`   | Tamanho de cada parte de um upload grande, pelo servidor ou pelo navegador, de 5 a 1024 MiB                    |
| `MaxUploadSizeMegabytes`         | int     | `5120` | Maior arquivo que o navegador envia pelo upload direto ou pelo formulário assinado, de 1 a 5242880 MiB (5 TiB) |
| `UploadSessionExpirationMinutes` | int     | `60`   | Validade das URLs das partes de uma sessão de upload direto pedida sem validade, de 1 a 10080 minutos          |
| `CacheControl`                   | string? | `null` | `Cache-Control` gravado nos objetos enviados sem um próprio                                                    |

- **`Bucket`**: cada operação aceita um bucket próprio, que vale no lugar deste. Sem bucket aqui nem na chamada, a
  operação lança `Storage.BucketNotConfigured`; a falta dele não impede a aplicação de subir, e a existência do bucket
  só é conferida nas operações.
- **`SignedUrlExpirationMinutes`**: vale para o `GetSignedUrlAsync` chamado sem `expiration` e para o
  `CreateUploadFormAsync` chamado sem `Expiration`. Depois do prazo, o storage recusa a URL e quem a recebeu precisa de
  uma nova. Um prazo maior dá tempo para um download ou upload lento, e deixa a URL utilizável por mais tempo se ela
  vazar. A credencial usada na assinatura pode encerrar a URL antes: na AWS, uma URL assinada com credencial
  temporária deixa de valer quando a sessão expira.
- **`UploadPartSizeMegabytes`**: no `UploadAsync`, um conteúdo maior que este valor sai em partes (multipart do S3,
  upload resumível em blocos do Google Cloud), e um menor sai inteiro (num `PutObject` no S3, num bloco no Google
  Cloud); no S3, um stream sem busca sempre sai em multipart. Uma parte inteira fica em memória enquanto é enviada
  quando o stream não permite busca (no S3) e sempre no Google Cloud: um valor maior faz menos requisições e
  usa mais memória por upload em andamento. No upload direto, é o tamanho das partes na AWS e dos blocos no Google
  Cloud; na AWS, sobe sozinho quando o arquivo passaria das 10.000 partes do S3. Num upload pelo servidor de um stream
  sem tamanho conhecido no S3, nada sobe sozinho: o maior objeto possível é este valor vezes 10.000 (156 GiB com o
  padrão). Por ser um número inteiro de MiB, é sempre múltiplo de 256 KiB, como o Google Cloud exige dos blocos. Fora
  de 5 a 1024, a aplicação não sobe, com `Options.Storage.UploadPartSizeInvalid;5;1024`.
- **`MaxUploadSizeMegabytes`**: o teto do `IDirectUploadService`. Uma sessão pedida para um arquivo maior, ou um
  formulário com máximo acima dele, é recusado com `Storage.UploadSizeInvalid;{limite}`; cada chamada declara o
  tamanho do arquivo (sessão) ou um máximo menor (formulário). Não vale para o `UploadAsync`, em que o conteúdo vem do
  próprio servidor. Fora de 1 a 5242880, a aplicação não sobe, com `Options.Storage.MaxUploadSizeInvalid;5242880`.
- **`UploadSessionExpirationMinutes`**: na AWS, a validade da URL de cada parte: o navegador precisa enviar todas as
  partes antes do prazo, ou a aplicação aborta o upload e abre outro. Um prazo maior dá tempo a um arquivo grande
  numa conexão lenta, e deixa as URLs utilizáveis por mais tempo se vazarem. No Google Cloud, não se aplica: a sessão
  resumível vale uma semana, prazo fixado pelo Google. Fora de 1 a 10080, a aplicação não sobe, com
  `Options.Storage.UploadSessionExpirationInvalid;10080`.
- **`CacheControl`**: vale para o `UploadAsync` e para o upload direto e o formulário pedidos sem `CacheControl`. O
  storage devolve o valor em cada download, e navegadores e CDNs decidem por ele quanto tempo guardar o arquivo: um
  prazo longo tira carga do storage, e uma cópia antiga continua sendo servida depois que o objeto muda na mesma chave.
  Sem valor, o objeto fica sem `Cache-Control`, e o cache segue a regra de quem o serve (veja o README do provedor). Um
  valor inválido impede a aplicação de subir, com `Options.Storage.CacheControlInvalid`. O `UploadAsync` não tem
  `Cache-Control` por chamada, para manter o contrato: use esta opção, ou o upload direto.

A seção é lida no registro do provedor com a configuração estrita do Tooark, ligada por padrão: uma chave que o
provedor em uso não conhece, como `CredentialsJson` com o provedor da AWS, falha ali. Os valores são conferidos no
início da aplicação, com as opções finais: a seção, a `Action` do registro e qualquer `services.Configure<...>` ou
`PostConfigure` da aplicação, que pode informar uma credencial lida de um cofre. Um valor fora do intervalo impede a
aplicação de subir; sem host, a falha chega na primeira injeção do serviço. Para receber a falha logo depois de montar
o container, chame `provider.GetService<IStartupValidator>()?.Validate()`. O cliente do provedor é montado com essas
mesmas opções finais.

---

## 📦 Componentes

### `IStorageService`

Toda operação aceita `bucket` (opcional: sem ele, vale o das opções) e um `CancellationToken`.

| Método                                               | Retorno             | Descrição                                                                                                  |
| ---------------------------------------------------- | ------------------- | ---------------------------------------------------------------------------------------------------------- |
| `UploadAsync(key, content, contentType?)`            | `StorageObjectDto`  | Envia o objeto, substituindo o que existir na chave; conteúdo grande sai em partes. O stream não é fechado |
| `DownloadAsync(key)`                                 | `Stream`            | Entrega o conteúdo em streaming; quem chama fecha o stream. Objeto inexistente lança `NotFoundException`   |
| `DeleteAsync(key)`                                   | `bool`              | Exclui o objeto: verdadeiro quando excluiu, falso quando ele não existia                                   |
| `ExistsAsync(key)`                                   | `bool`              | Indica se o objeto existe                                                                                  |
| `GetInfoAsync(key)`                                  | `StorageObjectDto?` | Dados do objeto sem baixar o conteúdo; nulo quando ele não existe                                          |
| `GetSignedUrlAsync(key, expiration?, access = Read)` | `Uri`               | URL temporária para ler (GET) ou escrever (PUT) sem credencial. Sem `expiration`, vale a das opções        |

O `UploadAsync` envia inteiro um stream que permite busca: volta ao início antes do envio, qualquer que seja a posição,
e a posição do stream muda. Um stream sem busca é enviado a partir de onde está.

A URL assinada é calculada **localmente**, sem consultar o storage: gerá-la não confere se o objeto existe.

### `IDirectUploadService`

Registrado pelo `AddTooarkStorageAws` e pelo `AddTooarkStorageGcp` junto do `IStorageService`, com o mesmo cliente e
as mesmas opções. É uma interface separada, para não quebrar quem já implementa o `IStorageService`.

| Método                                             | Retorno                  | Descrição                                                                                                                                                                                                                                     |
| -------------------------------------------------- | ------------------------ | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `StartUploadAsync(DirectUploadRequest)`            | `DirectUploadSessionDto` | Abre uma sessão para o navegador enviar um arquivo grande; devolve o modo, as URLs e o tamanho da parte                                                                                                                                       |
| `CompleteUploadAsync(DirectUploadCompleteRequest)` | `StorageObjectDto`       | **Parts**: confere as partes com o que o storage recebeu e as junta. **Resumable**: não recebe partes; pergunta à sessão se ela terminou e confere que o objeto criado por ela tem a chave e o tamanho registrados e ainda é o atual da chave |
| `AbortUploadAsync(key, uploadId, bucket?)`         | `bool`                   | Descarta o upload: verdadeiro quando abortou, falso quando ele não existia mais                                                                                                                                                               |
| `CreateUploadFormAsync(UploadFormRequest)`         | `UploadFormDto`          | Formulário POST assinado para um arquivo que cabe numa requisição, com chave, tamanho, tipo e `Cache-Control` conferidos pelo storage                                                                                                         |

### `EDirectUploadMode`

| Modo        | Provedor                 | O que o navegador faz                                                                                                                     |
| ----------- | ------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------- |
| `Parts`     | AWS e compatíveis com S3 | Envia cada parte com `PUT` na URL dela (em paralelo, em qualquer ordem), guarda o `ETag` de cada resposta e devolve os números e os ETags |
| `Resumable` | Google Cloud             | Envia blocos de `PartSize` bytes em sequência com `PUT` na `SessionUri`, com `Content-Range`; o último bloco cria o objeto                |

Com o `System.Text.Json`, o modo sai pelo nome (`"Parts"`, `"Resumable"`), com ou sem política de nomes. Um conversor de
enum registrado nas opções do serializador vale no lugar deste, e outro serializador segue a própria regra.

### DTOs do upload direto

`DirectUploadRequest` (entrada do `StartUploadAsync`):

| Propriedade    | Tipo        | Descrição                                                                                                           |
| -------------- | ----------- | ------------------------------------------------------------------------------------------------------------------- |
| `Key`          | `string`    | Chave do objeto que o upload cria; gere-a no servidor                                                               |
| `Size`         | `long`      | Tamanho exato do arquivo, de 1 byte até o `MaxUploadSizeMegabytes`                                                  |
| `ContentType`  | `string`    | Tipo do conteúdo gravado no objeto; o navegador não o escolhe                                                       |
| `CacheControl` | `string?`   | `Cache-Control` do objeto; sem ele, vale o das opções                                                               |
| `Origin`       | `string?`   | Origem da página, como `https://app.exemplo.com`; obrigatória para um navegador no Google Cloud, só validada na AWS |
| `Expiration`   | `TimeSpan?` | Validade das URLs das partes (AWS); sem ela, vale o `UploadSessionExpirationMinutes`                                |
| `Bucket`       | `string?`   | Bucket; sem ele, vale o das opções                                                                                  |

`DirectUploadSessionDto` (o que a API devolve ao navegador):

| Propriedade   | Tipo                                 | Descrição                                                                                                         |
| ------------- | ------------------------------------ | ----------------------------------------------------------------------------------------------------------------- |
| `Bucket`      | `string`                             | Bucket do upload                                                                                                  |
| `Key`         | `string`                             | Chave do objeto                                                                                                   |
| `Mode`        | `EDirectUploadMode`                  | Como o navegador envia o arquivo                                                                                  |
| `UploadId`    | `string`                             | Identificador que a aplicação guarda para concluir ou abortar; no Google Cloud, a própria URI da sessão (segredo) |
| `Size`        | `long`                               | Tamanho do arquivo, como pedido                                                                                   |
| `ContentType` | `string`                             | Tipo do conteúdo gravado no objeto                                                                                |
| `PartSize`    | `long`                               | Tamanho das partes (Parts) ou dos blocos (Resumable, múltiplo de 256 KiB)                                         |
| `Parts`       | `IReadOnlyList<DirectUploadPartDto>` | Um item por parte, com `PartNumber`, `Offset`, `Size` e `Url`; vazia no modo Resumable                            |
| `SessionUri`  | `Uri?`                               | URI da sessão resumível; nula no modo Parts                                                                       |
| `ExpiresAt`   | `DateTimeOffset`                     | Quando as URLs das partes (Parts) ou a sessão (Resumable, uma semana) deixam de valer                             |

O `DirectUploadCompleteRequest` recebe `Key`, `UploadId`, `Size` (o que **a aplicação registrou** ao abrir a sessão, e
não um enviado pelo navegador), `Parts` (lista de `UploadedPartDto` com `PartNumber` e `ETag`; obrigatória no modo
Parts, ignorada no modo Resumable) e `Bucket`.

O `UploadFormRequest` recebe `Key`, `ContentType` (o storage recusa outro), `MaxSize` (bytes; sem ele, vale o
`MaxUploadSizeMegabytes`), `CacheControl`, `Expiration` (sem ela, vale o `SignedUrlExpirationMinutes`) e `Bucket`. O
`UploadFormDto` devolve `Url`, `Fields` (enviados como estão, antes do arquivo), `MaxSize` (pode ser menor que o
pedido quando o provedor tem um teto, como os 5 GiB do POST no S3) e `ExpiresAt`.

### `StorageObjectDto`

| Propriedade    | Tipo              | Descrição                                                       |
| -------------- | ----------------- | --------------------------------------------------------------- |
| `Bucket`       | `string`          | Bucket do objeto                                                |
| `Key`          | `string`          | Chave (nome) do objeto                                          |
| `Size`         | `long?`           | Tamanho em bytes; nulo no upload de um stream sem busca no S3   |
| `ContentType`  | `string?`         | Tipo do conteúdo (MIME)                                         |
| `ETag`         | `string?`         | Versão do conteúdo, sem aspas; o formato varia entre provedores |
| `LastModified` | `DateTimeOffset?` | Data da última alteração, quando o provedor a informa           |

### `ESignedUrlAccess`

`Read` (padrão) gera uma URL de leitura (GET); `Write` gera uma URL de escrita (PUT).

### `StorageServiceBase` e `DirectUploadServiceBase`

Bases para um novo provedor. As operações públicas validam os argumentos e resolvem o bucket e a validade; o provedor
implementa os métodos protegidos `...CoreAsync`, que recebem tudo já resolvido. No `StorageServiceBase`, são o
`UploadCoreAsync`, o `DownloadCoreAsync`, o `DeleteCoreAsync`, o `GetInfoCoreAsync` e o `GetSignedUrlCoreAsync` (o
`ExistsAsync` vem do `GetInfoCoreAsync`); no `DirectUploadServiceBase`, o `StartUploadCoreAsync`, o
`CompleteUploadCoreAsync`, o `AbortUploadCoreAsync` e o `CreateUploadFormCoreAsync`.

O `UploadAsync` volta ao início um stream que permite busca antes de chamar o `UploadCoreAsync`, para o provedor
enviar sempre o conteúdo inteiro; um stream sem busca segue como veio.

As bases também entregam ao provedor, em membros protegidos, o que todo provedor precisa das opções:

- **`UploadPartSizeBytes`** (as duas bases): o `UploadPartSizeMegabytes` em bytes, para as partes e os blocos do
  upload.
- **`DefaultCacheControl`** (`StorageServiceBase`): o `CacheControl` das opções sem espaços nas pontas, ou `null`
  quando não configurado, para o objeto enviado pelo `UploadCoreAsync`.
- **`NormalizeETag`** (as duas bases): o ETag do provedor sem espaços nas pontas e sem aspas, com a mesma regra nas
  duas.

| Validação                                                                                     | Exceção                        | Mensagem                                   |
| --------------------------------------------------------------------------------------------- | ------------------------------ | ------------------------------------------ |
| Chave em branco                                                                               | `BadRequestException`          | `Storage.KeyRequired`                      |
| Chave com mais de 1024 bytes em UTF-8                                                         | `BadRequestException`          | `Storage.KeyTooLong;1024`                  |
| Nenhum bucket informado nem configurado                                                       | `InternalServerErrorException` | `Storage.BucketNotConfigured`              |
| Validade não positiva ou acima de 7 dias                                                      | `BadRequestException`          | `Storage.SignedUrlExpirationInvalid;10080` |
| Tamanho abaixo de 1 byte ou acima do `MaxUploadSizeMegabytes` (sessão, formulário, conclusão) | `BadRequestException`          | `Storage.UploadSizeInvalid;{limite}`       |
| Tipo do conteúdo em branco ou que não é um tipo MIME concreto (`image/*` é recusado)          | `BadRequestException`          | `Storage.ContentTypeInvalid`               |
| `Cache-Control` da chamada inválido                                                           | `BadRequestException`          | `Storage.CacheControlInvalid`              |
| Origem diferente de `http(s)://host[:porta]` (em branco equivale a não informada)             | `BadRequestException`          | `Storage.UploadOriginInvalid`              |
| Identificador do upload em branco                                                             | `BadRequestException`          | `Storage.UploadIdInvalid`                  |
| Parte com número menor que 1, ETag em branco ou número repetido                               | `BadRequestException`          | `Storage.UploadPartsInvalid`               |
| Chave do formulário com a variável `${filename}`                                              | `BadRequestException`          | `Storage.UploadFormKeyInvalid`             |

### Erros do provedor

| Situação                                                                                                 | Exceção                        | Mensagem                     |
| -------------------------------------------------------------------------------------------------------- | ------------------------------ | ---------------------------- |
| Objeto inexistente                                                                                       | `NotFoundException`            | `Storage.ObjectNotFound`     |
| Bucket inexistente                                                                                       | `InternalServerErrorException` | `Storage.BucketNotFound`     |
| Acesso negado                                                                                            | `InternalServerErrorException` | `Storage.AccessDenied`       |
| Qualquer outra falha do provedor                                                                         | `InternalServerErrorException` | `Storage.OperationFailed`    |
| Conclusão antes de o storage receber todo o conteúdo                                                     | `BadRequestException`          | `Storage.UploadIncomplete`   |
| Parte não recebida ou com outro ETag                                                                     | `BadRequestException`          | `Storage.UploadPartsInvalid` |
| Tamanho recebido diferente do registrado                                                                 | `BadRequestException`          | `Storage.UploadSizeMismatch` |
| Upload abortado ou vencido, já concluído (AWS), ou com o objeto apagado ou trocado depois (Google Cloud) | `NotFoundException`            | `Storage.UploadNotFound`     |
| Stream do download falhando depois de começar (Google Cloud)                                             | `InternalServerErrorException` | `Storage.DownloadFailed`     |

Bucket inexistente e acesso negado são `InternalServerErrorException` porque apontam para a configuração da aplicação,
e não para um erro de quem chamou. O cancelamento continua chegando como `OperationCanceledException`.

---

## 📝 Exemplos de Uso

**O pacote não confere de quem é o arquivo.** A chave é opaca, sem separação por usuário nem por tenant: o
`DownloadAsync` e o `GetSignedUrlAsync` atendem qualquer chave do bucket. A autorização é da aplicação: guarde a chave e
o dono no banco, receba na rota o identificador do registro, e não a chave, e confira o acesso antes de baixar ou de
assinar. Nos exemplos, esse registro é o `IArquivos`:

```csharp
public interface IArquivos
{
  // Grava a chave com o usuário e o tenant atuais, e devolve o identificador
  Task<Guid> IncluirAsync(string chave, CancellationToken cancellationToken);

  // Devolve a chave só quando o usuário atual pode ler o arquivo; nos outros casos, null
  Task<string?> ObterChaveAsync(Guid id, CancellationToken cancellationToken);
}
```

### Upload de um arquivo recebido pela API

```csharp
using Microsoft.AspNetCore.Mvc;
using Tooark.Storage.Interfaces;
using Tooark.Utils;
using Tooark.Utils.Enums;

[ApiController]
[Route("documentos")]
public sealed class DocumentoController(IStorageService storage, IArquivos arquivos) : ControllerBase
{
  // Os formatos que a aplicação aceita
  private static readonly EFileFormat[] Formatos = [EFileFormat.Pdf, EFileFormat.Jpeg, EFileFormat.Png];

  [HttpPost]
  public async Task<IActionResult> Enviar(IFormFile arquivo, CancellationToken cancellationToken)
  {
    await using var conteudo = arquivo.OpenReadStream();

    // O tipo e a extensão declarados vêm do usuário: vale o formato reconhecido no conteúdo
    var formato = await FileSignature.DetectAsync(conteudo, cancellationToken);

    if (!Formatos.Contains(formato))
    {
      return BadRequest();
    }

    // A chave é gerada no servidor, e não vem do nome do arquivo do usuário
    var chave = $"documentos/{Guid.NewGuid()}{FileSignature.GetExtension(formato)}";
    var tipo = FileSignature.GetMimeType(formato);
    var objeto = await storage.UploadAsync(chave, conteudo, tipo, cancellationToken: cancellationToken);
    var id = await arquivos.IncluirAsync(objeto.Key, cancellationToken);

    return Ok(new { id, objeto.Size });
  }
}
```

O `FileSignature` é do pacote
[`Tooark.Utils`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Utils/README.pt-BR.md#3-assinatura-de-arquivos).
Ele reconhece o formato pelo início do arquivo, e não garante que o resto seja seguro: por isso o download abaixo
entrega o arquivo como anexo.

### Upload grande pelo servidor

A chamada não muda: acima do `UploadPartSizeMegabytes` (16 MiB por padrão), o `UploadAsync` manda o conteúdo em
partes, e no S3 o multipart é abortado se o envio falhar no meio.

```csharp
await using var backup = File.OpenRead("/backups/2026-11-29.tar"); // 20 GB
await storage.UploadAsync("backups/2026-11-29.tar", backup, "application/x-tar", cancellationToken: cancellationToken);
```

A memória fica em uma parte por upload em andamento no Google Cloud, e no S3 quando o stream não permite busca; um
stream com busca no S3 é lido parte a parte, sem buffer. Um stream sem busca no S3 chega no máximo a tamanho da parte
× 10.000.

### Download em streaming

Os dois provedores devolvem um stream que lê da rede conforme é consumido. Feche-o (`await using`, ou devolva-o com
`File(...)`, que o fecha no fim da resposta) para liberar a conexão; no Google Cloud, fechar antes do fim cancela o
download.

```csharp
[HttpGet("{id:guid}/conteudo")]
public async Task<IActionResult> Baixar(Guid id, CancellationToken cancellationToken)
{
  // A chave vem do registro da aplicação, que confere o dono, e não da rota
  var chave = await arquivos.ObterChaveAsync(id, cancellationToken);

  if (chave is null)
  {
    return NotFound();
  }

  var dados = await storage.GetInfoAsync(chave, cancellationToken: cancellationToken);

  if (dados is null)
  {
    return NotFound();
  }

  var conteudo = await storage.DownloadAsync(chave, cancellationToken: cancellationToken);

  // O arquivo veio de um usuário: com o nome no File(...), a resposta sai como anexo, e o navegador salva o arquivo em
  // vez de abri-lo como uma página da API. O nosniff impede o navegador de adivinhar outro tipo
  Response.Headers.XContentTypeOptions = "nosniff";

  return File(conteudo, dados.ContentType ?? "application/octet-stream", Path.GetFileName(chave));
}
```

O stream não permite busca e não tem `Length`: copie-o para um `MemoryStream` se precisar de um dos dois. Objeto
inexistente ou acesso negado saem do `DownloadAsync`; uma falha depois de o download começar sai da leitura (no Google
Cloud, `Storage.DownloadFailed`).

### Upload direto de um arquivo grande

O mesmo backend atende os dois provedores: abre a sessão, guarda a chave, o `UploadId` e o tamanho, devolve a sessão ao
navegador e, quando o navegador avisa o fim, conclui com o tamanho **registrado**.

```csharp
using Tooark.Storage.Dtos;
using Tooark.Storage.Interfaces;

[ApiController]
[Route("videos")]
public sealed class UploadDeVideoController(IDirectUploadService uploads, IUploadsPendentes pendentes) : ControllerBase
{
  [HttpPost("uploads")]
  public async Task<IActionResult> Iniciar(IniciarUploadDeVideo corpo, CancellationToken cancellationToken)
  {
    // As regras de tamanho e de tipo são da aplicação; a chave vem do servidor
    var chave = $"videos/{Guid.NewGuid()}";

    var sessao = await uploads.StartUploadAsync(new DirectUploadRequest
    {
      Key = chave,
      Size = corpo.Tamanho,
      ContentType = corpo.Tipo,
      // O Google Cloud responde CORS só a esta origem; confira-a com as origens que a API aceita
      Origin = Request.Headers.Origin.ToString()
    }, cancellationToken);

    await pendentes.IncluirAsync(chave, sessao.UploadId, corpo.Tamanho, cancellationToken);

    return Ok(sessao);
  }

  [HttpPost("uploads/concluir")]
  public async Task<IActionResult> Concluir(ConcluirUploadDeVideo corpo, CancellationToken cancellationToken)
  {
    // O UploadId e o tamanho vêm do registro da aplicação, e não do navegador
    var upload = await pendentes.ObterAsync(corpo.Chave, cancellationToken);

    var gravado = await uploads.CompleteUploadAsync(new DirectUploadCompleteRequest
    {
      Key = upload.Chave,
      UploadId = upload.UploadId,
      Size = upload.Tamanho,
      Parts = corpo.Partes // vazia no modo Resumable
    }, cancellationToken);

    // A fila, o processamento e o estado "pronto" ficam na aplicação
    await pendentes.MarcarRecebidoAsync(upload.Chave, cancellationToken);

    return Ok(new { gravado.Key, gravado.Size });
  }
}
```

O navegador segue o modo da sessão:

```ts
const sessao = await api.post("/videos/uploads", {
  tamanho: arquivo.size,
  tipo: arquivo.type,
});
let partes: { partNumber: number; eTag: string }[] = [];

if (sessao.mode === "Parts") {
  // AWS: uma URL por parte; quatro por vez, guardando o ETag de cada resposta
  const fila = [...sessao.parts];
  await Promise.all(
    Array.from({ length: 4 }, async () => {
      for (let parte = fila.shift(); parte; parte = fila.shift()) {
        const resposta = await fetch(parte.url, {
          method: "PUT",
          body: arquivo.slice(parte.offset, parte.offset + parte.size),
        });
        if (!resposta.ok)
          throw new Error(`parte ${parte.partNumber}: ${resposta.status}`);
        partes.push({
          partNumber: parte.partNumber,
          eTag: resposta.headers.get("ETag")!,
        }); // o CORS do bucket expõe o ETag
      }
    }),
  );
} else {
  // Google Cloud: uma sessão, blocos em sequência; retoma do que o Google gravou
  let posicao = await posicaoGravada(sessao.sessionUri, arquivo.size);
  while (posicao < arquivo.size) {
    const fim = Math.min(posicao + sessao.partSize, arquivo.size);
    const resposta = await fetch(sessao.sessionUri, {
      method: "PUT",
      headers: {
        "Content-Range": `bytes ${posicao}-${fim - 1}/${arquivo.size}`,
      },
      body: arquivo.slice(posicao, fim),
    });
    if (resposta.status === 308) {
      // Bloco recebido: segue do que foi gravado, que pode ser menos que o enviado
      const proxima = proximaPosicao(resposta);
      if (proxima <= posicao)
        throw new Error(
          "o Google não gravou nada novo; confira se o cabeçalho Range é legível",
        );
      posicao = proxima;
    } else if (resposta.ok)
      posicao = arquivo.size; // 200/201: o último bloco criou o objeto
    else throw new Error(`bloco em ${posicao}: ${resposta.status}`);
  }
}

await api.post("/videos/uploads/concluir", { chave: sessao.key, partes });

// Pergunta ao Google quanto ele já tem (depois de recarregar a página ou de uma falha de rede)
async function posicaoGravada(
  sessionUri: string,
  tamanho: number,
): Promise<number> {
  const resposta = await fetch(sessionUri, {
    method: "PUT",
    headers: { "Content-Range": `bytes */${tamanho}` },
  });
  return resposta.status === 308
    ? proximaPosicao(resposta)
    : resposta.ok
      ? tamanho
      : 0;
}

// "Range: bytes=0-8388607" quer dizer 8388608 bytes gravados; sem o cabeçalho, nada foi gravado
function proximaPosicao(resposta: Response): number {
  const faixa = resposta.headers.get("Range");
  return faixa ? Number(faixa.split("-")[1]) + 1 : 0;
}
```

Se o usuário desistir, ou a conclusão for recusada, chame `AbortUploadAsync(chave, uploadId)`: no S3, as partes já
enviadas são cobradas até lá.

### Formulário de upload com limite de tamanho e tipo

Para um arquivo que cabe numa requisição (um avatar, um documento), o formulário assinado faz o próprio storage recusar
outra chave, um arquivo maior ou outro tipo.

```csharp
[HttpPost("formulario-avatar")]
public async Task<IActionResult> FormularioAvatar([FromQuery] string tipo, CancellationToken cancellationToken)
{
  if (tipo is not ("image/png" or "image/jpeg" or "image/webp"))
  {
    return BadRequest();
  }

  var formulario = await uploads.CreateUploadFormAsync(new UploadFormRequest
  {
    Key = $"avatares/{Guid.NewGuid()}",
    ContentType = tipo,
    MaxSize = 5 * 1024 * 1024,
    CacheControl = "public, max-age=86400"
  }, cancellationToken);

  return Ok(formulario);
}
```

```ts
const formulario = await api.post(
  `/perfil/formulario-avatar?tipo=${encodeURIComponent(arquivo.type)}`,
);
const corpo = new FormData();
for (const [nome, valor] of Object.entries(formulario.fields))
  corpo.append(nome, valor as string);
corpo.append("file", arquivo); // o arquivo vai por último
const resposta = await fetch(formulario.url, { method: "POST", body: corpo });
// 204: gravado; 400 ou 403: fora das regras assinadas (tamanho, tipo, formulário vencido)
```

### Link temporário para um arquivo privado

```csharp
[HttpGet("{id:guid}")]
public async Task<IActionResult> Abrir(Guid id, CancellationToken cancellationToken)
{
  // Quem tem a URL assinada lê o arquivo sem credencial: a conferência do dono vem antes de assinar
  var chave = await arquivos.ObterChaveAsync(id, cancellationToken);

  if (chave is null || !await storage.ExistsAsync(chave, cancellationToken: cancellationToken))
  {
    return NotFound();
  }

  var url = await storage.GetSignedUrlAsync(chave, TimeSpan.FromMinutes(10), cancellationToken: cancellationToken);

  return Redirect(url.ToString());
}
```

### Upload direto com URL de escrita

A API gera a chave e uma URL de escrita; o navegador envia o arquivo com `PUT`, sem o conteúdo passar pela API. A URL
**não limita o tamanho nem o tipo**: quem a tem envia qualquer conteúdo à chave até a validade acabar. Para arquivos
escolhidos pelo usuário, prefira o formulário de upload acima.

```csharp
using Tooark.Storage.Enums;

[HttpPost("upload-url")]
public async Task<IActionResult> GerarUrlDeUpload(CancellationToken cancellationToken)
{
  var chave = $"uploads/{Guid.NewGuid()}";
  var url = await storage.GetSignedUrlAsync(chave, access: ESignedUrlAccess.Write, cancellationToken: cancellationToken);

  return Ok(new { chave, url });
}
```

```ts
const { chave, url } = await api.post("/documentos/upload-url");
await fetch(url, { method: "PUT", body: arquivo });
```

### Mídia do `@tooark/wysiwyg`

O editor [`@tooark/wysiwyg`](https://www.npmjs.com/package/@tooark/wysiwyg) guarda imagens e vídeos pelo gancho
`uploadFile`, e o JSON salvo leva a URL. Grave a **chave** no registro da aplicação e devolva um caminho da própria
API, que confere o acesso e gera uma URL assinada nova a cada vez: uma URL assinada no JSON expiraria em no máximo 7
dias. O caminho relativo começa com `/`, que o componente e o `Tooark.Sanitizers` aceitam.

```ts
editor.uploadFile = async (file) => {
  const { id } = await api.enviar(file); // POST /documentos, como no primeiro exemplo
  return { src: `/documentos/${id}`, alt: file.name }; // GET /documentos/{id} redireciona
};
```

### Trocando de provedor

Só o registro muda:

```csharp
// builder.Services.AddTooarkStorageAws(builder.Configuration);
builder.Services.AddTooarkStorageGcp(builder.Configuration);
```

### CORS e limites

Um navegador em outra origem só envia ao storage o que as regras de CORS permitem. O que cada fluxo precisa:

| Fluxo                                          | AWS (e compatíveis com S3)                           | Google Cloud                                          |
| ---------------------------------------------- | ---------------------------------------------------- | ----------------------------------------------------- |
| URL de escrita (`GetSignedUrlAsync`, `Write`)  | CORS do bucket com `PUT` da origem da página         | CORS do bucket com `PUT` da origem da página          |
| Formulário de upload (`CreateUploadFormAsync`) | CORS do bucket com `POST`                            | CORS do bucket com `POST`                             |
| Upload direto (`StartUploadAsync`)             | CORS do bucket com `PUT` e `ExposeHeaders: ["ETag"]` | `Origin` na sessão; o CORS do bucket não é consultado |

A configuração de cada provedor está no README dele
([AWS](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Aws/README.pt-BR.md#-upload-direto-e-cors),
[Google Cloud](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage.Gcp/README.pt-BR.md#-upload-direto-e-cors)).

| Limite                     | AWS                                                  | Google Cloud                                               |
| -------------------------- | ---------------------------------------------------- | ---------------------------------------------------------- |
| Parte ou bloco             | 5 MiB a 5 GiB, menos a última; opção de 5 a 1024 MiB | Múltiplo de 256 KiB, menos o último; opção em MiB inteiros |
| Partes por upload          | 10.000 (a parte do upload direto sobe sozinha)       | Sem limite                                                 |
| Arquivo do upload direto   | Até o `MaxUploadSizeMegabytes` (teto de 5 TiB)       | Até o `MaxUploadSizeMegabytes` (teto de 5 TiB)             |
| Formulário de upload       | 5 GiB (um `MaxSize` maior é reduzido)                | Até o `MaxUploadSizeMegabytes`                             |
| URLs das partes ou sessão  | `UploadSessionExpirationMinutes`, até 7 dias         | Uma semana, fixada pelo Google                             |
| URL e formulário assinados | Até 7 dias                                           | Até 7 dias                                                 |

---

## 📋 Dependências

| Pacote                                                                  | Versão | Descrição                                                      |
| ----------------------------------------------------------------------- | ------ | -------------------------------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) | 5.x    | Exceções (`BadRequestException`, `NotFoundException` e demais) |

O pacote roda no runtime base do .NET, sem o ASP.NET Core e sem SDK de nuvem.

---

## 🎯 Boas Práticas

1. **Gere a chave no servidor** — o nome do arquivo do usuário pode sobrescrever outro objeto ou trazer caminhos
   inesperados; use um identificador gerado e guarde o nome original à parte, se precisar dele.
2. **Grave a chave, e não a URL assinada** — a URL expira; gere uma nova quando o arquivo for acessado.
3. **Bucket privado e URL assinada** — em vez de bucket público, entregue cada arquivo com uma URL de validade curta.
4. **Credenciais do ambiente** — prefira a role da AWS ou o Application Default Credentials do Google a chaves na
   configuração; veja o README de cada provedor.
5. **Arquivos grandes direto do storage** — baixar pela API ocupa uma conexão da API durante toda a transferência; a
   URL de leitura entrega o arquivo direto do storage.
6. **Registre o upload no servidor** — guarde a chave, o `UploadId` e o tamanho ao abrir a sessão, e conclua com o
   tamanho registrado: é o que impede um navegador de criar um objeto maior que o pedido.
7. **Aborte o que abandonar** — chame `AbortUploadAsync` num upload abandonado ou numa conclusão recusada; no S3,
   inclua também uma regra de ciclo de vida que aborta multiparts incompletos.
8. **Formulário em vez da URL de escrita** — para arquivos escolhidos pelo usuário, o `CreateUploadFormAsync` deixa o
   storage conferir o tamanho e o tipo; a URL de escrita não confere nenhum dos dois.
9. **Arquivo de usuário sai como anexo** — um HTML ou um SVG aberto pelo domínio da API roda script na origem dela.
   Confira o formato pelo conteúdo no upload, e responda o download com `Content-Disposition: attachment` e `nosniff`;
   para mostrar uma imagem na página, sirva sem o anexo só os tipos de uma lista, sem o SVG.
10. **Confira o dono antes de entregar** — o pacote não separa usuários nem tenants. Não receba a chave pela rota:
    busque-a no registro da aplicação, pelo identificador, e só baixe ou assine quando quem pede pode ler o arquivo.

---

## ⚠️ Códigos de Erro e Soluções

| Mensagem                                               | Exceção                        | Descrição                                                                                                              | Solução                                                       |
| ------------------------------------------------------ | ------------------------------ | ---------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------- |
| `Storage.KeyRequired`                                  | `BadRequestException`          | Chave do objeto em branco                                                                                              | Informe a chave                                               |
| `Storage.KeyTooLong;1024`                              | `BadRequestException`          | Chave com mais de 1024 bytes em UTF-8                                                                                  | Encurte a chave                                               |
| `Storage.SignedUrlExpirationInvalid;10080`             | `BadRequestException`          | Validade de URL, formulário ou sessão não positiva ou acima de 7 dias                                                  | Use uma validade entre 1 minuto e 7 dias                      |
| `Storage.UploadSizeInvalid;{limite}`                   | `BadRequestException`          | Tamanho abaixo de 1 byte ou acima do `MaxUploadSizeMegabytes`                                                          | Confira o tamanho do arquivo, ou aumente o limite nas opções  |
| `Storage.ContentTypeInvalid`                           | `BadRequestException`          | Tipo do conteúdo em branco ou que não é um tipo MIME concreto                                                          | Use um tipo como `image/png`                                  |
| `Storage.CacheControlInvalid`                          | `BadRequestException`          | `Cache-Control` inválido na chamada                                                                                    | Use um valor como `public, max-age=60`                        |
| `Storage.UploadOriginInvalid`                          | `BadRequestException`          | Origem com caminho, outro esquema ou credencial                                                                        | Informe a origem da página, como `https://app.exemplo.com`    |
| `Storage.UploadIdInvalid`                              | `BadRequestException`          | Identificador do upload em branco, de outro storage, ou sessão de outro bucket ou chave (Google Cloud)                 | Informe o `UploadId` da sessão                                |
| `Storage.UploadPartsInvalid`                           | `BadRequestException`          | Partes inválidas, ou que não conferem com o que o storage recebeu                                                      | Envie a parte de novo e conclua com os ETags devolvidos       |
| `Storage.UploadIncomplete`                             | `BadRequestException`          | Conclusão antes de o storage receber todo o conteúdo                                                                   | Termine de enviar o arquivo e conclua                         |
| `Storage.UploadSizeMismatch`                           | `BadRequestException`          | O tamanho recebido difere do registrado                                                                                | Aborte o upload e abra outro                                  |
| `Storage.UploadFormKeyInvalid`                         | `BadRequestException`          | Chave do formulário com `${filename}`                                                                                  | Gere a chave inteira no servidor                              |
| `Storage.BucketNotConfigured`                          | `InternalServerErrorException` | Nenhum bucket na chamada nem nas opções                                                                                | Configure `Storage:Bucket` ou informe o bucket na chamada     |
| `Storage.ObjectNotFound`                               | `NotFoundException`            | O objeto não existe                                                                                                    | Confira a chave; use `ExistsAsync` quando a ausência é normal |
| `Storage.UploadNotFound`                               | `NotFoundException`            | O upload foi abortado ou venceu, já foi concluído (AWS), ou o objeto dele foi apagado ou trocado depois (Google Cloud) | Abra uma nova sessão                                          |
| `Storage.BucketNotFound`                               | `InternalServerErrorException` | O bucket não existe                                                                                                    | Confira o nome do bucket e a região ou o projeto              |
| `Storage.AccessDenied`                                 | `InternalServerErrorException` | A credencial não tem permissão no bucket                                                                               | Conceda a permissão à identidade da aplicação                 |
| `Storage.OperationFailed`                              | `InternalServerErrorException` | Falha do provedor, do SDK ou da rede                                                                                   | Veja a `InnerException`                                       |
| `Storage.DownloadFailed`                               | `InternalServerErrorException` | O stream do download falhou depois de começar (Google Cloud)                                                           | Baixe de novo; veja a `InnerException`                        |
| `Options.Storage.SignedUrlExpirationInvalid;10080`     | `InternalServerErrorException` | `SignedUrlExpirationMinutes` fora de 1 a 10080                                                                         | Ajuste a validade padrão nas opções                           |
| `Options.Storage.UploadPartSizeInvalid;5;1024`         | `InternalServerErrorException` | `UploadPartSizeMegabytes` fora de 5 a 1024                                                                             | Ajuste o tamanho da parte nas opções                          |
| `Options.Storage.MaxUploadSizeInvalid;5242880`         | `InternalServerErrorException` | `MaxUploadSizeMegabytes` fora de 1 a 5242880                                                                           | Ajuste o limite de upload nas opções                          |
| `Options.Storage.UploadSessionExpirationInvalid;10080` | `InternalServerErrorException` | `UploadSessionExpirationMinutes` fora de 1 a 10080                                                                     | Ajuste a validade da sessão nas opções                        |
| `Options.Storage.CacheControlInvalid`                  | `InternalServerErrorException` | `CacheControl` inválido nas opções                                                                                     | Corrija o valor, como `private, max-age=600`                  |

Os erros próprios de cada provedor estão no README dele.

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

# Tooark.AspNetCore

Biblioteca que concentra o que o Tooark tem de específico de ASP.NET Core, mantendo os pacotes de uso geral livres do requisito de runtime. Os pacotes cujo propósito é integrar com o ASP.NET Core (`Tooark.Dtos`, `Tooark.Observability`, `Tooark.Securities.OpenId`) declaram o framework compartilhado por conta própria.

📖 **Documentação:** [Tooark.AspNetCore no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.aspnetcore.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Componentes](#-componentes)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Dependências](#-dependências)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📖 Visão Geral

O pacote `Tooark.AspNetCore` fornece:

- extensões para tipos do ASP.NET Core: o `ModelStateDictionary` e o `IFormFile`;
- a conversão e a validação de arquivos enviados, com as extensões de `IFormFile` do `FormFileExtension`;
- o corpo `ResponseDto` para as falhas de validação dos controllers com `[ApiController]`, com `AddTooarkModelStateEnvelope`;
- a validação dos atributos do `Tooark.Attributes` no MVC sem a mensagem duplicada do campo ausente, com `AddTooarkValidationAttributes`;
- Problem Details (RFC 9457) para as exceções do `Tooark.Exceptions`, em controllers e minimal APIs, com `AddTooarkProblemDetails`;
- resultados para minimal APIs que respondem uma notificação ou uma exceção com o mesmo Problem Details, com `TooarkResults`;
- o tenant de cada requisição, resolvido uma vez a partir do usuário autenticado e mapeado para o identificador interno do tenant, com `AddTooarkTenant` e `UseTooarkTenant`;
- o lugar para onde o requisito de ASP.NET Core foi movido, tirando-o dos pacotes de uso geral;
- integração com o localizador do `Tooark.Extensions`, traduzindo as chaves de erro das validações;
- o lugar dos filtros e middlewares da família.

**Por que o pacote existe.** O `Microsoft.AspNetCore.App` não é uma dependência NuGet comum: declará-lo faz a
aplicação **exigir o runtime do ASP.NET Core instalado**, e esse requisito é contagioso — propaga para todo
pacote que referencia, e para quem referencia esses.

Até a v3 o requisito vinha do `Tooark.Extensions`, por causa de um único arquivo. Na prática,
um worker service ou uma ferramenta de linha de comando que usasse o `Tooark.ValueObjects` recebia
`Microsoft.AspNetCore.App` no próprio `runtimeconfig.json` e não subia em uma imagem
`mcr.microsoft.com/dotnet/runtime`.

A partir da v4 o requisito mora aqui. Quem faz web referencia este pacote; quem não faz, não paga por ele.

| Pacote                                                                                                         | Exige o runtime do ASP.NET Core                                                                                     |
| -------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------- |
| `Tooark.AspNetCore`                                                                                            | **sim** — é o propósito dele                                                                                        |
| `Tooark.Dtos`                                                                                                  | **sim** — `SearchDto`, `PaginationDto` e `ResponseDto` usam tipos do MVC e do Http                                  |
| `Tooark.Observability`, `Tooark.Securities` e `Tooark.Securities.OpenId`                                       | **sim** — integram com o ASP.NET Core (o `Tooark.Securities`, pelo `Microsoft.AspNetCore.Authentication.JwtBearer`) |
| `Tooark` (agregador)                                                                                           | **sim** — por referenciar os pacotes acima                                                                          |
| `Tooark.Extensions`, `Tooark.Utils`, `Tooark.ValueObjects`, `Tooark.Entities`, `Tooark.Attributes` e os demais | não                                                                                                                 |

---

## 🔧 Instalação

```bash
dotnet add package Tooark.AspNetCore
```

`GetErrors` e as [extensões de `IFormFile`](#arquivos-enviados) são métodos de extensão e funcionam sem
configuração. A [resposta de validação](#resposta-de-validação)
e a [validação dos atributos](#atributos-do-tooark-na-validação-do-mvc) têm registro, e os dois são
**opcionais**: nem o pacote nem o `AddTooarkService` do agregador `Tooark` os ligam por conta própria. A resposta
muda o corpo de toda falha de validação da API, e a validação dos atributos muda as mensagens de um campo ausente.

```csharp
using Tooark.AspNetCore.Injections;

builder.Services.AddControllers();
builder.Services.AddTooarkModelStateEnvelope();
builder.Services.AddTooarkValidationAttributes();
```

O [Problem Details para as exceções](#problem-details-para-as-exceções) também é opcional, e precisa do
middleware `UseExceptionHandler` no pipeline, sem argumentos:

```csharp
using Tooark.AspNetCore.Injections;

builder.Services.AddTooarkProblemDetails();

var app = builder.Build();
app.UseExceptionHandler();
```

A [resolução do tenant](#resolução-do-tenant) também é opcional, e precisa do middleware `UseTooarkTenant` depois da
autenticação:

```csharp
using Tooark.AspNetCore.Injections;
using Tooark.AspNetCore.Middlewares;

builder.Services.AddTooarkTenant();

var app = builder.Build();
app.UseAuthentication();
app.UseTooarkTenant();
app.UseAuthorization();
```

> **Requisito de runtime**: por declarar o framework compartilhado, quem consome este pacote precisa do
> runtime do ASP.NET Core instalado. Em uma imagem Docker, use `mcr.microsoft.com/dotnet/aspnet` no lugar de
> `mcr.microsoft.com/dotnet/runtime`. Uma aplicação web já usa essa imagem, então na prática nada muda.

---

## 📦 Componentes

### Extensões de ModelState

- `ModelStateExtension.GetErrors(ModelStateDictionary)`: devolve as mensagens de erro do ModelState.

Percorre todas as entradas do `ModelStateDictionary` e reúne o `ErrorMessage` de cada erro em uma única
lista. Um campo com mais de um erro contribui com todas as mensagens dele, juntas e na ordem em que foram
registradas. Entre os campos, a ordem é a do `ModelStateDictionary`: vem das chaves, e não da ordem em que os
campos foram validados, mas também não é alfabética — hoje, os campos de primeiro nível vêm antes dos aninhados
e as chaves mais curtas antes das mais longas (`Cpf` antes de `Email`). Não dependa da posição de um erro na
lista.

Um erro sem texto — registrado só com uma exceção, ou com uma mensagem em branco — vira a chave
`Field.Invalid;{chave}`, ou `BadRequest` quando não está ligado a um campo. O ASP.NET Core registra erros só com
a exceção quando a mensagem dela não é segura para o cliente — um corpo JSON malformado com
`AllowInputFormatterExceptionMessages = false`, por exemplo — e quando o `MaxModelValidationErrors` é atingido.
A mensagem da exceção nunca é usada. Até a v4.5.0 esses erros voltavam com o texto vazio ou em branco.

### Resposta de validação

- `TooarkDependencyInjection.AddTooarkModelStateEnvelope(IServiceCollection)`: faz a falha de validação de um
  controller com `[ApiController]` responder com um `ResponseDto<object>`, no lugar do
  `ValidationProblemDetails` do ASP.NET Core.

Em um controller com `[ApiController]`, o ASP.NET Core confere o ModelState antes de a action rodar e, quando ele
é inválido, responde 400 com o corpo montado pelo `ApiBehaviorOptions.InvalidModelStateResponseFactory`. O
método troca essa factory por uma que responde 400 com um
[`ResponseDto<object>`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Dtos): `Data` nulo e `Errors`
com as mensagens do `GetErrors`, já traduzidas pelo próprio `ResponseDto`. As chaves viram texto, e as mensagens
do model binding chegam inalteradas.

O que muda para o cliente:

|                     | `ValidationProblemDetails` (padrão do ASP.NET Core) | `ResponseDto<object>` (com o envelope) |
| ------------------- | --------------------------------------------------- | -------------------------------------- |
| Content type        | `application/problem+json`                          | `application/json`                     |
| Erros               | por campo: `{"Email": ["..."]}`, sem tradução       | uma lista única: `["..."]`, traduzida  |
| Demais propriedades | `type`, `title`, `status`, `traceId`                | `data`, `pagination`, `metadata`       |

Com o [`AddTooarkProblemDetails`](#problem-details-para-as-exceções), a coluna do ASP.NET Core passa a sair com a lista
`errors` do Tooark, traduzida, a menos que a `ConvertValidationProblems` seja desligada.

**O envelope não escolhe as mensagens.** Ele muda o corpo da resposta, não o que a validação registra no
ModelState. Com `<Nullable>enable</Nullable>`, um campo não anulável com atributo do `Tooark.Attributes` chega
ausente com duas mensagens: a chave `Field.Required`, traduzida, e o `The Email field is required.` do
`[Required]` que o MVC infere, que não é chave de tradução e chega como o framework o escreve. Não é defeito do
envelope nem do atributo: quem retira a mensagem do framework é o
[`AddTooarkValidationAttributes`](#atributos-do-tooark-na-validação-do-mvc), um registro à parte. A aplicação
que valida os DTOs com os atributos do Tooark chama os dois.

**A ordem do registro não importa.** O `AddControllers` atribui a factory padrão enquanto as opções são montadas,
e venceria se viesse depois de um `Configure` comum. O envelope é aplicado depois de todas as configurações
(`PostConfigure`), então vence tanto registrado antes quanto depois do `AddControllers`. Pelo mesmo motivo, uma
factory própria da aplicação definida com `ConfigureApiBehaviorOptions` é substituída: a aplicação que precisa da
própria factory não chama este método. Chamá-lo duas vezes não tem efeito colateral.

**Onde não se aplica.** Só onde o ASP.NET Core chama a factory:

- controllers sem `[ApiController]`, que não têm a checagem automática: use o `GetErrors` na action ou um
  [filtro](#exemplo-de-filtro-para-controllers-sem-apicontroller);
- `SuppressModelStateInvalidFilter = true`, que desliga a checagem automática;
- minimal APIs, que não têm ModelState.

**OpenAPI.** O método muda a resposta, não a descrição da API. Um `[ProducesResponseType(400)]` sem tipo continua
documentado como `ProblemDetails`, o tipo de erro que o ASP.NET Core assume para `[ApiController]`. Para a
documentação bater com a resposta, declare o tipo de erro uma vez no projeto dos controllers:

```csharp
using Microsoft.AspNetCore.Mvc;
using Tooark.Dtos;

[assembly: ProducesErrorResponseType(typeof(ResponseDto<object>))]
```

### Atributos do Tooark na validação do MVC

- `TooarkDependencyInjection.AddTooarkValidationAttributes(IServiceCollection)`: faz o MVC deixar de inferir
  `[Required]` nos membros validados por um atributo do
  [`Tooark.Attributes`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Attributes).

Com `<Nullable>enable</Nullable>`, o MVC trata todo tipo de referência não anulável como se tivesse `[Required]`,
com a mensagem do framework (`The Email field is required.`), que não é chave de tradução. Os atributos do
`Tooark.Attributes` já reportam o valor ausente com a chave `Field.Required`, então, sem o registro, um campo
ausente recebe as duas mensagens. Com o registro, fica só a chave do atributo:

| Membro ausente                             | Sem o registro                                          | Com o registro                |
| ------------------------------------------ | ------------------------------------------------------- | ----------------------------- |
| `[EmailValidation] string Email`           | `The Email field is required.` e `Field.Required;Email` | `Field.Required;Email`        |
| `string Nome`, sem atributo do Tooark      | `The Nome field is required.`                           | `The Nome field is required.` |
| `[Required][EmailValidation] string Email` | as duas mensagens                                       | as duas mensagens             |

**O alcance é o dos atributos do Tooark.** O `[Required]` inferido só sai de um membro que tem atributo do
Tooark. Um `[Required]` declarado no membro fica, porque é escolha de quem escreveu o DTO, e os membros sem
atributo do Tooark mantêm a inferência. Essa é a diferença para o
`SuppressImplicitRequiredAttributeForNonNullableReferenceTypes`, que desliga a inferência em todos os DTOs da
aplicação. O membro continua marcado como obrigatório nos metadados do MVC, o que é verdade: o atributo recusa o
valor ausente.

**A ordem do registro não importa.** O provedor que infere o `[Required]` entra nas opções do MVC com o
`AddControllers`. O registro é aplicado depois de todas as configurações (`PostConfigure`), então roda depois
desse provedor, chamado antes ou depois do `AddControllers`. Chamá-lo duas vezes não repete o registro.

**Onde se aplica.** Na validação do MVC: record posicional, classe e parâmetro de action, em controllers com ou
sem `[ApiController]` e com ou sem o [envelope](#resposta-de-validação). As minimal APIs não passam pelas opções
do MVC.

**Não é ligado pelo envelope.** O `AddTooarkModelStateEnvelope` e este registro são independentes, e nenhum dos
dois chama o outro: este escolhe as mensagens do campo ausente, e o envelope, o corpo em que elas chegam ao
cliente.

### Problem Details para as exceções

- `TooarkDependencyInjection.AddTooarkProblemDetails(IServiceCollection, Action<ProblemDetailsOptions>?)`: faz as
  exceções do [`Tooark.Exceptions`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Exceptions)
  responderem com Problem Details ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457)), no status que cada
  exceção define, em controllers e minimal APIs.
- `TooarkDependencyInjection.AddTooarkProblemDetails(IServiceCollection, IConfiguration, Action<TooarkProblemDetailsOptions>?)`:
  o mesmo registro, com as `TooarkProblemDetailsOptions` lidas da seção `ProblemDetails` da configuração (desde a
  v5.1.0; veja [opções pela configuração](#opções-pela-configuração)).
- `TooarkExceptionHandler`: o `IExceptionHandler` que o registro acrescenta. Pode ser registrado sozinho com
  `AddExceptionHandler<TooarkExceptionHandler>()`, ao lado do `AddProblemDetails()`.
- `ProblemDetailsError`: um item da lista `errors` do corpo, com `code`, `key` e `message`.
- `TooarkProblemDetailsOptions`: o nível do log de cada exceção tratada e a conversão das falhas de validação do
  ASP.NET Core para a lista `errors`.

Sem ele, uma `NotFoundException` lançada em um endpoint é uma exceção como outra qualquer: o ASP.NET Core
responde 500, e o status e a mensagem que a exceção carrega se perdem. O registro acrescenta o
`AddProblemDetails` do ASP.NET Core e um `IExceptionHandler` que reconhece a família `TooarkException`: o status
vem de `GetStatusCode()` e o corpo de `GetNotifications()`, com as mensagens traduzidas no idioma da requisição
pelo `IStringLocalizer` registrado no container ou, sem registro, pelo localizador do
[`Tooark.Extensions`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Extensions).

`GET /users/1` lançando `new NotFoundException("NotFound.User")`, em `pt-BR`:

```http
HTTP/1.1 404 Not Found
Content-Type: application/problem+json
```

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not Found",
  "status": 404,
  "detail": "Usuário não encontrado",
  "instance": "/users/1",
  "errors": [
    { "code": "T.ERR", "key": "Unknown", "message": "Usuário não encontrado" }
  ],
  "traceId": "0HNPTVUT6D34Q"
}
```

| Membro     | Origem                                                                                          |
| ---------- | ----------------------------------------------------------------------------------------------- |
| `status`   | `TooarkException.GetStatusCode()`                                                               |
| `title`    | A frase padrão do status (`Not Found`, `Bad Request`)                                           |
| `type`     | A seção da RFC 9110 do status, aplicada pelo ASP.NET Core                                       |
| `detail`   | A primeira mensagem de `errors`                                                                 |
| `instance` | O caminho da requisição                                                                         |
| `errors`   | Um item por `NotificationItem` da exceção: `code` e `key` como registrados, `message` traduzida |
| `traceId`  | Acrescentado pelo ASP.NET Core                                                                  |

Uma exceção construída a partir de uma `Notification` traz um item por falha, com o código e a chave de cada
validação; uma construída a partir de uma mensagem traz um único item com os padrões `T.ERR` e `Unknown`. Uma
mensagem que não é chave de tradução, como `"User.NotFound"`, chega como foi escrita.

**Quais exceções.** Toda classe do `Tooark.Exceptions`, no status dela: `BadRequestException` 400,
`UnauthorizedException` 401, `ForbiddenException` 403, `NotFoundException` 404, `ConflictException` 409,
`UnprocessableEntityException` 422, `TooManyRequestsException` 429, `InternalServerErrorException` 500 e as
demais do [pacote](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Exceptions/README.pt-BR.md). Qualquer
outra exceção fica com o ASP.NET Core, que responde o Problem Details 500 padrão do `AddProblemDetails`, sem a
mensagem da exceção: um bug não vaza o próprio texto para o cliente.

**Onde se aplica.** Onde a exceção alcança o middleware `UseExceptionHandler`: handlers de minimal API, actions e
filtros de controllers, e os middlewares depois dele. O middleware precisa estar no pipeline, sem argumentos e
antes dos middlewares que podem lançar. O `AddProblemDetails` é o que permite chamar o `UseExceptionHandler` sem
um caminho de erro:

```csharp
builder.Services.AddTooarkProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();   // sem argumentos: o serviço de Problem Details é o fallback
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
```

**Escrita do corpo.** O corpo é escrito pelo `IProblemDetailsService` do ASP.NET Core, então o
`CustomizeProblemDetails` da aplicação vale para ele e o `type` recebe o padrão do status. Quando o serviço
recusa a escrita — um cliente que enviou um `Accept` sem JSON, por exemplo — o manipulador escreve o corpo por
conta própria, em `application/problem+json`: uma exceção da família Tooark nunca termina em um 500 sem corpo. O
parâmetro `configure` é o `ProblemDetailsOptions` do ASP.NET Core:

```csharp
builder.Services.AddTooarkProblemDetails(options =>
  options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["application"] = "orders-api");
```

**Independente do envelope.** O [`AddTooarkModelStateEnvelope`](#resposta-de-validação) molda a falha de validação dos
controllers com `[ApiController]`, que acontece antes da action, com o `ResponseDto`. Este registro molda as exceções,
que acontecem durante a action, e nenhum dos dois altera o outro. Uma API pode usar os dois, ou escolher Problem Details
para tudo deixando de registrar o envelope: sem ele, a falha de validação também sai na lista `errors` do Tooark (veja
abaixo). Chamar o registro duas vezes não repete o manipulador.

**Log.** A exceção tratada é registrada na categoria `Tooark.AspNetCore.ExceptionHandling.TooarkExceptionHandler`:
`Information` para um status 4xx, com o status e a mensagem, e `Error` para um 5xx, com a exceção e a pilha de
chamadas. No .NET 10 o `UseExceptionHandler` não registra a exceção que um `IExceptionHandler` tratou, então este
é o único registro. Um 404 ou um 409 faz parte da operação normal; para mudar o nível, por faixa ou por status,
configure as `TooarkProblemDetailsOptions`:

```csharp
builder.Services.Configure<TooarkProblemDetailsOptions>(options =>
{
  options.ClientErrorLogLevel = LogLevel.Information;                // 4xx (padrão)
  options.ServerErrorLogLevel = LogLevel.Error;                      // 5xx (padrão)
  options.StatusCodeLogLevels[StatusCodes.Status401Unauthorized] = LogLevel.Warning;
  options.StatusCodeLogLevels[StatusCodes.Status404NotFound] = LogLevel.Debug;
});
```

**Opções.** As `TooarkProblemDetailsOptions` são definidas por código, com
`services.Configure<TooarkProblemDetailsOptions>` antes ou depois do `AddTooarkProblemDetails`, ou, desde a v5.1.0, na
seção `ProblemDetails` da configuração (`TooarkProblemDetailsOptions.Section`), com a sobrecarga que recebe o
`IConfiguration` ([abaixo](#opções-pela-configuração)). São lidas do container da requisição a cada resposta, e os
níveis são conferidos no início da aplicação, de onde quer que venham. Elas acompanham a recarga da configuração, com
a mesma conferência: um valor novo inválido é descartado, com um aviso no log ([abaixo](#opções-pela-configuração)). A
tabela traz o padrão do Tooark e para que serve cada opção; logo abaixo, o efeito na prática.

| Propriedade                 | Tipo                       | Padrão        | Para que serve                                                     |
| --------------------------- | -------------------------- | ------------- | ------------------------------------------------------------------ |
| `ClientErrorLogLevel`       | LogLevel                   | `Information` | Nível do log de uma exceção do Tooark respondida com 4xx           |
| `ServerErrorLogLevel`       | LogLevel                   | `Error`       | Nível do log de uma exceção do Tooark respondida com 5xx           |
| `StatusCodeLogLevels`       | IDictionary<int, LogLevel> | `{}`          | Nível do log por status, que vence o nível da faixa                |
| `ConvertValidationProblems` | bool                       | `true`        | Responde as falhas de validação do ASP.NET Core na lista do Tooark |

- **`ClientErrorLogLevel`**: o log de um 4xx leva o status e a mensagem, sem a exceção. O nível passa pelos filtros
  da seção `Logging`: com `Information` e `"Default": "Warning"` em produção, os 4xx não são escritos, a menos que a
  categoria `Tooark.AspNetCore.ExceptionHandling.TooarkExceptionHandler` seja liberada.
- **`ServerErrorLogLevel`**: o log de um 5xx leva a exceção, com a pilha de chamadas, qualquer que seja o nível.
  Como este é o único registro da exceção, `LogLevel.None` deixa os 5xx sem log nenhum.
- **`StatusCodeLogLevels`**: o dicionário só tem leitura; acrescente as entradas a ele, como no exemplo acima.
  `LogLevel.None` tira o status do log.
- **`ConvertValidationProblems`**: com `true`, as falhas de validação do ASP.NET Core saem na lista `errors` do
  Tooark (veja as falhas de validação, abaixo); com `false`, saem no formato do ASP.NET Core, com `errors` por
  campo. A conversão é registrada pelo `AddTooarkProblemDetails`: com o `TooarkExceptionHandler` registrado sozinho,
  nada é convertido.

Os níveis valem só para as exceções do Tooark respondidas pelo manipulador: os resultados do `TooarkResults` e as
demais exceções não passam por eles. Na 4.x, onde as opções surgiram (v4.10.0), o padrão dos 4xx era `Warning`.

O `GetLogLevel(int statusCode)` devolve o nível que um status resolve, pela mesma regra que o manipulador aplica:
o nível do status quando ele está em `StatusCodeLogLevels`; senão, o `ServerErrorLogLevel` de 500 em diante e o
`ClientErrorLogLevel` nos demais. É público desde a v4.11.0 e serve para conferir a configuração em um teste, sem
capturar o log. Com a configuração acima:

```csharp
// factory: a WebApplicationFactory<Program> do teste
var options = factory.Services.GetRequiredService<IOptions<TooarkProblemDetailsOptions>>().Value;

Assert.Equal(LogLevel.Debug, options.GetLogLevel(StatusCodes.Status404NotFound));          // nível do status
Assert.Equal(LogLevel.Information, options.GetLogLevel(StatusCodes.Status409Conflict));    // nível da faixa 4xx
Assert.Equal(LogLevel.Error, options.GetLogLevel(StatusCodes.Status500InternalServerError));
```

**Falhas de validação no formato do Tooark.** O `ValidationProblemDetails` do ASP.NET Core traz `errors` como um objeto
com as mensagens por campo, e o Problem Details do Tooark traz `errors` como a lista de `code`, `key` e `message`. Para
o cliente receber um único formato, as falhas de validação do ASP.NET Core também saem na lista do Tooark, uma entrada
por mensagem, com o campo em `key`, o código padrão `T.ERR` e a mensagem traduzida: uma chave como
`Field.Required;Email` chega traduzida, e o texto do framework chega como ele o escreve. O `status`, o `type`, o
`traceId` e as extensões do `CustomizeProblemDetails` continuam no corpo, e o `title` passa a ser a frase padrão do
status, como nas exceções. O `CustomizeProblemDetails` roda antes da conversão, sobre o problema do ASP.NET Core: um
`title` ou um `detail` definido nele é substituído.

```json
// Formato do ASP.NET Core
{ "status": 400, "title": "One or more validation errors occurred.", "errors": { "Email": ["The Email field is required."] } }

// Como sai com o AddTooarkProblemDetails
{ "status": 400, "title": "Bad Request", "detail": "The Email field is required.", "errors": [{ "code": "T.ERR", "key": "Email", "message": "The Email field is required." }] }
```

| Origem da falha                                                | Convertida                                                         |
| -------------------------------------------------------------- | ------------------------------------------------------------------ |
| Validação automática do `[ApiController]`                      | Sim                                                                |
| Validação automática do `[ApiController]` com o envelope       | Não: o [envelope](#resposta-de-validação) responde o `ResponseDto` |
| `ValidationProblem()` de um controller                         | Sim                                                                |
| Validação das minimal APIs (`AddValidation`)                   | Sim                                                                |
| `Results.ValidationProblem` e `TypedResults.ValidationProblem` | Sim                                                                |

A conversão vem ligada desde a v5; na 4.x ela surgiu desligada, na v4.10.0. Para manter o formato do ASP.NET
Core, desligue-a:

```csharp
builder.Services.Configure<TooarkProblemDetailsOptions>(options => options.ConvertValidationProblems = false);
```

Para converter à mão, nos dois sentidos, veja a [conversão entre os formatos](#conversão-entre-os-formatos-de-validação).

**OpenAPI.** O `ProblemDetails` já é o tipo de erro que o ASP.NET Core assume para `[ApiController]`, então um
`[ProducesResponseType(StatusCodes.Status404NotFound)]` documenta a resposta; nas minimal APIs,
`.ProducesProblem(StatusCodes.Status404NotFound)` faz o mesmo. A extensão `errors` não é descrita pelo framework. Com a
conversão das falhas de validação, que vem ligada, documente a falha de validação como `ProblemDetails`
(`.ProducesProblem(StatusCodes.Status400BadRequest)`, ou
`[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]` nos controllers), e não com
`.ProducesValidationProblem()`: o esquema do `HttpValidationProblemDetails` descreve `errors` como um objeto por campo.

#### Opções pela configuração

Desde a v5.1.0, o `AddTooarkProblemDetails(IConfiguration, Action<TooarkProblemDetailsOptions>?)` faz o mesmo registro
e lê as `TooarkProblemDetailsOptions` da seção `ProblemDetails`, para que os níveis de log mudem por ambiente pelo
`appsettings.{Environment}.json`:

```json
{
  "ProblemDetails": {
    "ClientErrorLogLevel": "Warning",
    "ServerErrorLogLevel": "Error",
    "StatusCodeLogLevels": { "401": "Warning", "404": "Debug" },
    "ConvertValidationProblems": true
  }
}
```

```csharp
builder.Services.AddTooarkProblemDetails(builder.Configuration);
```

- **Seção opcional**: sem ela, valem os padrões da tabela acima.
- **Conferida no início da aplicação**: a seção é lida no registro com a [configuração
  estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita), e uma chave
  desconhecida, como `ClientErrorLevel`, falha ali, com
  `Options.Configuration.UnknownKey;ProblemDetails;ClientErrorLevel`. Um nome de nível que o binder da configuração
  não reconhece, como `"Warnin"`, também falha no registro, com a `InvalidOperationException` do próprio binder. Os
  níveis são conferidos no início da aplicação (`ValidateOnStart`), com as opções finais, e não quando a primeira
  exceção é respondida: um nível que não é um valor de `LogLevel`, como `"ClientErrorLogLevel": 9`, impede a aplicação
  de subir com `Options.ProblemDetails.LogLevelInvalid;ClientErrorLogLevel;9` (`InternalServerErrorException`).
  `"Tooark": { "StrictConfiguration": false }` desliga só a conferência das chaves desconhecidas.
- **`Validate()`**: a conferência dos níveis, pública para que um teste a rode em opções montadas por código. O
  registro a chama no início da aplicação com as opções finais, de onde quer que venham: a seção, a ação ou um
  `services.Configure` da aplicação, também com a outra sobrecarga, sem a seção.
- **Ordem**: a ação `configure` roda depois da seção, e um `services.Configure<TooarkProblemDetailsOptions>` da
  aplicação continua valendo, na ordem em que foi registrado: o registrado antes do `AddTooarkProblemDetails` perde
  para a seção nas chaves que ela traz, e o registrado depois, como um `PostConfigure`, vale por cima dela.
- **Opções do ASP.NET Core**: as `ProblemDetailsOptions`, como o `CustomizeProblemDetails`, ficam com a outra
  sobrecarga, que pode ser chamada junto com esta: o manipulador e a conversão são registrados uma vez só.
- **Acompanha a recarga**: uma mudança na configuração com a aplicação no ar, como a de um `appsettings.json` editado
  (o host o lê com `reloadOnChange`), chega ao manipulador na resposta seguinte, pelo
  `IOptionsMonitor<TooarkProblemDetailsOptions>`; um `services.Configure<TooarkProblemDetailsOptions>(seção)` da
  aplicação também. O valor novo passa pela mesma leitura estrita e pela mesma conferência dos níveis. Com uma chave
  desconhecida, um nível que não é um valor de `LogLevel` ou um valor que o binder não converte, ele é descartado, o
  valor anterior continua valendo e um aviso (`Warning`) sai no log, na categoria
  `Tooark.AspNetCore.ExceptionHandling.TooarkProblemDetailsOptions`, uma vez para cada falha diferente; a recarga
  nunca derruba a aplicação que está no ar, mas o valor inválido que ficar na configuração impede o próximo início,
  como qualquer valor inválido. É a exceção entre as opções do Tooark, que ficam com o valor conferido no início até a
  aplicação reiniciar. O `IOptions<TooarkProblemDetailsOptions>` fica com o primeiro valor lido, como qualquer
  `IOptions` do .NET.

```csharp
builder.Services.AddTooarkProblemDetails(builder.Configuration, options =>
  options.StatusCodeLogLevels[StatusCodes.Status409Conflict] = LogLevel.Debug);

builder.Services.AddTooarkProblemDetails(options =>
  options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["application"] = "orders-api");
```

### Resultados para minimal APIs

- `TooarkResults.Problem(TooarkException)`: responde uma exceção sem lançá-la, com o corpo que o manipulador
  escreve. Na execução do resultado, as mensagens são traduzidas pelo `IStringLocalizer` da aplicação, quando ela
  registra um, como no manipulador, e senão pelo localizador do Tooark.Extensions, que também traduz o valor lido
  antes da execução (`IValueHttpResult`).
- `TooarkResults.ValidationProblem(Notification, int statusCode = 400)`: responde as notificações de uma entidade
  ou de um objeto de valor, 400 por padrão.
- `TooarkResults.ValidationProblem(IEnumerable<NotificationItem>, int statusCode = 400)`: o mesmo, a partir de uma
  lista de itens.

As minimal APIs não têm ModelState. As entidades do
[`Tooark.Entities`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Entities) e os objetos de valor do
[`Tooark.ValueObjects`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.ValueObjects) validam a si
mesmos e acumulam notificações, e o endpoint devolve o problema quando `IsValid` é falso, com um item em
`errors` por notificação. O resultado preenche o `instance` com o caminho da requisição ao executar, e o status
precisa ser um status de erro, de 400 a 599. Uma notificação válida gera um problema com a lista `errors` vazia:
confira `IsValid` antes de chamá-lo.

Os resultados não dependem do `AddTooarkProblemDetails`: traduzem as mensagens com o localizador do
`Tooark.Extensions` por conta própria, no idioma da requisição.

### Conversão entre os formatos de validação

- `ValidationProblemExtension.ToNotificationItems(IDictionary<string, string[]>)`: converte as mensagens por
  campo do ASP.NET Core em itens de notificação do Tooark, um por mensagem, com o campo como chave e o código
  padrão `T.ERR`.
- `ValidationProblemExtension.ToNotificationItems(HttpValidationProblemDetails)`: o mesmo, a partir do problema de
  validação.
- `ValidationProblemExtension.ToValidationErrors(IEnumerable<NotificationItem>)`: o caminho de volta, com os
  itens agrupados pela chave e as mensagens traduzidas. O código de cada item se perde: o formato do ASP.NET Core
  não tem onde guardá-lo.

A conversão é explícita, e não um operador implícito: um campo com várias mensagens vira vários itens, e o caminho
de volta perde o código, o que uma conversão implícita esconderia. O framework também nunca chamaria um operador
ao escrever a resposta; para isso existe o `ConvertValidationProblems`. Uma mensagem em branco vira
`Field.Invalid;{campo}`, ou `BadRequest` sem campo, como no `GetErrors`.

```csharp
using Tooark.AspNetCore.Extensions;
using Tooark.AspNetCore.Results;

// Do formato do ASP.NET Core para a lista do Tooark
var itens = problema.ToNotificationItems();
return TooarkResults.ValidationProblem(itens);

// Da lista do Tooark para o formato do ASP.NET Core (com a conversão desligada)
return Results.ValidationProblem(pedido.Notifications.ToValidationErrors());
```

Desde a v4.11.0 os itens convertidos também podem ser lançados como exceção. A `NotificationList` do
[`Tooark.Notifications`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Notifications) monta uma
notificação a partir de itens prontos, e toda exceção do Tooark aceita uma notificação e preserva a chave e o
código de cada item. Com o [`AddTooarkProblemDetails`](#problem-details-para-as-exceções), cada item chega à lista
`errors` da resposta:

```csharp
using Tooark.AspNetCore.Extensions;
using Tooark.Exceptions;
using Tooark.Notifications;

// errors: IDictionary<string, string[]>, o formato de validação do ASP.NET Core
throw new BadRequestException(new NotificationList(errors.ToNotificationItems()));
```

### Integração com as validações

As mensagens devolvidas são o que os atributos do
[`Tooark.Attributes`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Attributes) produzem: chaves de
tradução no formato `Chave;Campo`, como `Field.Required;Email`. Elas viram texto pelo `IStringLocalizer` do
[`Tooark.Extensions`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Extensions), que resolve o idioma
pelo fluxo de execução da requisição.

Erros que o próprio model binding gera — um inteiro recebendo texto, por exemplo — vêm com a mensagem do
framework, e não com uma chave. O localizador devolve esse texto inalterado e sinaliza
`ResourceNotFound`, o que permite distinguir os dois casos quando isso importa.

Um campo não anulável ausente pode trazer as duas mensagens: a chave `Field.Required` do atributo e o `[Required]`
que o MVC infere, com o texto do framework. O `AddTooarkValidationAttributes` deixa só a chave: veja
[Atributos do Tooark na validação do MVC](#atributos-do-tooark-na-validação-do-mvc).

### Arquivos enviados

- `FormFileExtension.ToMemoryStream(IFormFile?, long maxBytes = 0)`: copia o conteúdo binário do arquivo para um
  `MemoryStream`, com limite de tamanho.
- `FormFileExtension.ToMemoryStreamAsync(IFormFile?, long maxBytes = 0, CancellationToken cancellationToken = default)`:
  o mesmo, de forma assíncrona.
- `FormFileExtension.GetExtension(IFormFile?)`: devolve a extensão do nome do arquivo, em maiúsculas e sem o ponto.
- `FormFileExtension.IsImage(IFormFile?, long maxBytes = 0)`: verifica se o arquivo é uma imagem válida, pela
  extensão do nome e pelo tamanho.
- `FormFileExtension.IsDocument(IFormFile?, long maxBytes = 0)`: o mesmo, para um documento.
- `FormFileExtension.IsVideo(IFormFile?, long maxBytes = 0)`: o mesmo, para um vídeo.
- `FormFileExtension.IsCustom(IFormFile?, long maxBytes = 0, string[]? permittedExtensions = null)`: o mesmo, para
  as extensões informadas.
- `FormFileExtension.IsImageContent(IFormFile?, long maxBytes = 0)`: confere o nome, o tamanho e o conteúdo: o
  formato real, reconhecido pelos bytes, precisa ser uma imagem, e a extensão do nome, uma das desse formato.
- `FormFileExtension.IsDocumentContent(IFormFile?, long maxBytes = 0)`: o mesmo, para um documento.
- `FormFileExtension.IsVideoContent(IFormFile?, long maxBytes = 0)`: o mesmo, para um vídeo.
- `FormFileExtension.IsCustomContent(IFormFile?, IReadOnlyCollection<EFileFormat> permittedFormats, long maxBytes = 0)`:
  o mesmo, para os formatos informados.

São métodos de extensão de `IFormFile`, no namespace `Tooark.AspNetCore.Files`. Os `*Content` existem desde a
v5.0.0, e os demais, desde a v4.11.0. Aplicam
as regras do `FileConvert` e do `FileValid` do
[`Tooark.Utils`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Utils): o mesmo limite de tamanho, as
mesmas extensões e a mesma exceção. Ficam neste pacote porque o `IFormFile` é um tipo do ASP.NET Core.

```csharp
using Tooark.AspNetCore.Files;
using Tooark.Exceptions;

if (!arquivo.IsImage(maxBytes: 2 * 1024 * 1024))
{
  throw new BadRequestException("Arquivo.ImagemInvalida");
}

await using var conteudo = await arquivo.ToMemoryStreamAsync(2 * 1024 * 1024, cancellationToken);
```

**Conversão.** O `ToMemoryStream` e o `ToMemoryStreamAsync` devolvem `null` para um arquivo nulo ou vazio. Acima de
`maxBytes` lançam uma `PayloadTooLargeException` (HTTP 413), com a mensagem `File.SizeExceeded;{limite}`. Valor não
positivo aplica o `FileConvert.DefaultMaxBytes`, de 5242880 bytes (5MB), e o teto absoluto é `int.MaxValue`. O
tamanho declarado é recusado antes de o arquivo ser aberto, e o limite é conferido de novo durante a leitura, para
valer mesmo quando o tamanho declarado não corresponde ao conteúdo. O `MemoryStream` devolvido já vem posicionado
no início.

**Extensão.** O `GetExtension` lê o nome do arquivo, que é informado por quem o envia. Só passam letras e dígitos
ASCII, com no máximo dez caracteres; qualquer outra coisa, e um arquivo nulo, resultam em `null`.

**Validação.** O `IsImage`, o `IsDocument`, o `IsVideo` e o `IsCustom` conferem o tamanho e a extensão declarada no
nome do arquivo. O conteúdo não é inspecionado, então não substituem a checagem do tipo real do arquivo quando o
envio não é confiável: para isso, use as versões `*Content`, abaixo. Um arquivo nulo, vazio ou acima de `maxBytes` resulta em `false`, sem exceção, e o valor não
positivo aplica o padrão de 5MB.

| Método       | Extensões aceitas                                                                       |
| ------------ | --------------------------------------------------------------------------------------- |
| `IsImage`    | `.JPG`, `.JPEG`, `.PNG`, `.GIF`, `.BMP` e `.WEBP`                                       |
| `IsDocument` | `.TXT`, `.CSV`, `.LOG`, `.PDF`, `.DOC`, `.DOCX`, `.XLS`, `.XLSX`, `.PPT` e `.PPTX`      |
| `IsVideo`    | `.AVI`, `.MP4`, `.MPG`, `.MPEG` e `.WMV`                                                |
| `IsCustom`   | As de `permittedExtensions`; nulo ou vazio aplica todas as de imagem, documento e vídeo |

As extensões do `IsCustom` são comparadas sem diferenciar maiúsculas de minúsculas e podem ser informadas com ou
sem o ponto inicial: `"pdf"` e `".PDF"` têm o mesmo efeito. O `.SVG` não está na lista de imagens desde a v5,
porque pode carregar script; para aceitá-lo, informe a lista no `IsCustom`, com o `.svg` e as demais extensões.

**Validação pelo conteúdo.** O `IsImageContent`, o `IsDocumentContent` e o `IsVideoContent` aplicam as regras do
nome e do tamanho do `IsImage`, do `IsDocument` e do `IsVideo` e, em seguida, leem o início do conteúdo para
reconhecer o formato real pela assinatura. O formato precisa ser da categoria (imagem: JPEG, PNG, GIF, BMP, WebP;
documento: PDF, ZIP, Compound File, texto puro; vídeo: AVI, MP4, MPEG, ASF), e a extensão do nome, uma das desse
formato: um PNG chamado `foto.jpg`, um SVG chamado `foto.png` e um HTML chamado `notas.txt` são recusados. São as
versões com `Stream` do `FileValid` sobre o conteúdo enviado, que é aberto e fechado em seguida. A assinatura
confirma o contêiner, e não o documento: qualquer ZIP chamado `planilha.xlsx` passa.

O `IsCustomContent` recebe os formatos (`EFileFormat`, em `Tooark.Utils.Enums`), e não extensões, e não tem lista de
extensões da categoria: confere o tamanho, se o formato real está na lista e se a extensão do nome é uma das desse
formato. Com `[EFileFormat.Heic, EFileFormat.Avif]`, uma foto do iPhone chamada `IMG_0001.HEIC` passa, e um JPEG com
o mesmo nome não. Uma lista vazia recusa todo arquivo, o `EFileFormat.Unknown` na lista não tem efeito, e uma lista
nula lança `ArgumentNullException`.

```csharp
using Tooark.AspNetCore.Files;
using Tooark.Exceptions;
using Tooark.Utils.Enums;

if (!arquivo.IsImageContent(maxBytes: 2 * 1024 * 1024))
{
  throw new BadRequestException("Arquivo.ImagemInvalida");
}

var aceito = arquivo.IsCustomContent([EFileFormat.Heic, EFileFormat.Avif, EFileFormat.Jpeg]);
```

**Migração do `Tooark.Utils`.** Os métodos do `Tooark.Utils` que recebiam um `IFormFile` foram removidos na v5,
junto com a dependência dele no pacote `Microsoft.AspNetCore.Http` 2.x; estavam obsoletos desde a v4.11.0. Cada um
tem uma extensão aqui, com as mesmas regras:

| Removido (`Tooark.Utils`)                  | Extensão (`Tooark.AspNetCore.Files`) |
| ------------------------------------------ | ------------------------------------ |
| `FileConvert.ToMemoryStream(arquivo)`      | `arquivo.ToMemoryStream()`           |
| `FileConvert.ToMemoryStreamAsync(arquivo)` | `arquivo.ToMemoryStreamAsync()`      |
| `FileConvert.Extension(arquivo)`           | `arquivo.GetExtension()`             |
| `FileValid.IsImage(arquivo)`               | `arquivo.IsImage()`                  |
| `FileValid.IsDocument(arquivo)`            | `arquivo.IsDocument()`               |
| `FileValid.IsVideo(arquivo)`               | `arquivo.IsVideo()`                  |
| `FileValid.IsCustom(arquivo)`              | `arquivo.IsCustom()`                 |

Os parâmetros opcionais continuam na mesma ordem. Nos métodos de validação, o tamanho máximo se chamava `fileSize`
e passa a se chamar `maxBytes`: quem o informa pelo nome precisa trocá-lo. Para um arquivo que não chega como
`IFormFile`, o `Tooark.Utils` tem as versões por `Stream` e por nome de arquivo.

### Resolução do tenant

O `AddTooarkTenant` e o `UseTooarkTenant` resolvem o tenant de cada requisição a partir do usuário autenticado, uma
vez, e o guardam num `TenantContext` com escopo, que é o `ITenantProvider` (do `Tooark.Entities`) da requisição. O
contexto do [`Tooark.Entities.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.pt-BR.md#-isolamento-por-tenant) o lê para filtrar as consultas e
para preencher e conferir o tenant das gravações.

```csharp
using Tooark.AspNetCore.Injections;
using Tooark.AspNetCore.Middlewares;

builder.Services.AddTooarkTenant();

var app = builder.Build();

app.UseAuthentication();
app.UseTooarkTenant();   // depois da autenticação, antes da autorização e dos endpoints
app.UseAuthorization();
```

Como uma requisição recebe o tenant:

1. A requisição sem identidade autenticada fica sem tenant, e o resolvedor nem é chamado.
2. O middleware lê a claim indicada em `TooarkTenantOptions.ClaimType` (padrão `tid`, o tenant do Microsoft Entra ID)
   nas identidades autenticadas. Sem a claim, ou com valores diferentes dela, não há tenant.
3. O valor — o identificador externo do tenant, como texto — vai para o `ITenantResolver`, que devolve o `Guid` interno
   do tenant, ou `null`. O `GuidTenantResolver` padrão aceita o valor quando ele é um GUID, com ou sem hífens, chaves ou
   parênteses (`Guid.TryParse`); qualquer outro valor, e o `Guid.Empty`, deixam a requisição sem tenant.
4. O resultado vai para o `TenantContext` do escopo da requisição. O resolvedor roda uma vez por requisição, quantas
   vezes o tenant for lido.

Sem tenant, as consultas às entidades com tenant não devolvem nada e a inclusão de uma entidade com tenant falha
(falha fechada). O middleware não responde 401 nem 403: se uma rota exige tenant é decisão da autorização da
aplicação.

| Opção       | Tipo   | Padrão | Para que serve                                                                  |
| ----------- | ------ | ------ | ------------------------------------------------------------------------------- |
| `ClaimType` | string | `tid`  | Claim com o identificador externo do tenant (`tid` no Entra, `org_id` no Auth0) |

As opções só são definidas por código, pela `Action<TooarkTenantOptions>` do `AddTooarkTenant` ou por um
`services.Configure<TooarkTenantOptions>` à parte: a claim depende do provedor de identidade que a aplicação integra
no código, e não do ambiente, por isso não há seção de configuração. As opções finais são conferidas no início da
aplicação (`ValidateOnStart`): um `ClaimType` vazio ou só com espaços, na ação ou num `Configure` à parte, impede a
aplicação de subir com uma `InternalServerErrorException` de chave `Options.Tenant.ClaimTypeRequired`.

> **Mapeamento das claims.** Com o `MapInboundClaims` ligado no `AddJwtBearer` ou no `AddOpenIdConnect` do ASP.NET
> Core, o handler troca `tid` por `http://schemas.microsoft.com/identity/claims/tenantid`. Informe esse nome em
> `ClaimType`, ou desligue o mapeamento. O `AddTooarkJwtBearer` e os provedores do `Tooark.Securities.OpenId` já o
> deixam desligado.

#### Mapeando um identificador externo

Quando o identificador do provedor de identidade não é o identificador interno do tenant — uma organização
`org_abc123` do Auth0, ou um `tid` do Entra que a aplicação guarda ao lado do identificador próprio do tenant —
implemente o `ITenantResolver` e registre-o com `AddTooarkTenant<TResolver>`:

```csharp
using Microsoft.EntityFrameworkCore;
using Tooark.AspNetCore.Tenancy;

public sealed class OrganizacaoTenantResolver(AppDbContext context) : ITenantResolver
{
  public async ValueTask<Guid?> ResolveAsync(string externalTenantId, CancellationToken cancellationToken = default) =>
    await context.Tenants
      .Where(tenant => tenant.OrganizacaoId == externalTenantId)   // "org_abc123"
      .Select(tenant => (Guid?)tenant.Id)
      .SingleOrDefaultAsync(cancellationToken);
}
```

```csharp
builder.Services.AddTooarkTenant<OrganizacaoTenantResolver>(options => options.ClaimType = "org_id");
```

O resolvedor tem escopo e pode depender do `DbContext` da aplicação: a tabela de tenants não implementa
`ITenantEntity`, então não é filtrada. Mantenha um cache dentro do resolvedor quando a consulta tem custo: com o
[`Tooark.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#resolvedor-do-tenant-com-cache), no escopo `Shared`, porque o
resolvedor roda antes de a requisição ter tenant. Ele só devolve o identificador: a configuração de cada tenant continua
na aplicação.

#### Registro

| Chamada                                 | O que registra                                                                                                                           |
| --------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------- |
| `AddTooarkTenant(configure)`            | As opções, o `TenantContext` (com escopo), o `ITenantProvider` como essa mesma instância e o `GuidTenantResolver` como `ITenantResolver` |
| `AddTooarkTenant<TResolver>(configure)` | O mesmo, com o `TResolver` (com escopo) como `ITenantResolver`                                                                           |
| `UseTooarkTenant()`                     | O middleware. Sem o `AddTooarkTenant`, falha no startup com `Tenant.ResolutionNotRegistered`                                             |

Os serviços só entram quando a aplicação ainda não registrou os dela: um `ITenantProvider` registrado antes prevalece,
e o tenant resolvido fica só no `TenantContext`.

#### Fora de uma requisição

Um serviço hospedado não tem requisição e, portanto, não tem tenant. Para trabalhar para um tenant, ele cria um escopo e
informa o tenant antes de usar o contexto:

```csharp
await using var scope = scopeFactory.CreateAsyncScope();

scope.ServiceProvider.GetRequiredService<TenantContext>().SetTenantId(tenantId);
```

O `TenantContext` tem escopo, então um `DbContext` em pool não o recebe no construtor: uma fábrica com escopo informa o
tenant ao contexto a cada empréstimo, como mostra o README do
[`Tooark.Entities.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.pt-BR.md#-tempos-de-vida-e-adddbcontextpool).

### Filtros e middlewares

O primeiro middleware é o da [resolução do tenant](#resolução-do-tenant), na pasta `Middlewares/`: o tenant precisa
ser resolvido antes do endpoint, e de forma assíncrona, o que só um middleware faz. A resposta de validação não é um
filtro: o ASP.NET Core já chama uma factory no ponto em que decide o corpo de uma falha de validação, e trocar essa
factory bastou. O tratamento de exceções também não é um middleware: o ASP.NET Core tem o contrato
`IExceptionHandler`, que o middleware `UseExceptionHandler` já chama, e implementá-lo bastou. Os próximos filtros e
middlewares entram neste pacote, nas pastas `Filters/` e `Middlewares/`.
A família só divide pacote quando o **perfil de dependência** difere — foi o que motivou separar o
`Tooark.Mediator.EntityFrameworkCore`, que puxa o Entity Framework Core, do `Tooark.Mediator`, que não o usa.
Filtros, middlewares e as extensões daqui compartilham exatamente o mesmo perfil, então dividi-los em pacotes
separados não reduziria nada.

### Namespaces

As extensões de ModelState e de validação ficam em `Tooark.AspNetCore.Extensions`, as de `IFormFile` em
`Tooark.AspNetCore.Files`, os registros em `Tooark.AspNetCore.Injections`, o manipulador de exceções e as opções
dele em `Tooark.AspNetCore.ExceptionHandling`, os resultados de minimal API em `Tooark.AspNetCore.Results`, os tipos
do tenant (`TooarkTenantOptions`, `ITenantResolver`, `GuidTenantResolver`, `TenantContext`) em
`Tooark.AspNetCore.Tenancy` e o `UseTooarkTenant` em `Tooark.AspNetCore.Middlewares`.

---

## 📝 Exemplos de Uso

### Exemplo de resposta padrão para as falhas de validação

```csharp
using Tooark.AspNetCore.Injections;

builder.Services.AddControllers();
builder.Services.AddTooarkModelStateEnvelope();
```

O DTO validado pelos atributos do `Tooark.Attributes`:

```csharp
using Tooark.Attributes;

public sealed class CriarPessoaDto
{
  [EmailValidation]
  public string Email { get; set; } = null!;

  [DocumentValidation("CPF")]
  public string Cpf { get; set; } = null!;
}
```

```csharp
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("pessoas")]
public sealed class PessoaController : ControllerBase
{
  [HttpPost]
  public IActionResult Criar([FromBody] CriarPessoaDto dto)
  {
    // Só chega aqui com o ModelState válido: o [ApiController] responde 400 antes de a action rodar
    return Ok();
  }
}
```

`POST /pessoas` com `{"email": "x", "cpf": "123"}`, em `pt-BR`:

```json
{
  "data": null,
  "errors": ["O campo Document é inválido", "O campo E-mail é inválido"],
  "pagination": null,
  "metadata": []
}
```

Uma falha do model binding — texto em um campo numérico, um corpo vazio — chega no mesmo corpo, com a mensagem
do framework em `errors`.

Só com o envelope registrado, um campo ausente traz duas mensagens: sem o `email` no corpo, `errors` recebe
`"O campo E-mail é obrigatório"` e também `"The Email field is required."`, o `[Required]` que o MVC infere. O
[exemplo seguinte](#exemplo-de-campo-ausente-sem-a-mensagem-do-framework) acrescenta o
`AddTooarkValidationAttributes`, que deixa só a primeira.

O nome que aparece na mensagem é o do atributo, não o da propriedade: por isso o campo `Cpf` produz
`Field.Invalid;Document`, que é o padrão do `DocumentValidationAttribute`. Para alinhar os dois, informe o
`propertyName`:

```csharp
[DocumentValidation("CPF", propertyName: "Cpf")]
public string Cpf { get; set; } = null!;
```

### Exemplo de campo ausente sem a mensagem do framework

```csharp
using Tooark.AspNetCore.Injections;

builder.Services.AddControllers();
builder.Services.AddTooarkModelStateEnvelope();
builder.Services.AddTooarkValidationAttributes();
```

Um record posicional, com o atributo no parâmetro do construtor:

```csharp
using Tooark.Attributes;

public sealed record CriarContatoDto([EmailValidation] string Email, string Nome);
```

`POST /contatos` com `{"nome": "Ana"}`, em `pt-BR`:

```json
{
  "data": null,
  "errors": ["O campo E-mail é obrigatório"],
  "pagination": null,
  "metadata": []
}
```

Sem o `AddTooarkValidationAttributes`, `errors` traria também `"The Email field is required."`.
Com `{"email": "ana@teste.com"}`, o `Nome` ausente responde `"The Nome field is required."`: o campo não tem
atributo do Tooark, e a inferência do MVC continua valendo para ele.

### Exemplo de leitura dos erros do ModelState na action

Sem `[ApiController]`, o ASP.NET Core não confere o ModelState antes da action, e é a action que confere. Em um
controller com o atributo, esta checagem nunca roda: o framework responde 400 antes.

```csharp
using Microsoft.AspNetCore.Mvc;
using Tooark.AspNetCore.Extensions;

[Route("pessoas")]
public sealed class PessoaController : ControllerBase
{
  [HttpPost]
  public IActionResult Criar([FromBody] CriarPessoaDto dto)
  {
    if (!ModelState.IsValid)
    {
      // ["Field.Invalid;Document", "Field.Invalid;Email"]
      var erros = ModelState.GetErrors();

      return BadRequest(erros);
    }

    return Ok();
  }
}
```

### Exemplo com as mensagens traduzidas

As chaves viram texto pelo `IStringLocalizer`, que vem do
[`Tooark.Extensions`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Extensions) e é registrado por lá:

```csharp
using Tooark.Extensions.Injections;

builder.Services.AddTooarkExtensions();
```

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Tooark.AspNetCore.Extensions;

[Route("pessoas")]
public sealed class PessoaController(IStringLocalizer localizer) : ControllerBase
{
  [HttpPost]
  public IActionResult Criar([FromBody] CriarPessoaDto dto)
  {
    if (!ModelState.IsValid)
    {
      // ["O campo Document é inválido", "O campo E-mail é inválido"]
      var erros = ModelState.GetErrors().Select(erro => localizer[erro].Value);

      return BadRequest(erros);
    }

    return Ok();
  }
}
```

### Exemplo de filtro para controllers sem `[ApiController]`

A mesma checagem em todo endpoint pede um filtro. O pacote não traz um, porque nos controllers com
`[ApiController]` a resposta de validação já faz esse papel. Para os controllers sem o atributo ele cabe em poucas
linhas e, com o `ResponseDto`, responde com o mesmo corpo:

```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Tooark.AspNetCore.Extensions;
using Tooark.Dtos;

public sealed class ValidacaoFilter : IActionFilter
{
  public void OnActionExecuting(ActionExecutingContext context)
  {
    if (!context.ModelState.IsValid)
    {
      context.Result = new BadRequestObjectResult(new ResponseDto<object>(context.ModelState.GetErrors()));
    }
  }

  public void OnActionExecuted(ActionExecutedContext context) { }
}
```

```csharp
builder.Services.AddControllers(options => options.Filters.Add<ValidacaoFilter>());
```

### Exemplo de Problem Details para as exceções do Tooark

```csharp
using Tooark.AspNetCore.Injections;
using Tooark.Exceptions;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddTooarkProblemDetails();

var app = builder.Build();
app.UseExceptionHandler();

app.MapGet("/usuarios/{id:guid}", async (Guid id, IUsuarioRepository usuarios) =>
  await usuarios.BuscarAsync(id) ?? throw new NotFoundException("NotFound.User"));

app.Run();
```

`GET /usuarios/3fa85f64-5717-4562-b3fc-2c963f66afa6`, em `pt-BR`, para um usuário que não existe:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not Found",
  "status": 404,
  "detail": "Usuário não encontrado",
  "instance": "/usuarios/3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "errors": [
    { "code": "T.ERR", "key": "Unknown", "message": "Usuário não encontrado" }
  ],
  "traceId": "0HNPTVUT6D34Q"
}
```

`NotFound.User` é uma chave dos recursos do `Tooark.Extensions`, então chega traduzida. Uma mensagem que não é
chave, como `"User.NotFound"`, chega como foi escrita.

Uma exceção construída a partir de uma notificação traz um item por falha, com o código e a chave de cada
validação:

```csharp
using Tooark.Exceptions;
using Tooark.ValueObjects;

app.MapPut("/usuarios/{id:guid}/email", (Guid id, AlterarEmailRequest request) =>
{
  var email = new Email(request.Email);

  if (!email.IsValid)
  {
    // 400 com errors: [{ "code": "T.VLD.RGX1", "key": "Email", "message": "O campo E-mail é inválido" }]
    throw new BadRequestException(email);
  }

  // ...
  return Results.NoContent();
});
```

### Exemplo de validação de uma entidade em uma minimal API

Sem exceção, devolvendo as notificações da entidade:

```csharp
using Tooark.AspNetCore.Results;

app.MapPost("/usuarios", (CriarUsuarioRequest request) =>
{
  var usuario = new Usuario(request.Nome, request.Email);

  return usuario.IsValid
    ? Results.Created($"/usuarios/{usuario.Id}", usuario)
    : TooarkResults.ValidationProblem(usuario);
});
```

`POST /usuarios` com um e-mail inválido, em `pt-BR`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Bad Request",
  "status": 400,
  "detail": "O campo E-mail é inválido",
  "instance": "/usuarios",
  "errors": [
    {
      "code": "T.VLD.RGX1",
      "key": "Email",
      "message": "O campo E-mail é inválido"
    }
  ],
  "traceId": "0HNPTVUT6D34Q"
}
```

Para um 422 no lugar do 400, informe o status: `TooarkResults.ValidationProblem(usuario, StatusCodes.Status422UnprocessableEntity)`.
Para responder uma exceção sem lançá-la — um resultado que quem chama já tem em mãos — use
`TooarkResults.Problem(new ConflictException("Record.Exists"))`.

### Exemplo de Problem Details em um controller

```csharp
using Microsoft.AspNetCore.Mvc;
using Tooark.Exceptions;

[ApiController]
[Route("usuarios")]
public sealed class UsuariosController(IUsuarioRepository usuarios) : ControllerBase
{
  [HttpGet("{id:guid}")]
  [ProducesResponseType(StatusCodes.Status200OK)]
  [ProducesResponseType(StatusCodes.Status404NotFound)]
  public async Task<IActionResult> Buscar(Guid id)
  {
    var usuario = await usuarios.BuscarAsync(id) ?? throw new NotFoundException("NotFound.User");

    return Ok(usuario);
  }
}
```

O mesmo `AddTooarkProblemDetails` e `UseExceptionHandler` atendem o controller: a exceção sai da action, atravessa
os filtros do MVC e chega ao middleware. O [envelope](#resposta-de-validação), quando registrado, continua
respondendo a validação do `[ApiController]`, que acontece antes da action.

### Exemplo de envio de arquivo em um controller

```csharp
using Microsoft.AspNetCore.Mvc;
using Tooark.AspNetCore.Files;
using Tooark.Exceptions;

[ApiController]
[Route("usuarios")]
public sealed class FotosController(IFotoRepository fotos) : ControllerBase
{
  private const long TamanhoMaximo = 2 * 1024 * 1024; // 2MB

  [HttpPut("{id:guid}/foto")]
  public async Task<IActionResult> Enviar(Guid id, IFormFile arquivo, CancellationToken cancellationToken)
  {
    // Extensão de imagem e até 2MB; o conteúdo não é inspecionado
    if (!arquivo.IsImage(TamanhoMaximo))
    {
      throw new BadRequestException("Arquivo.ImagemInvalida");
    }

    // Depois do IsImage o arquivo tem conteúdo e extensão, então nenhum dos dois é nulo
    await using var conteudo = await arquivo.ToMemoryStreamAsync(TamanhoMaximo, cancellationToken);
    var extensao = arquivo.GetExtension(); // PNG, por exemplo

    await fotos.SalvarAsync(id, conteudo!, extensao!, cancellationToken);

    return NoContent();
  }
}
```

O `IsImage` devolve `false` para um arquivo acima do limite, e a action lança a `BadRequestException`. O
`ToMemoryStreamAsync` confere o mesmo limite durante a leitura e, se o conteúdo real passar dele, lança a
`PayloadTooLargeException`. Com o [`AddTooarkProblemDetails`](#problem-details-para-as-exceções), as duas exceções
saem como Problem Details, no status de cada uma: 400 e 413.

### Exemplo de tenant por requisição com o Entity Framework Core

A entidade implementa o `ITenantEntity` e o contexto implementa o `ITenantDbContext`, como no
[exemplo completo](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.pt-BR.md#exemplo-completo) do `Tooark.Entities.EntityFrameworkCore`. A API resolve o tenant pela
claim `tid` do Microsoft Entra ID:

```csharp
using Microsoft.EntityFrameworkCore;
using Tooark.AspNetCore.Injections;
using Tooark.AspNetCore.Middlewares;
using Tooark.Entities.EntityFrameworkCore.Extensions;
using Tooark.Entities.EntityFrameworkCore.Injections;

builder.Services.AddHttpContextAccessor();
builder.Services.AddTooarkTenant();
builder.Services.AddTooarkEntityFrameworkCore<HttpContextCurrentUser>();
builder.Services.AddDbContext<AppDbContext>((sp, options) => options
  .UseNpgsql(connectionString)
  .AddTooarkInterceptors(sp));

var app = builder.Build();

app.UseAuthentication();
app.UseTooarkTenant();
app.UseAuthorization();

// O endpoint não lida com o tenant: a consulta vê só o tenant corrente, e o projeto novo o recebe
app.MapGet("/projetos", (AppDbContext db, CancellationToken ct) => db.Projetos.ToListAsync(ct)).RequireAuthorization();
app.MapPost("/projetos", async (CriarProjeto request, AppDbContext db, CancellationToken ct) =>
{
  db.Projetos.Add(new Projeto(request.Nome));
  await db.SaveChangesAsync(ct);

  return Results.NoContent();
}).RequireAuthorization();
```

Com as organizações do Auth0, só o registro muda:

```csharp
builder.Services.AddTooarkTenant<OrganizacaoTenantResolver>(options => options.ClaimType = "org_id");
```

---

## 📋 Dependências

| Pacote                                                                                                          | Versão | Descrição                                                                                                               |
| --------------------------------------------------------------------------------------------------------------- | ------ | ----------------------------------------------------------------------------------------------------------------------- |
| [`Tooark.Attributes`](https://www.nuget.org/packages/Tooark.Attributes)                                         | 5.x    | Os atributos reconhecidos pelo `AddTooarkValidationAttributes`                                                          |
| [`Tooark.Dtos`](https://www.nuget.org/packages/Tooark.Dtos)                                                     | 5.x    | `ResponseDto`, o corpo da resposta de validação                                                                         |
| [`Tooark.Entities`](https://www.nuget.org/packages/Tooark.Entities)                                             | 5.x    | `ITenantProvider`, implementado pelo `TenantContext`                                                                    |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                         | 5.x    | As exceções respondidas com Problem Details, e os itens de notificação delas                                            |
| [`Tooark.Extensions`](https://www.nuget.org/packages/Tooark.Extensions)                                         | 5.x    | Localização das mensagens de erro                                                                                       |
| [`Microsoft.AspNetCore.App`](https://www.nuget.org/packages/Microsoft.AspNetCore.App) (framework compartilhado) | 10.x   | `ModelStateDictionary`, `ApiBehaviorOptions`, `MvcOptions`, `IExceptionHandler`, `IProblemDetailsService` e `IFormFile` |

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

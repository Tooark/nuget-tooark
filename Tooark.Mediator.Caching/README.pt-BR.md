# Tooark.Mediator.Caching

Biblioteca que guarda em cache as consultas do `Tooark.Mediator` e remove as chaves e tags declaradas pelos comandos depois do commit mais externo.

A consulta declara a chave do cache; o comando declara as chaves e as tags que altera. O pacote põe dois behaviors no
pipeline do [`Tooark.Mediator`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator/README.pt-BR.md), sobre o cache do
[`Tooark.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md): os handlers não tocam no cache, e a remoção
acontece uma vez, depois do commit da unidade de trabalho do
[`Tooark.Mediator.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.EntityFrameworkCore/README.pt-BR.md) — nunca antes, e
nunca num rollback.

📖 **Documentação:** [Tooark.Mediator.Caching no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.mediator.caching.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.Caching/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Consultas em Cache](#-consultas-em-cache)
- [Invalidação Depois do Commit](#-invalidação-depois-do-commit)
- [Semântica](#-semântica)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Dependências](#-dependências)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📖 Visão Geral

| Peça                           | O que faz                                                                     |
| ------------------------------ | ----------------------------------------------------------------------------- |
| `ICachedQuery<T>`              | Uma consulta cuja resposta fica no cache, pela chave que ela declara          |
| `ICacheInvalidatingCommand<T>` | Um comando que remove chaves e tags do cache depois de concluído e confirmado |
| `ICacheInvalidatingCommand`    | O mesmo, sem resposta (`Unit`)                                                |
| `AddTooarkMediatorCaching`     | Acrescenta os dois behaviors ao pipeline, na posição em que é chamado         |

- **Consultas:** a primeira execução chama o handler e guarda a resposta; as seguintes a devolvem sem o handler, até
  o tempo acabar ou um comando remover a chave. Chamadas simultâneas pela mesma chave rodam o handler uma vez.
- **"Não existe":** uma resposta `null` fica guardada como "não existe", pelo tempo curto do cache negativo.
- **Comandos:** as chaves e as tags são removidas uma vez, depois do commit do comando mais externo. Comandos
  aninhados somam as próprias; quando o comando mais externo falha, nada é removido.
- **Consultas dentro de um comando** não usam o cache: podem enxergar alterações do comando ainda não confirmadas.

O pacote **não** faz parte do agregador `Tooark`, como o `Tooark.Caching`, de que depende. Instale-o à parte.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Mediator.Caching
```

---

## ⚙️ Configuração

```csharp
using Tooark.Caching.Injections;
using Tooark.Mediator.Caching.Injections;
using Tooark.Mediator.EntityFrameworkCore.Injections;
using Tooark.Mediator.Injections;

builder.Services.AddTooarkCache(builder.Configuration);              // "Cache": { "DefaultDurationSeconds": 300 }

builder.Services.AddTooarkMediator(typeof(Program).Assembly);
builder.Services.AddTooarkMediatorBehavior(typeof(ValidationBehavior<,>));
builder.Services.AddTooarkMediatorCaching();                         // depois da validação, antes da unidade de trabalho
builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>();
```

> **Ordem de registro.** Os behaviors executam na ordem de registro, do mais externo para o mais interno:
>
> 1. **Validação e autorização primeiro.** Um acerto do cache devolve a resposta sem chamar as etapas seguintes: um
>    behavior registrado depois do cache não roda num acerto.
> 2. **O cache antes da unidade de trabalho.** A invalidação precisa envolver a unidade de trabalho para rodar depois
>    do commit. Chamado depois do `AddTooarkMediatorUnitOfWork`, o `AddTooarkMediatorCaching` lança
>    `Mediator.Caching.RegisteredAfterUnitOfWork` no registro.

| Registro                     | O que registra                                                                                     |
| ---------------------------- | -------------------------------------------------------------------------------------------------- |
| `AddTooarkMediatorCaching()` | O behavior do cache (consultas), o da invalidação (comandos) e o controle dos comandos, com escopo |

Exige o `AddTooarkCache` antes (senão, `Cache.NotRegistered;AddTooarkMediatorCaching`). As opções do cache — tempo
padrão, cache negativo, fail-safe, isolamento por tenant, nível distribuído — vêm do
[`Tooark.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#️-configuração) e, com um servidor, do
[`Tooark.Caching.Distributed`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching.Distributed/README.pt-BR.md). Chamar de novo não empilha outro
behavior.

---

## 💾 Consultas em Cache

```csharp
using Microsoft.EntityFrameworkCore;
using Tooark.Caching;
using Tooark.Mediator.Caching;
using Tooark.Mediator.Handlers;

public sealed record GetProduct(Guid Id) : ICachedQuery<ProductDto?>
{
  public string CacheKey => $"product:{Id}";

  public CacheEntryOptions? CacheOptions => Options;

  private static readonly CacheEntryOptions Options = new() { Duration = TimeSpan.FromMinutes(10), Tags = ["products"] };
}

public sealed class GetProductHandler(AppDbContext context) : IQueryHandler<GetProduct, ProductDto?>
{
  public Task<ProductDto?> HandleAsync(GetProduct request, CancellationToken cancellationToken = default) =>
    context.Products
      .Where(product => product.Id == request.Id)
      .Select(product => new ProductDto(product.Id, product.Name))
      .SingleOrDefaultAsync(cancellationToken);
}
```

| Membro         | Padrão                                           | Descrição                                                                                          |
| -------------- | ------------------------------------------------ | -------------------------------------------------------------------------------------------------- |
| `CacheKey`     | (obrigatório)                                    | A chave da resposta, sem o tenant. Ponha nela tudo o que muda a resposta                           |
| `CacheOptions` | as opções do cache, sem a atualização antecipada | Tempo, tempo do cache negativo, tags e escopo da entrada (`CacheEntryOptions` do `Tooark.Caching`) |

- **Chave:** duas consultas com a mesma chave recebem a mesma resposta. Inclua todo parâmetro que a muda
  (`$"products:page:{Page}:{Size}"`). Uma chave em branco falha com `Cache.KeyRequired`.
- **`null` é "não existe":** uma resposta `null` fica guardada pelo tempo do cache negativo
  (`CacheEntryOptions.NegativeDuration` ou `Cache:NegativeDurationSeconds`), e as consultas por um id inexistente deixam
  de chegar ao banco. Um handler que **lança** — `NotFoundException` — não guarda nada, e toda chamada roda o handler.
- **Tenant:** com isolamento por tenant, cada tenant tem a própria resposta; sem tenant corrente, a consulta roda o
  handler e não guarda nada. Dados de nenhum tenant usam `Scope = ECacheScope.Shared`. Veja a
  [regra do tenant](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#-isolamento-por-tenant).
- **Atualização antecipada:** desligada nas consultas, a menos que `CacheOptions` informe `EagerRefresh = true`. A
  renovação em segundo plano roda o handler depois de a requisição terminar, quando o `DbContext` dela já foi
  descartado: ligue só para um handler que não depende do escopo da requisição. O handler dessas consultas roda onde o
  motor do cache o chama, fora do contexto de sincronização de quem chamou.
- **Contexto de sincronização:** numa aplicação com um (Blazor Server, WPF, WinForms, MAUI), o handler começa no
  contexto de quem chamou, também com o nível distribuído do `Tooark.Caching.Distributed`, que lê o Redis antes de
  chamá-lo numa thread do pool; os valores de `AsyncLocal` chegam a ele. Por isso, com o Redis, quem bloqueia a thread
  do contexto esperando o `SendAsync` (`.Result`, `.Wait()`) trava, mesmo com um handler síncrono: o handler espera
  pela thread que está bloqueada. Só com a memória, a chamada trava quando o handler espera algo que volta ao
  contexto. Use `await`. Veja o
  [README do `Tooark.Mediator`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator/README.pt-BR.md).
- **Fail-safe:** vale como no `Tooark.Caching`. Uma `TooarkException` 4xx do handler (menos 408 e 429) é uma resposta:
  chega a quem chamou e descarta a resposta vencida.

---

## 🧹 Invalidação Depois do Commit

```csharp
public sealed record RenameProduct(Guid Id, string Name) : ICacheInvalidatingCommand
{
  public IReadOnlyCollection<string>? InvalidatedCacheKeys => [$"product:{Id}"];

  public IReadOnlyCollection<string>? InvalidatedCacheTags => ["products"];
}

public sealed class RenameProductHandler(AppDbContext context) : ICommandHandler<RenameProduct>
{
  public async Task<Unit> HandleAsync(RenameProduct request, CancellationToken cancellationToken = default)
  {
    var product = await context.Products.SingleAsync(product => product.Id == request.Id, cancellationToken);

    product.Rename(request.Name);

    // Sem SaveChanges e sem cache: a unidade de trabalho persiste, e a invalidação remove depois do commit
    return Unit.Value;
  }
}
```

| Membro                 | Padrão               | Descrição                                                             |
| ---------------------- | -------------------- | --------------------------------------------------------------------- |
| `InvalidatedCacheKeys` | nenhuma              | Chaves a remover, as mesmas `CacheKey` das consultas                  |
| `InvalidatedCacheTags` | nenhuma              | Tags a remover: toda resposta com a tag sai do cache                  |
| `InvalidationScope`    | `ECacheScope.Tenant` | `Tenant`: as entradas do tenant corrente. `Shared`: as compartilhadas |

Como roda:

1. Quando o comando começa, as chaves e as tags são lidas e conferidas. Uma chave ou tag em branco
   (`Cache.KeyRequired`, `Cache.TagRequired`), ou o escopo `Tenant` com isolamento por tenant e sem tenant corrente
   (`Cache.Tenant.NotResolved`), falha **antes do handler**, e não depois do commit.
2. Um comando despachado de dentro de outro soma as chaves dele à lista pendente; uma chave repetida por dois comandos,
   ou por uma nova tentativa da transação, fica uma vez só.
3. Quando o comando mais externo volta sem exceção, a unidade de trabalho já confirmou (ela roda por dentro deste
   behavior), e as chaves e as tags são removidas uma vez — na memória, no nível distribuído e, com o backplane, nas
   demais instâncias.
4. Quando o comando mais externo falha, nada é removido: o rollback não mudou os dados. Um comando aninhado que falha
   e é capturado pelo externo mantém as chaves pendentes: a unidade de trabalho do externo ainda grava o que o aninhado
   alterou.

A remoção não usa cancelamento: o dado foi confirmado, e o cache precisa acompanhá-lo mesmo que quem chamou desista.
Os comandos sem `ICacheInvalidatingCommand` também passam pelo behavior, que precisa saber quando o comando mais externo
termina; eles não removem nada.

---

## 🧠 Semântica

- **A invalidação estreita a janela; o tempo a fecha.** Uma consulta que começou antes do commit pode guardar a
  resposta antiga **depois** da remoção: leu a linha antiga, o comando confirmou e removeu a chave, e só então a
  consulta guardou o que tinha lido. O tempo da entrada limita quanto tempo essa resposta fica: escolha-o como o limite
  do quanto o dado pode ficar desatualizado.
- **Confirmado, mas com falha depois.** A remoção só roda quando o comando mais externo termina sem exceção. Uma falha
  depois de a unidade de trabalho confirmar — num behavior registrado entre o cache e a unidade de trabalho, por
  exemplo — deixa o dado confirmado e a resposta antiga no cache até vencer.
- **Consultas dentro de um comando leem a origem.** Elas enxergam as alterações do comando ainda não confirmadas (uma
  entidade rastreada volta já alterada), que um rollback desfaria, então não leem nem gravam o cache. "Dentro" é pela
  cadeia de chamadas: a consulta que corre ao lado de um comando no mesmo escopo, sem ter sido despachada por ele, usa
  o cache.
- **Comandos simultâneos.** O controle dos comandos segue a cadeia de chamadas. O comando despachado de dentro de
  outro, no mesmo escopo, soma as remoções ao mais externo. Dois comandos que correm lado a lado no mesmo escopo (os
  handlers de uma notificação com `ParallelWhenAll`, por exemplo) removem cada um depois do próprio fim. O comando
  despachado por outro escopo remove depois do próprio fim. A unidade de trabalho do
  `Tooark.Mediator.EntityFrameworkCore` aceita um comando por vez em cada escopo: com ela registrada, o comando
  despachado ao lado de outro no mesmo escopo é recusado com `UnitOfWork.CommandOverlap`.
- **As respostas são compartilhadas.** Na memória, todo chamador recebe a mesma instância: devolva DTOs imutáveis,
  nunca entidades rastreadas. Com o nível distribuído, a resposta precisa ir e voltar pelo `System.Text.Json`.

---

## 📝 Exemplos de Uso

### Consulta e comando com tags

```csharp
public sealed record ListProducts(int Page) : ICachedQuery<IReadOnlyList<ProductDto>>
{
  public string CacheKey => $"products:page:{Page}";

  public CacheEntryOptions? CacheOptions => Options;

  private static readonly CacheEntryOptions Options = new() { Tags = ["products"] };
}

public sealed record CreateProduct(string Name) : ICacheInvalidatingCommand<Guid>
{
  // Todas as páginas da lista: o produto novo muda todas
  public IReadOnlyCollection<string>? InvalidatedCacheTags => ["products"];
}
```

### Dados de referência compartilhados

```csharp
public sealed record ListCountries : ICachedQuery<IReadOnlyList<CountryDto>>
{
  public string CacheKey => "countries";

  public CacheEntryOptions? CacheOptions => Options;

  // Dados de nenhum tenant: uma cópia para todos, também para as requisições anônimas
  private static readonly CacheEntryOptions Options = new() { Duration = TimeSpan.FromHours(12), Scope = ECacheScope.Shared };
}

public sealed record RenameCountry(string Code, string Name) : ICacheInvalidatingCommand
{
  public IReadOnlyCollection<string>? InvalidatedCacheKeys => ["countries"];

  public ECacheScope InvalidationScope => ECacheScope.Shared;
}
```

### Com Valkey ou Redis

Nada muda nas consultas e nos comandos: registre o nível distribuído, e todas as instâncias compartilham as respostas,
e uma remoção chega a todas pelo backplane.

```csharp
builder.Services.AddTooarkCache(builder.Configuration);
builder.Services.AddTooarkCacheDistributed(builder.Configuration);   // "Cache:Distributed"

builder.Services.AddTooarkMediator(typeof(Program).Assembly);
builder.Services.AddTooarkMediatorCaching();
builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>(EUnitOfWorkStrategy.Transaction);
```

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão | Descrição                                      |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------ | ---------------------------------------------- |
| [`Tooark.Caching`](https://www.nuget.org/packages/Tooark.Caching)                                                                               | 5.x    | O cache                                        |
| [`Tooark.Mediator`](https://www.nuget.org/packages/Tooark.Mediator)                                                                             | 5.x    | Pipeline de behaviors e registro               |
| [`Tooark.Mediator.Abstractions`](https://www.nuget.org/packages/Tooark.Mediator.Abstractions)                                                   | 5.x    | Contratos das mensagens (`IQuery`, `ICommand`) |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                         | 5.x    | Erros de configuração e de uso                 |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x   | Registro no container                          |

O `Tooark.Mediator.EntityFrameworkCore` **não** é dependência: a invalidação funciona sem ele (depois de o comando mais
externo terminar) e, com ele, depois do commit dele.

---

## ⚠️ Códigos de Erro e Soluções

| Mensagem                                       | Quando                    | Descrição                                                                       | Solução                                                         |
| ---------------------------------------------- | ------------------------- | ------------------------------------------------------------------------------- | --------------------------------------------------------------- |
| `Cache.NotRegistered;AddTooarkMediatorCaching` | Registro                  | O `AddTooarkCache` não foi chamado antes                                        | Chame o `AddTooarkCache` primeiro                               |
| `Mediator.Caching.RegisteredAfterUnitOfWork`   | Registro                  | O `AddTooarkMediatorUnitOfWork` foi chamado antes do `AddTooarkMediatorCaching` | Chame o `AddTooarkMediatorCaching` antes da unidade de trabalho |
| `Mediator.Null.Service`                        | Registro                  | A coleção de serviços é nula                                                    | Informe a coleção de serviços                                   |
| `Cache.KeyRequired`                            | Consulta ou comando       | `CacheKey` em branco ou chave em branco em `InvalidatedCacheKeys`               | Monte a chave com os parâmetros                                 |
| `Cache.TagRequired`                            | Comando, antes do handler | Tag em branco em `InvalidatedCacheTags`                                         | Tire a tag em branco                                            |
| `Cache.Tenant.NotResolved`                     | Comando, antes do handler | Invalidação no escopo `Tenant` sem tenant corrente                              | Informe o tenant do escopo, ou use o escopo `Shared`            |

As demais mensagens do cache estão no [`Tooark.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#️-códigos-de-erro-e-soluções).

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

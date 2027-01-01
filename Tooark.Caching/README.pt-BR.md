# Tooark.Caching

Biblioteca de cache da aplicação para projetos .NET: get-or-set com proteção contra stampede, fail-safe, cache negativo, tags, filtro de Bloom opcional e isolamento por tenant, atrás de um contrato que esconde o motor.

O motor é o [FusionCache](https://github.com/ZiggyCreatures/FusionCache) (MIT), e nenhum tipo dele aparece na API
pública: a aplicação depende do `ICacheService` e das opções do Tooark, e o motor pode ser trocado sem mudar a
aplicação. Este pacote é o nível de memória, de cada instância; o
[`Tooark.Caching.Distributed`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching.Distributed/README.pt-BR.md) acrescenta um servidor compartilhado pelas
instâncias (Redis, Valkey, Garnet e os serviços gerenciados), e o
[`Tooark.Mediator.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.Caching/README.pt-BR.md) guarda em cache as consultas do mediator.

📖 **Documentação:** [Tooark.Caching no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.caching.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Serviço](#-serviço)
- [Cache Negativo](#-cache-negativo)
- [Fail-safe](#-fail-safe)
- [Isolamento por Tenant](#-isolamento-por-tenant)
- [Filtro de Bloom](#-filtro-de-bloom)
- [Vencimento e Atualização](#-vencimento-e-atualização)
- [Semântica](#-semântica)
- [Observabilidade](#-observabilidade)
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

| Peça                | O que faz                                                                                        |
| ------------------- | ------------------------------------------------------------------------------------------------ |
| `ICacheService`     | Get-or-set, leitura, gravação, remoção e remoção por tag, com o tenant na chave                  |
| `CacheResult<T>`    | Um valor, uma ausência guardada ou nada guardado: o resultado do cache negativo e da leitura     |
| `CacheEntryOptions` | Opções por chamada: tempo, tempo do cache negativo, tags, escopo, atualização antecipada, filtro |
| `ICacheBloomFilter` | O filtro de Bloom da instância, que poupa a origem das chaves que certamente não existem         |
| `AddTooarkCache`    | Registra o cache com as opções da seção `Cache`                                                  |
| `CacheDiagnostics`  | Os nomes dos spans e das métricas, para registrar no OpenTelemetry                               |

O que o cache faz em cada chamada:

- **Proteção contra stampede:** chamadas simultâneas pela mesma chave rodam o factory uma vez; as demais esperam o
  mesmo valor.
- **Fail-safe:** quando a origem falha e ainda há um valor vencido guardado, o valor vencido é devolvido no lugar da
  exceção.
- **Cache negativo:** um "não existe" devolvido pelo factory fica guardado por um tempo curto, próprio.
- **Tags:** as entradas que compartilham uma tag são removidas de uma vez.
- **Variação aleatória:** cada gravação ganha um acréscimo de tempo sorteado, para que as entradas gravadas juntas não
  vençam juntas.
- **Isolamento por tenant:** com um `ITenantProvider` registrado, cada tenant tem as próprias entradas.

O pacote **não** faz parte do agregador `Tooark`: traz um motor de cache de terceiros, de que uma aplicação sem cache
não precisa. Instale-o à parte.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Caching
```

---

## ⚙️ Configuração

### appsettings.json

Só `DefaultDurationSeconds` é obrigatória. Todas as demais chaves têm padrão:

```json
{
  "Cache": {
    "DefaultDurationSeconds": 300,
    "NegativeDurationSeconds": 30,
    "JitterRatio": 0.1,
    "EagerRefresh": false,
    "EagerRefreshThreshold": 0.9,
    "TenantScope": true,
    "FailSafe": {
      "Enabled": true,
      "MaxStaleSeconds": 3600,
      "ThrottleSeconds": 30
    },
    "Bloom": {
      "Enabled": false,
      "ExpectedItems": 1000000,
      "FalsePositiveRate": 0.01
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Caching.Injections;

builder.Services.AddTooarkCache(builder.Configuration);

// Ou por código, sem a seção
builder.Services.AddTooarkCache(options => options.DefaultDurationSeconds = 300);

// Ou a seção com ajustes por cima
builder.Services.AddTooarkCache(builder.Configuration, options => options.FailSafe.MaxStaleSeconds = 600);
```

A seção é lida no registro com a [configuração
estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita): uma chave
desconhecida falha ali. Os valores são conferidos no início da aplicação (`ValidateOnStart`), com as opções finais,
que o motor e o filtro de Bloom recebem: um valor ausente ou fora da faixa impede o host de subir com
`InternalServerErrorException`, e não espera a primeira leitura do cache. Sem host, como numa aplicação de console que
monta o `ServiceProvider` por conta própria, a falha chega no primeiro uso do cache. Para receber a falha logo depois
de montar o container, chame `provider.GetService<IStartupValidator>()?.Validate()`. A subseção `Cache:Distributed` é
do `Tooark.Caching.Distributed`, que a confere com as próprias opções. Só o primeiro registro vale: a segunda chamada
só confere a própria seção, e a `Action` e os valores dela não chegam às opções.

| Registro                                    | O que registra                                                                                              |
| ------------------------------------------- | ----------------------------------------------------------------------------------------------------------- |
| `AddTooarkCache(configuration, configure?)` | As opções da seção `Cache`, o `ICacheService` (com escopo), o motor e o `ICacheBloomFilter` (singletons)    |
| `AddTooarkCache(configure)`                 | O mesmo, sem ler a configuração; o `DefaultDurationSeconds` vem do `configure` ou de um `Configure` à parte |

O `ICacheService` tem escopo porque lê o tenant da requisição. Num singleton ou num serviço em segundo plano, crie um
escopo, como para o `DbContext`.

### De onde vêm as opções

As opções se somam a partir de três lugares e são conferidas juntas no início da aplicação. O valor conferido no
início vale até a aplicação reiniciar: uma recarga da configuração depois do início, como a de um `appsettings.json`
editado com a aplicação no ar, não chega às opções, nem pelo `IOptionsMonitor<T>`, nem aos serviços, não é conferida e
não derruba a aplicação.

**1. A seção** (`appsettings.json`, a variável de ambiente `Cache__DefaultDurationSeconds` ou outra fonte de
configuração):

```csharp
builder.Services.AddTooarkCache(builder.Configuration);
```

**2. A `Action` do registro**, que roda depois da leitura da seção:

```csharp
builder.Services.AddTooarkCache(builder.Configuration, options => options.DefaultDurationSeconds = 300);
```

**3. Um `services.Configure` ou `PostConfigure` à parte**, como o de um módulo da aplicação que decide os tempos:

```csharp
using Tooark.Caching.Options;

builder.Services.AddTooarkCache(builder.Configuration);

builder.Services.PostConfigure<CacheOptions>(options => options.DefaultDurationSeconds = 120);
```

Um `services.Configure` registrado antes do `AddTooarkCache` roda antes da leitura da seção: uma chave que também está
na seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima dela.

### Opções — `Cache`

| Chave                      | Padrão    | Descrição                                                                                                                                                                                                |
| -------------------------- | --------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `DefaultDurationSeconds`   | (nenhum)  | Tempo das entradas sem tempo próprio, de 1 a 31536000 (365 dias). Obrigatória: o tempo certo depende do quanto o dado pode ficar desatualizado                                                           |
| `NegativeDurationSeconds`  | `30`      | Tempo de um "não existe" guardado, de 1 a 86400. Um registro criado logo depois continua sendo respondido como inexistente até o tempo acabar, a menos que a chave seja removida                         |
| `JitterRatio`              | `0.1`     | Acréscimo aleatório de cada gravação, como fração do tempo, de 0 a 0.5. Com 300 s e `0.1`, a entrada dura de 300 a 330 s, na memória e no nível distribuído. `0` desliga                                 |
| `EagerRefresh`             | `false`   | Renova a entrada em segundo plano quando ela é lida depois de `EagerRefreshThreshold` do tempo. O factory roda depois de a chamada ter retornado: veja [Atualização antecipada](#atualização-antecipada) |
| `EagerRefreshThreshold`    | `0.9`     | Fração do tempo a partir da qual a leitura dispara a atualização antecipada, maior que 0 e menor que 1                                                                                                   |
| `TenantScope`              | `true`    | Separa as entradas por tenant quando há um `ITenantProvider` registrado. Desligado, toda entrada é compartilhada por todos os tenants: veja [Isolamento por Tenant](#-isolamento-por-tenant)             |
| `FailSafe:Enabled`         | `true`    | Devolve o valor vencido quando a origem falha. Desligado, a entrada sai do cache quando vence                                                                                                            |
| `FailSafe:MaxStaleSeconds` | `3600`    | Por quanto tempo o valor vencido fica guardado para o fail-safe depois do vencimento, de 1 a 604800. Um tempo maior cobre quedas mais longas e guarda as entradas por mais tempo na memória              |
| `FailSafe:ThrottleSeconds` | `30`      | Por quanto tempo o valor vencido devolvido pelo fail-safe vale antes de a origem ser consultada de novo, de 1 a 3600                                                                                     |
| `Bloom:Enabled`            | `false`   | Liga o filtro de Bloom da instância: veja [Filtro de Bloom](#-filtro-de-bloom)                                                                                                                           |
| `Bloom:ExpectedItems`      | `1000000` | Quantas chaves o filtro comporta na taxa configurada, de 1 a 100000000. Com um milhão de chaves a 1%, o filtro ocupa cerca de 1,2 MB                                                                     |
| `Bloom:FalsePositiveRate`  | `0.01`    | Fração das chaves inexistentes que o filtro deixa passar, de 0.0001 a 0.5. Cada divisão por 10 da taxa acrescenta cerca de 0,6 MB por milhão de chaves                                                   |

---

## 🧰 Serviço

```csharp
using Tooark.Caching;
using Tooark.Caching.Interfaces;

public sealed class ProductQueries(ICacheService cache, AppDbContext context)
{
  private static readonly CacheEntryOptions Catalog = new() { Duration = TimeSpan.FromMinutes(10), Tags = ["products"] };

  public ValueTask<IReadOnlyList<ProductDto>> ListAsync(CancellationToken cancellationToken) =>
    cache.GetOrSetAsync("products:all", async token =>
      (IReadOnlyList<ProductDto>)await context.Products
        .Select(product => new ProductDto(product.Id, product.Name))
        .ToListAsync(token),
      Catalog,
      cancellationToken);
}
```

| Método                                         | O que faz                                                                              |
| ---------------------------------------------- | -------------------------------------------------------------------------------------- |
| `GetOrSetAsync<T>(key, factory, options?)`     | Devolve o valor guardado ou roda o factory uma vez, guarda o resultado e o devolve     |
| `GetOrSetAsync<T>(key, factory → CacheResult)` | O mesmo, com o cache negativo: o factory diz se o valor existe                         |
| `TryGetAsync<T>(key, scope?)`                  | Lê sem consultar a origem: um valor, uma ausência guardada ou `Miss`                   |
| `SetAsync<T>(key, value, options?)`            | Guarda um valor, substituindo o que houver na chave                                    |
| `RemoveAsync(key, scope?)`                     | Remove a entrada, nesta instância, no nível distribuído e, com o backplane, nas demais |
| `RemoveByTagAsync(tag, scope?)`                | Remove todas as entradas com a tag, no escopo                                          |
| `IsScopeAvailable(scope)`                      | Diz se as entradas do escopo podem ser lidas, gravadas e removidas agora               |

A chave é a da aplicação, sem o tenant, que o cache acrescenta. Uma chave em branco falha com `Cache.KeyRequired`.

### Opções da entrada — `CacheEntryOptions`

Tudo é opcional; o que não for informado vem das opções. As opções são imutáveis, então uma instância pode ficar num
campo estático e servir todas as chamadas.

| Propriedade        | Padrão                          | Descrição                                                                                |
| ------------------ | ------------------------------- | ---------------------------------------------------------------------------------------- |
| `Duration`         | `Cache:DefaultDurationSeconds`  | Por quanto tempo o valor vale, maior que zero                                            |
| `NegativeDuration` | `Cache:NegativeDurationSeconds` | Por quanto tempo um "não existe" guardado vale, maior que zero                           |
| `Tags`             | nenhuma                         | Tags para remover a entrada junto com outras, no mesmo escopo                            |
| `Scope`            | `ECacheScope.Tenant`            | `Tenant`: uma cópia por tenant. `Shared`: uma cópia para todos os tenants e sem tenant   |
| `EagerRefresh`     | `Cache:EagerRefresh`            | Liga ou desliga a atualização antecipada só desta entrada                                |
| `UseBloomFilter`   | `false`                         | Consulta o filtro de Bloom antes do factory; no `SetAsync`, acrescenta a chave ao filtro |

---

## 🚫 Cache Negativo

Uma consulta por um id que não existe chega ao banco a cada chamada: nada é guardado, e a próxima chamada pergunta de
novo. O cache negativo guarda a resposta "não existe" por um tempo curto:

```csharp
var result = await cache.GetOrSetAsync($"product:{id}", async token =>
{
  var product = await context.Products
    .Where(product => product.Id == id)
    .Select(product => new ProductDto(product.Id, product.Name))
    .SingleOrDefaultAsync(token);

  return product is null ? CacheResult<ProductDto>.NotFound : CacheResult<ProductDto>.Found(product);
}, cancellationToken: cancellationToken);

if (!result.HasValue)
{
  throw new NotFoundException("NotFound.Record;Product");
}

return result.Value!;
```

- `CacheResult<T>.Found(value)` fica guardado pelo tempo da entrada; `CacheResult<T>.NotFound`, pelo tempo do cache
  negativo (`CacheEntryOptions.NegativeDuration` ou `Cache:NegativeDurationSeconds`).
- O "não existe" precisa ser **devolvido**. Um factory que lança — um handler que lança `NotFoundException` — não guarda
  nada, e a chamada seguinte pergunta de novo à origem.
- Um factory que devolve `CacheResult<T>.Miss` falha com `Cache.Factory.ResultInvalid`.
- O `GetOrSetAsync` comum não devolve "não existe": ler com ele uma chave que guarda uma ausência falha com
  `Cache.TypeMismatch`. Use uma forma por chave.
- Quando o registro é criado, remova a chave (ou deixe o tempo curto do cache negativo acabar), ou o registro novo
  continua sendo respondido como inexistente.

O `TryGetAsync` distingue os três estados: `HasValue`, `IsNotFound` (uma ausência guardada) e `IsMiss` (nada guardado).

---

## 🛟 Fail-safe

Com o fail-safe ligado (o padrão), cada entrada fica guardada por mais `FailSafe:MaxStaleSeconds` depois de vencer, só
para ser devolvida quando a origem falha:

| Com a entrada vencida, o factory...               | Quem chamou recebe                                                                                  |
| ------------------------------------------------- | --------------------------------------------------------------------------------------------------- |
| devolve um valor                                  | O valor novo, guardado pelo tempo da entrada                                                        |
| lança, e o valor vencido ainda está guardado      | O valor vencido, válido por `FailSafe:ThrottleSeconds`: as leituras nesse tempo não rodam o factory |
| lança, e não há valor vencido                     | A exceção, como foi lançada                                                                         |
| lança uma `TooarkException` 4xx (menos 408 e 429) | A exceção, mesmo com um valor vencido; o valor vencido é removido                                   |

Uma `TooarkException` 4xx — `NotFoundException`, `ForbiddenException`, `BadRequestException`, `ConflictException` — é
uma **resposta** da origem, e não uma falha: devolver o valor vencido no lugar dela serviria um registro excluído. O 408
e o 429, como os 5xx (`ServiceUnavailableException`, `GatewayTimeoutException`) e qualquer outra exceção, são falhas e
ligam o fail-safe. Uma ausência guardada também volta pelo fail-safe quando a origem falha.

O fail-safe nunca vale para uma entrada removida: `RemoveAsync` e `RemoveByTagAsync` removem de vez. O `TryGetAsync`
nunca devolve um valor vencido.

---

## 🏢 Isolamento por Tenant

O cache lê o mesmo `ITenantProvider` (do [`Tooark.Entities`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities/README.pt-BR.md)) que o
[isolamento por tenant do `Tooark.Entities.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Entities.EntityFrameworkCore/README.pt-BR.md#-isolamento-por-tenant), resolvido numa API
pelo [`Tooark.AspNetCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.AspNetCore/README.pt-BR.md#resolução-do-tenant). Com um provedor registrado — antes ou
depois do `AddTooarkCache` — e `Cache:TenantScope` ligado, o isolamento está ligado:

| Situação                                      | Entrada no escopo `Tenant` (o padrão)                                       | Entrada no escopo `Shared` |
| --------------------------------------------- | --------------------------------------------------------------------------- | -------------------------- |
| Com tenant corrente                           | Uma cópia por tenant: o tenant entra na chave; as tags também são do tenant | Uma cópia para todos       |
| Sem tenant corrente (`null`, vazio)           | Não é lida nem gravada: o factory roda a cada chamada, e nada é guardado    | Uma cópia para todos       |
| `RemoveAsync` / `RemoveByTagAsync` sem tenant | Falha com `Cache.Tenant.NotResolved`                                        | Remove                     |
| Nenhum `ITenantProvider` registrado           | Compartilhada: não há tenant a separar                                      | Compartilhada              |

**O cache nunca mistura tenants.** Os dados de um tenant nunca chegam a outro, nem a quem está sem tenant. Sem tenant,
uma leitura ou uma gravação só perde o cache (a origem responde, e o filtro do Entity Framework Core não devolve nada);
uma remoção falha, porque ignorá-la deixaria no cache o valor antigo de algum tenant.

- **Dados de nenhum tenant** — tabelas de referência, configuração global — vão no escopo `Shared`:
  `new CacheEntryOptions { Scope = ECacheScope.Shared }`. Um dado de tenant nesse escopo fica visível para todos.
- **O resolvedor do tenant** do `Tooark.AspNetCore` roda antes de a requisição ter tenant: um cache dentro dele precisa
  usar o escopo `Shared`, ou nunca guarda nada. Veja o [exemplo](#resolvedor-do-tenant-com-cache).
- **Código em segundo plano** informa o tenant do próprio escopo antes de usar o cache, como para o `DbContext`
  (`TenantContext.SetTenantId` no `Tooark.AspNetCore`). O tenant é lido a cada chamada, então informá-lo depois de
  resolver o `ICacheService` funciona. Um código que altera dados de vários tenants remove as chaves de cada um com o
  tenant dele informado.
- **`Cache:TenantScope: false`** torna toda entrada compartilhada, também no escopo `Tenant`: a aplicação passa a pôr o
  tenant na chave dos dados de cada tenant.

---

## 🌸 Filtro de Bloom

O filtro responde se uma chave **certamente não existe**, para que consultas por ids que nunca foram criados —
inventados por quem tenta derrubar o banco com requisições que nunca acertam o cache — não cheguem à origem. Fica
desligado por padrão (`Cache:Bloom:Enabled`), vive na memória de cada instância e não usa pacote a mais.

```csharp
// No startup, antes de receber tráfego: todas as chaves que existem
public sealed class ProductKeysLoader(IServiceScopeFactory scopes, ICacheBloomFilter filter) : IHostedService
{
  public async Task StartAsync(CancellationToken cancellationToken)
  {
    await using var scope = scopes.CreateAsyncScope();
    var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    await foreach (var id in context.Products.Select(product => product.Id).AsAsyncEnumerable().WithCancellation(cancellationToken))
    {
      filter.Add($"product:{id}");
    }
  }

  public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

// Em cada consulta
var result = await cache.GetOrSetAsync($"product:{id}", LoadAsync, new CacheEntryOptions { UseBloomFilter = true }, cancellationToken);
```

- **O que ele pula:** com `UseBloomFilter`, a chave que o filtro nega ainda é lida do cache; sem nada guardado, a
  chamada devolve `CacheResult<T>.NotFound` sem rodar o factory e sem guardar a negação. Uma chave acrescentada ao
  filtro nunca é negada; uma que não foi passa na taxa de falso positivo configurada e segue o caminho normal.
- **Só o cache negativo:** o `GetOrSetAsync` comum não tem como responder "não existe" e falha com
  `Cache.BloomFilter.ResultRequired`.
- **Acrescentar chaves:** `ICacheBloomFilter.Add(key)`, no startup e a cada registro criado, ou o `SetAsync` com
  `UseBloomFilter`. As chaves do filtro são as da aplicação, sem o tenant: o filtro só decide se a origem é consultada,
  e o cache e a origem continuam isolando os tenants. Uma chave excluída continua passando (um filtro de Bloom não
  remove), e a origem responde.

> ⚠️ **Por instância.** O filtro não é compartilhado, nem pelo nível distribuído. Um registro criado em outra instância
> é negado aqui até esta instância acrescentar a chave: logo depois da criação, as demais instâncias respondem "não
> existe" para ele. Use o filtro só quando todas as instâncias ficam sabendo das chaves novas — a aplicação acrescenta
> a chave a partir de um evento que todas recebem — ou quando essa resposta é aceitável. Uma chave não acrescentada no
> startup é negada até ser acrescentada, então carregue as chaves antes de receber tráfego (um `IHostedService` termina
> o `StartAsync` antes de o servidor começar a atender).

---

## ⏳ Vencimento e Atualização

### Variação aleatória

Cada gravação dura o tempo da entrada mais um acréscimo sorteado entre zero e `JitterRatio` do tempo, na memória e no
nível distribuído. As entradas gravadas juntas — no startup, depois de um deploy — vencem em momentos diferentes e não
levam todas as consultas à origem no mesmo instante.

### Atualização antecipada

Com `EagerRefresh` (desligado por padrão, nas opções ou por entrada com `CacheEntryOptions.EagerRefresh`), uma leitura
feita depois de `EagerRefreshThreshold` do tempo devolve o valor guardado e roda o factory **em segundo plano**: a chave
muito lida é renovada antes de vencer, e nenhuma leitura espera pela origem. O cancelamento de quem leu não interrompe a
renovação, que segue até o fim; na primeira carga, sem valor guardado, ele chega ao factory como nas demais entradas.

> ⚠️ O factory em segundo plano roda depois de a chamada ter retornado. Um factory que usa serviços com escopo de quem
> chamou — principalmente o `DbContext` da requisição — falha, porque o escopo pode já ter sido descartado, ou disputa
> o contexto com a própria requisição. Ligue só para factories que não dependem do escopo de quem chamou: um que cria o
> próprio escopo ou `DbContext` (`IDbContextFactory`), ou que chama um cliente singleton.

---

## 🧠 Semântica

- **Remover não garante o valor novo.** Uma leitura que começou antes de uma gravação na origem pode guardar o valor
  antigo **depois** da remoção da chave: ela leu a linha antiga, quem gravou confirmou e removeu a chave, e só então a
  leitura guardou o que tinha lido. O tempo da entrada limita quanto tempo esse valor fica. Escolha tempos compatíveis
  com o quanto o dado pode ficar desatualizado.
- **Remova depois do commit.** Remover antes de a gravação ser confirmada deixa uma leitura guardar de novo o valor
  antigo, e um rollback não deixa nada a remover. O `Tooark.Mediator.Caching` remove uma vez, depois do commit do
  comando mais externo.
- **Na memória, os valores são referências compartilhadas.** O nível de memória guarda o objeto, e não uma cópia: todo
  leitor recebe a mesma instância. Guarde objetos imutáveis (records, DTOs) e nunca entidades rastreadas pelo
  `DbContext`.
- **Um tipo por chave.** Ler uma chave com outro tipo falha com `Cache.TypeMismatch`; o `SetAsync` substitui a entrada,
  qualquer que seja o tipo.
- **O nível de memória é próprio.** O motor tem a própria memória, separada do `IMemoryCache` da aplicação, e as chaves
  das duas não colidem. As entradas saem da memória quando vencem (com o fail-safe ligado, `FailSafe:MaxStaleSeconds`
  depois); o Tooark não define limite por tamanho.
- **Nível distribuído.** Com o `Tooark.Caching.Distributed`, os valores vão para o servidor serializados com o
  `System.Text.Json`: precisam ir e voltar (propriedades públicas com setter ou construtor, ou `[JsonInclude]`).

---

## 📡 Observabilidade

O cache emite spans e métricas das leituras, gravações, remoções e execuções do factory. Nada é coletado até a aplicação
registrar os nomes, que o `CacheDiagnostics` expõe. Com o
[`Tooark.Observability`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Observability/README.pt-BR.md):

```json
{
  "Observability": {
    "Tracing": { "AdditionalSources": ["ZiggyCreatures.Caching.Fusion"] },
    "Metrics": { "AdditionalMeters": ["ZiggyCreatures.Caching.Fusion"] }
  }
}
```

Ou por código, com as constantes, que acompanham uma troca de motor:

```csharp
builder.Services.AddTooarkOpenTelemetry(builder.Configuration, options =>
{
  options.Tracing.AdditionalSources = [CacheDiagnostics.ActivitySourceName];
  options.Metrics.AdditionalMeters = [CacheDiagnostics.MeterName];
});
```

### Logs

O motor escreve no `ILogger` da aplicação, quando a aplicação registra o log. O fail-safe, o circuito e os tempos limite
absorvem as falhas, e o log é o único sinal delas: um factory que falhou e foi coberto pelo fail-safe, um servidor fora
do ar ou lento, um valor que não volta mais pelo JSON. As categorias são as do motor:

| Categoria                                                                        | O que registra                                             |
| -------------------------------------------------------------------------------- | ---------------------------------------------------------- |
| `ZiggyCreatures.Caching.Fusion.FusionCache`                                      | O motor: memória, factory, fail-safe e o nível distribuído |
| `ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis.RedisBackplane`      | O backplane, com o `Tooark.Caching.Distributed`            |
| `ZiggyCreatures.Caching.Fusion.Locking.Distributed.Redis.RedisDistributedLocker` | A trava distribuída, com o `Tooark.Caching.Distributed`    |

As falhas vão em `Warning` ou acima, e o passo a passo de cada chamada em `Debug` e `Trace`. Para ficar só com as
falhas, filtre pelo prefixo comum:

```json
{
  "Logging": {
    "LogLevel": {
      "ZiggyCreatures.Caching.Fusion": "Warning"
    }
  }
}
```

---

## 📝 Exemplos de Uso

### Só a memória

```csharp
using Tooark.Caching;
using Tooark.Caching.Enums;
using Tooark.Caching.Injections;
using Tooark.Caching.Interfaces;

builder.Services.AddTooarkCache(builder.Configuration);   // "Cache": { "DefaultDurationSeconds": 300 }

app.MapGet("/countries", (ICacheService cache, AppDbContext context, CancellationToken cancellationToken) =>
  cache.GetOrSetAsync("countries", async token =>
    (IReadOnlyList<CountryDto>)await context.Countries.Select(country => new CountryDto(country.Code, country.Name)).ToListAsync(token),
    new CacheEntryOptions { Duration = TimeSpan.FromHours(12), Scope = ECacheScope.Shared },
    cancellationToken));
```

### Remover depois de uma alteração

```csharp
public async Task RenameAsync(Guid id, string name, CancellationToken cancellationToken)
{
  var product = await context.Products.SingleAsync(product => product.Id == id, cancellationToken);

  product.Rename(name);
  await context.SaveChangesAsync(cancellationToken);

  // Depois do commit: a chave do produto e todas as listas com a tag
  await cache.RemoveAsync($"product:{id}", cancellationToken: cancellationToken);
  await cache.RemoveByTagAsync("products", cancellationToken: cancellationToken);
}
```

### Resolvedor do tenant com cache

```csharp
public sealed class OrganizationTenantResolver(AppDbContext context, ICacheService cache) : ITenantResolver
{
  // O resolvedor roda antes de a requisição ter tenant: o mapeamento não pertence a nenhum tenant
  private static readonly CacheEntryOptions Mapping = new() { Duration = TimeSpan.FromMinutes(30), Scope = ECacheScope.Shared };

  public async ValueTask<Guid?> ResolveAsync(string externalTenantId, CancellationToken cancellationToken = default)
  {
    var result = await cache.GetOrSetAsync($"tenant-map:{externalTenantId}", async token =>
    {
      var id = await context.Tenants
        .Where(tenant => tenant.OrganizationId == externalTenantId)
        .Select(tenant => (Guid?)tenant.Id)
        .SingleOrDefaultAsync(token);

      return id is null ? CacheResult<Guid>.NotFound : CacheResult<Guid>.Found(id.Value);
    }, Mapping, cancellationToken);

    return result.HasValue ? result.Value : null;
  }
}
```

### Job em segundo plano de um tenant

```csharp
await using var scope = scopeFactory.CreateAsyncScope();

scope.ServiceProvider.GetRequiredService<TenantContext>().SetTenantId(job.TenantId);

var cache = scope.ServiceProvider.GetRequiredService<ICacheService>();
await cache.RemoveByTagAsync("reports", cancellationToken: cancellationToken);   // só os relatórios de job.TenantId
```

---

## 📋 Dependências

| Pacote                                                                                                                                        | Versão | Descrição                         |
| --------------------------------------------------------------------------------------------------------------------------------------------- | ------ | --------------------------------- |
| [`Tooark.Entities`](https://www.nuget.org/packages/Tooark.Entities)                                                                           | 5.x    | `ITenantProvider`                 |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                       | 5.x    | Erros de configuração e de uso    |
| [`ZiggyCreatures.FusionCache`](https://www.nuget.org/packages/ZiggyCreatures.FusionCache)                                                     | 2.10.x | O motor, atrás do `ICacheService` |
| [`Microsoft.Extensions.Caching.Memory`](https://www.nuget.org/packages/Microsoft.Extensions.Caching.Memory)                                   | 10.x   | A memória do motor                |
| [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions) | 10.x   | Leitura da seção `Cache`          |

---

## 🎯 Boas Práticas

1. **Guarde DTOs imutáveis, nunca entidades** — o nível de memória compartilha a instância com todos os leitores.
2. **Devolva o "não existe"** — use o cache negativo com `CacheResult<T>`; lançar `NotFoundException` no factory não
   guarda nada.
3. **Remova depois do commit, e escolha o tempo como limite** — a remoção estreita a janela, o tempo a fecha.
4. **Ponha no escopo `Shared` o que não pertence a nenhum tenant** — e nada de um tenant ali.
5. **Deixe a atualização antecipada para factories sem o escopo de quem chamou** — a renovação em segundo plano
   sobrevive à requisição.
6. **Use uma forma por chave** — comum ou cache negativo, e sempre o mesmo tipo.
7. **Ligue o filtro de Bloom só quando todas as instâncias ficam sabendo das chaves novas** — ou quando "não existe"
   logo depois de uma criação é aceitável.

---

## ⚠️ Códigos de Erro e Soluções

Os erros de configuração são `InternalServerErrorException`. Os das opções saem **no início da aplicação**, com as
opções finais, ou, sem host, no primeiro uso do cache; a chave desconhecida da seção sai **no registro**
(`AddTooarkCache`):

| Mensagem                                                   | Descrição                                                 | Solução                                       |
| ---------------------------------------------------------- | --------------------------------------------------------- | --------------------------------------------- |
| `Options.Cache.DefaultDurationRequired`                    | `Cache:DefaultDurationSeconds` não está configurada       | Informe o tempo padrão, em segundos           |
| `Options.Cache.DefaultDurationInvalid;{min};{max}`         | `DefaultDurationSeconds` fora de 1 a 31536000             | Use um valor na faixa                         |
| `Options.Cache.NegativeDurationInvalid;{min};{max}`        | `NegativeDurationSeconds` fora de 1 a 86400               | Use um valor na faixa                         |
| `Options.Cache.JitterRatioInvalid`                         | `JitterRatio` fora de 0 a 0.5                             | Use uma fração, como `0.1`; `0` desliga       |
| `Options.Cache.EagerRefreshThresholdInvalid`               | `EagerRefreshThreshold` fora do intervalo aberto de 0 a 1 | Use uma fração, como `0.9`                    |
| `Options.Cache.FailSafe.MaxStaleInvalid;{min};{max}`       | `FailSafe:MaxStaleSeconds` fora de 1 a 604800             | Use um valor na faixa                         |
| `Options.Cache.FailSafe.ThrottleInvalid;{min};{max}`       | `FailSafe:ThrottleSeconds` fora de 1 a 3600               | Use um valor na faixa                         |
| `Options.Cache.Bloom.ExpectedItemsInvalid;{min};{max}`     | `Bloom:ExpectedItems` fora de 1 a 100000000               | Use um valor na faixa                         |
| `Options.Cache.Bloom.FalsePositiveRateInvalid;{min};{max}` | `Bloom:FalsePositiveRate` fora de 0.0001 a 0.5            | Use uma fração na faixa                       |
| `Options.Configuration.UnknownKey;Cache;{key}`             | Chave desconhecida em `Cache`, com a configuração estrita | Corrija o nome da chave, ou remova-a da seção |

Os erros de uso são `InternalServerErrorException` lançadas pelo `ICacheService`:

| Mensagem                              | Descrição                                                                     | Solução                                                                    |
| ------------------------------------- | ----------------------------------------------------------------------------- | -------------------------------------------------------------------------- |
| `Cache.KeyRequired`                   | Chave em branco, também no `ICacheBloomFilter`                                | Informe a chave                                                            |
| `Cache.TagRequired`                   | Tag em branco, no `RemoveByTagAsync` ou em `CacheEntryOptions.Tags`           | Informe a tag, ou tire a tag em branco                                     |
| `Cache.Entry.DurationInvalid`         | `CacheEntryOptions.Duration` zero ou negativo                                 | Use um tempo positivo                                                      |
| `Cache.Entry.NegativeDurationInvalid` | `CacheEntryOptions.NegativeDuration` zero ou negativo                         | Use um tempo positivo                                                      |
| `Cache.Tenant.NotResolved`            | Remoção no escopo `Tenant` sem tenant corrente                                | Informe o tenant do escopo, ou use o escopo `Shared` para dados sem tenant |
| `Cache.TypeMismatch;{key}`            | A chave guarda outro tipo, ou um "não existe" lido pelo `GetOrSetAsync` comum | Use um tipo e uma forma por chave                                          |
| `Cache.Factory.ResultInvalid`         | O factory do cache negativo devolveu `CacheResult<T>.Miss`                    | Devolva `Found(value)` ou `NotFound`                                       |
| `Cache.BloomFilter.ResultRequired`    | `UseBloomFilter` no `GetOrSetAsync` comum                                     | Use o `GetOrSetAsync` cujo factory devolve `CacheResult<T>`                |
| `Cache.ScopeNotSupported;{scope}`     | Um valor fora de `ECacheScope`                                                | Use `Tenant` ou `Shared`                                                   |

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

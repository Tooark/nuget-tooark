# Tooark.Caching.Distributed

Biblioteca que acrescenta o nível distribuído ao `Tooark.Caching` sobre uma connection string de um servidor RESP: cache compartilhado, backplane entre as instâncias e trava distribuída contra stampede.

Com ele, as instâncias da aplicação compartilham um servidor — Redis, Valkey, Garnet, Amazon ElastiCache, Azure Cache
for Redis, Google Memorystore — além da memória de cada uma: um valor carregado por uma instância serve as demais, uma
remoção chega a todas as instâncias, e só uma instância por vez roda o factory de uma chave. O código da aplicação não
muda: continua usando o `ICacheService` do
[`Tooark.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md).

📖 **Documentação:** [Tooark.Caching.Distributed no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.caching.distributed.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching.Distributed/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Servidores](#-servidores)
- [Como Funciona](#-como-funciona)
- [Servidor Fora do Ar](#-servidor-fora-do-ar)
- [Semântica](#-semântica)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Testes de Integração](#-testes-de-integração)
- [Dependências](#-dependências)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📖 Visão Geral

| Peça                        | O que faz                                                                                      |
| --------------------------- | ---------------------------------------------------------------------------------------------- |
| Nível distribuído           | As entradas vão também para o servidor: um valor carregado por uma instância serve as demais   |
| Backplane                   | Uma gravação ou uma remoção numa instância descarta a cópia na memória das demais, por pub/sub |
| Trava distribuída           | Só uma instância por vez roda o factory de uma chave sem valor                                 |
| `AddTooarkCacheDistributed` | Registra os três sobre uma conexão, com as opções da seção `Cache:Distributed`                 |

Uma conexão atende os três. Os valores vão para o servidor serializados com o `System.Text.Json`. Cada instância
mantém o nível de memória do `Tooark.Caching` na frente do servidor, então uma chave muito lida não vai à rede a cada
leitura.

O pacote **não** faz parte do agregador `Tooark`: traz o cliente do Redis e um motor de cache de terceiros, de que uma
aplicação sem cache distribuído não precisa. Instale-o à parte.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Caching.Distributed
```

---

## ⚙️ Configuração

### appsettings.json

`ConnectionString` e `InstanceName` são obrigatórias. A connection string leva a senha: guarde-a num cofre ou numa
variável de ambiente (`Cache__Distributed__ConnectionString`), nunca num `appsettings.json` versionado.

```json
{
  "Cache": {
    "DefaultDurationSeconds": 300,
    "Distributed": {
      "ConnectionString": "informe num cofre ou em Cache__Distributed__ConnectionString",
      "InstanceName": "pedidos-prod",
      "Backplane": true,
      "DistributedLock": true,
      "TimeoutMilliseconds": 1000,
      "LockTimeoutMilliseconds": 5000,
      "CircuitBreakerSeconds": 5
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Caching.Distributed.Injections;
using Tooark.Caching.Injections;

builder.Services.AddTooarkCache(builder.Configuration);
builder.Services.AddTooarkCacheDistributed(builder.Configuration);
```

Chame **depois** do `AddTooarkCache`: sem o cache, falha no registro com `Cache.NotRegistered`. A seção é lida no
registro com a [configuração
estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita): uma chave
desconhecida falha ali. Os valores são conferidos no início da aplicação (`ValidateOnStart`), com as opções finais: a
seção, a `Action` e qualquer `services.Configure<DistributedCacheOptions>` ou `PostConfigure` da aplicação. Um valor
ausente, fora da faixa ou uma connection string ilegível impede o host de subir; sem host, como numa aplicação de
console que monta o `ServiceProvider` por conta própria, a falha chega no primeiro uso do cache. Para receber a falha
logo depois de montar o container, chame `provider.GetService<IStartupValidator>()?.Validate()`. Na 5.0.0 os valores
eram conferidos no registro, só com a seção e a `Action`, e uma connection string informada num `Configure` à parte
fazia o registro falhar. A conexão não é aberta no registro, e sim quando o cache a usa pela primeira vez, e a
aplicação sobe com o servidor fora do ar. Só o primeiro registro vale.

`Backplane` e `DistributedLock` são a exceção: decidem no registro quais serviços existem, então informe-os na seção
ou na `Action`. Mudá-los num `Configure` à parte, ou numa fonte de configuração adicionada depois do registro, impede
o host de subir, com `Options.Cache.Distributed.RegistrationOnly`: o registro já decidiu com o valor anterior. Até a
v5.0.0, a conexão e o motor ignoravam um `Configure` à parte, sem erro.

| Registro                                               | O que registra                                                                             |
| ------------------------------------------------------ | ------------------------------------------------------------------------------------------ |
| `AddTooarkCacheDistributed(configuration, configure?)` | As opções de `Cache:Distributed`, a conexão, o nível distribuído, o backplane e a trava    |
| `AddTooarkCacheDistributed(configure)`                 | O mesmo, sem ler a configuração; o `configure` informa `ConnectionString` e `InstanceName` |

### De onde vêm as opções

As opções se somam a partir de três lugares e são conferidas juntas no início da aplicação. O valor conferido no
início vale até a aplicação reiniciar: uma recarga da configuração depois do início, como a de um `appsettings.json`
editado com a aplicação no ar, não chega às opções, nem pelo `IOptionsMonitor<T>`, nem aos serviços, não é conferida e
não derruba a aplicação.

**1. A seção** (`appsettings.json`, a variável de ambiente `Cache__Distributed__ConnectionString`, ou um cofre
carregado na configuração, como em [Connection string de um cofre](#connection-string-de-um-cofre)):

```csharp
builder.Services.AddTooarkCacheDistributed(builder.Configuration);
```

**2. A `Action` do registro**, que roda depois da leitura da seção:

```csharp
builder.Services.AddTooarkCacheDistributed(builder.Configuration,
    options => options.ConnectionString = Environment.GetEnvironmentVariable("REDIS_CONNECTION"));
```

**3. Um `services.Configure` ou `PostConfigure` à parte**:

```csharp
using Tooark.Caching.Distributed.Options;

builder.Services.AddTooarkCacheDistributed(builder.Configuration);

// secretStore: o cliente da aplicação para o cofre de segredos
builder.Services.PostConfigure<DistributedCacheOptions>(options =>
    options.ConnectionString = secretStore.Get("redis"));
```

Um `services.Configure` registrado antes do `AddTooarkCacheDistributed` roda antes da leitura da seção: uma chave que
também está na seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima
dela.

`Backplane` e `DistributedLock` só valem na seção ou na `Action`, como acima.

### Opções — `Cache:Distributed`

| Chave                     | Padrão   | Descrição                                                                                                                                                                                                                                             |
| ------------------------- | -------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ConnectionString`        | (nenhum) | Connection string do servidor, no formato do StackExchange.Redis: `host:6379,password=...,ssl=true`. **É um segredo.** Sem `abortConnect` nela, o Tooark usa `abortConnect=false`                                                                     |
| `InstanceName`            | (nenhum) | Nome da aplicação no servidor: prefixa todas as chaves e nomeia o canal do backplane. Até 64 letras, dígitos, `.`, `-`, `_` ou `:`, começando e terminando com letra ou dígito                                                                        |
| `Backplane`               | `true`   | Descarta a cópia na memória das demais instâncias a cada gravação ou remoção. Desligado, uma cópia continua sendo servida até vencer, mesmo depois de removida em outra instância, e uma remoção por tag chega às demais instâncias em até 5 segundos |
| `DistributedLock`         | `true`   | Só uma instância por vez roda o factory de uma chave. Desligada, a proteção contra stampede vale só dentro de cada instância. Exige scripts Lua no servidor                                                                                           |
| `TimeoutMilliseconds`     | `1000`   | Tempo limite de cada operação no servidor, de 100 a 60000. Uma leitura que passa dele conta como falha do servidor: a instância segue com a memória e, sem valor, roda o factory                                                                      |
| `LockTimeoutMilliseconds` | `5000`   | Quanto tempo uma instância espera o factory de outra antes de rodar o próprio, sem a trava, de 100 a 60000                                                                                                                                            |
| `CircuitBreakerSeconds`   | `5`      | Quanto tempo a instância deixa de usar o servidor depois de uma falha, seguindo só com a memória, de 0 a 3600. `0` desliga o circuito: toda chamada tenta o servidor                                                                                  |

**`InstanceName`.** As instâncias com o mesmo nome compartilham as entradas e o backplane; nomes diferentes no mesmo
servidor não se enxergam. Use o mesmo nome em todas as instâncias da aplicação — a API e o worker que leem os mesmos
dados — e um nome por aplicação e por ambiente (`pedidos-prod`, `pedidos-hml`). Não há padrão porque um servidor
compartilhado por duas aplicações sem o nome misturaria as chaves delas. Trocar o nome deixa o cache vazio, como num
servidor novo.

---

## 🌐 Servidores

Qualquer servidor que fale RESP e aceite os comandos de cada recurso. O Memcached fica de fora: não tem pub/sub.

| Recurso           | Exige no servidor                           | Desligue com             |
| ----------------- | ------------------------------------------- | ------------------------ |
| Nível distribuído | Hashes (`HSET`, `HGET`, `HMGET`) e `EXPIRE` | (obrigatório)            |
| Backplane         | Pub/sub (`PUBLISH`, `SUBSCRIBE`)            | `Backplane: false`       |
| Trava distribuída | Scripts Lua (`EVAL`, `EVALSHA`)             | `DistributedLock: false` |

| Servidor                                    | Observações                                                                                                |
| ------------------------------------------- | ---------------------------------------------------------------------------------------------------------- |
| Redis, Valkey                               | Todos os recursos                                                                                          |
| Garnet                                      | A trava precisa do servidor com o Lua ligado (`--lua`); senão, use `DistributedLock: false`                |
| Amazon ElastiCache (Redis OSS, Valkey)      | `ssl=true` com criptografia em trânsito; o modo cluster funciona com o endpoint de configuração do cluster |
| Azure Cache for Redis / Azure Managed Redis | `ssl=true`, porta 6380 (Azure Cache) ou 10000 (Managed Redis), com a chave de acesso como `password`       |
| Google Memorystore (Redis, Valkey)          | `ssl=true` com criptografia em trânsito, e o `password` da string do AUTH                                  |

Cada operação usa uma única chave, então o modo cluster dos serviços gerenciados funciona. A autenticação por senha
ou chave de acesso vai na connection string; a autenticação por token (Microsoft Entra ID, AWS IAM) não é coberta.

```text
redis-1:6379,password=segredo,ssl=true                                    # Redis / Valkey com TLS
meu-cache.redis.cache.windows.net:6380,password=chave-de-acesso,ssl=true  # Azure Cache for Redis
clustercfg.meu-cache.abc123.use1.cache.amazonaws.com:6379,ssl=true,password=token   # ElastiCache, modo cluster
```

> O pacote é testado sem servidor, pela ligação dos serviços, e contra um servidor de verdade só nos
> [testes de integração](#-testes-de-integração), que são opcionais. Valide com eles o serviço gerenciado que você usa.

---

## 🔍 Como Funciona

- **Leitura:** primeiro a memória da instância; sem o valor ali, o servidor; sem ele no servidor, o factory, com a
  proteção contra stampede dentro da instância e, com a trava, entre as instâncias.
- **Gravação:** a memória e o servidor, antes de a chamada retornar, e uma mensagem no canal do backplane, que faz as
  demais instâncias descartarem a cópia na memória e lerem o servidor.
- **Remoção:** a memória, o servidor e o backplane. Com o backplane, a remoção por tag vale na hora em todas as
  instâncias; sem ele, em até 5 segundos.
- **Chaves:** toda chave no servidor tem `{InstanceName}:` na frente do escopo do `Tooark.Caching` (`g:`
  compartilhada, `t:{tenant}:` de um tenant) e da chave da aplicação, depois de uma marca do formato do próprio motor.
  As chaves das tags e da trava seguem o mesmo prefixo.
- **Valores:** serializados com o `System.Text.Json`. Uma entrada que não volta mais do JSON — uma propriedade que era
  texto e virou número, ou uma propriedade `required` nova — é lida como ausente e gravada de novo, em vez de falhar a
  chamada.
- **Tipo que muda de forma entre dois deploys:** uma propriedade renomeada, acrescentada ou removida **não** torna a
  entrada ausente. O valor antigo volta como acerto, com a propriedade nova no valor padrão (`null`, `0`, `false`), até
  a entrada vencer; num deploy gradual, cada versão também lê o que a outra gravou. Ao mudar um tipo guardado, ponha a
  versão na chave dele (`produto:v2:42`) ou, quando muda mais de um, no `InstanceName` (`pedidos-prod-v2`), que começa
  com o cache vazio. Nos dois casos, uma remoção feita por uma versão não alcança a entrada da outra, que vale até
  vencer.

---

## 🔌 Servidor Fora do Ar

O cache não derruba a aplicação junto:

| O que falha                      | O que acontece                                                                                              |
| -------------------------------- | ----------------------------------------------------------------------------------------------------------- |
| O servidor no startup            | A aplicação sobe; a conexão é refeita em segundo plano (`abortConnect=false`)                               |
| A conexão, com a aplicação no ar | Os comandos falham na hora, sem fila de espera; a instância segue com a memória e, sem valor, com o factory |
| Uma operação que passa do tempo  | Conta como falha do servidor, com o mesmo efeito                                                            |
| Depois de uma falha              | O circuito abre por `CircuitBreakerSeconds`: a instância não tenta o servidor a cada chamada                |
| A trava                          | A instância roda o factory sem ela                                                                          |
| O backplane                      | As instâncias mantêm as cópias na memória até vencerem                                                      |

Com o servidor fora do ar, cada instância serve a própria memória, e as instâncias podem divergir até ele voltar e as
entradas vencerem. O [fail-safe](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#-fail-safe) do `Tooark.Caching`
continua valendo no nível de memória.

Nada disso chega à aplicação como erro, e o log é o único sinal: cada falha vai para o `ILogger` da aplicação em
`Warning` ou acima. O cache compartilhado e o circuito logam na categoria do motor,
`ZiggyCreatures.Caching.Fusion.FusionCache`; o backplane, em
`ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis.RedisBackplane`; a trava, em
`ZiggyCreatures.Caching.Fusion.Locking.Distributed.Redis.RedisDistributedLocker`. Veja os
[logs](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#logs) do `Tooark.Caching`.

---

## 🧠 Semântica

A [semântica do `Tooark.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#-semântica) vale, e mais:

- **Os valores vão e voltam pelo JSON.** Um valor lido do servidor é um objeto novo, montado pelo `System.Text.Json`:
  propriedades públicas com setter ou um construtor com os mesmos nomes (records), ou `[JsonInclude]`. Uma propriedade
  com setter privado volta com o valor padrão.
- **A cópia na memória vale até vencer ou até o backplane descartá-la.** Sem o backplane, uma instância continua
  servindo a própria cópia depois de outra instância remover a chave, até o tempo da entrada acabar. Uma remoção por
  tag chega a ela em até 5 segundos, quando ela relê a marca da tag no servidor.
- **O servidor também guarda as entradas para o fail-safe.** Com o fail-safe do `Tooark.Caching`, cada entrada fica no
  servidor por mais `FailSafe:MaxStaleSeconds` além do tempo dela. Dimensione a memória do servidor com esse tempo.
- **O filtro de Bloom continua por instância.** O nível distribuído não o compartilha: veja o
  [filtro de Bloom](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#-filtro-de-bloom).

---

## 📝 Exemplos de Uso

### API com Valkey ou Redis

```csharp
using Tooark.Caching.Distributed.Injections;
using Tooark.Caching.Injections;

// "Cache": { "DefaultDurationSeconds": 300, "Distributed": { "InstanceName": "pedidos-prod" } }
// Cache__Distributed__ConnectionString=valkey:6379,password=...,ssl=true  (variável de ambiente ou cofre)
builder.Services.AddTooarkCache(builder.Configuration);
builder.Services.AddTooarkCacheDistributed(builder.Configuration);
```

Os serviços e os handlers não mudam: usam o `ICacheService` como nos
[exemplos do `Tooark.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Caching/README.pt-BR.md#-exemplos-de-uso).

### Desenvolvimento local com Docker

```bash
docker run -d --name valkey -p 6379:6379 valkey/valkey:8
```

```json
{
  "Cache": {
    "DefaultDurationSeconds": 60,
    "Distributed": {
      "ConnectionString": "localhost:6379",
      "InstanceName": "pedidos-dev"
    }
  }
}
```

### Connection string de um cofre

```csharp
using Tooark.Secrets.Aws.Injections;

// "Secrets": { "SecretsPrefix": "pedidos/prod" }: o segredo pedidos/prod/Cache/Distributed/ConnectionString vira a
// chave Cache:Distributed:ConnectionString da configuração
builder.Configuration.AddTooarkSecretsAws();

builder.Services.AddTooarkCache(builder.Configuration);
builder.Services.AddTooarkCacheDistributed(builder.Configuration);
```

### Garnet sem Lua

```csharp
builder.Services.AddTooarkCacheDistributed(builder.Configuration, options => options.DistributedLock = false);
```

---

## 🧪 Testes de Integração

O projeto de testes tem a categoria `Integration`, que roda contra um servidor de verdade só quando a variável de
ambiente `TOOARK_TEST_REDIS` traz a connection string dele; sem ela, os testes aparecem como ignorados.

```bash
docker run -d --name valkey -p 6379:6379 valkey/valkey:8
TOOARK_TEST_REDIS=localhost:6379 dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-trait "Category=Integration"
```

No GitHub Actions, um job pode subir o Valkey como contêiner de serviço:

```yaml
integration-cache:
  runs-on: ubuntu-latest
  services:
    valkey:
      image: valkey/valkey:8
      ports: ["6379:6379"]
      options: >-
        --health-cmd "valkey-cli ping" --health-interval 2s --health-timeout 2s --health-retries 15
  env:
    TOOARK_TEST_REDIS: localhost:6379
  steps:
    - uses: actions/checkout@v7
    - uses: actions/setup-dotnet@v6
      with:
        dotnet-version: 10.0.x
    - run: dotnet test --project Tooark.Tests/Tooark.Tests.csproj --configuration Release -- --filter-trait "Category=Integration"
```

Eles cobrem o valor compartilhado pelo servidor, a remoção e a remoção por tag que chegam à outra instância pelo
backplane, a trava que roda o factory uma vez entre duas instâncias, a ausência guardada e a separação pelo nome da
instância.

---

## 📋 Dependências

| Pacote                                                                                                                                              | Versão | Descrição                                           |
| --------------------------------------------------------------------------------------------------------------------------------------------------- | ------ | --------------------------------------------------- |
| [`Tooark.Caching`](https://www.nuget.org/packages/Tooark.Caching)                                                                                   | 5.x    | O cache e o motor                                   |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                             | 5.x    | Erros de configuração                               |
| [`Microsoft.Extensions.Caching.StackExchangeRedis`](https://www.nuget.org/packages/Microsoft.Extensions.Caching.StackExchangeRedis)                 | 10.x   | O nível distribuído sobre o servidor                |
| [`StackExchange.Redis`](https://www.nuget.org/packages/StackExchange.Redis)                                                                         | 3.6.x  | A conexão com o servidor                            |
| [`ZiggyCreatures.FusionCache.Backplane.StackExchangeRedis`](https://www.nuget.org/packages/ZiggyCreatures.FusionCache.Backplane.StackExchangeRedis) | 2.10.x | O backplane sobre pub/sub                           |
| [`ZiggyCreatures.FusionCache.Locking.Distributed.Redis`](https://www.nuget.org/packages/ZiggyCreatures.FusionCache.Locking.Distributed.Redis)       | 2.10.x | A trava distribuída (com o `DistributedLock.Redis`) |
| [`ZiggyCreatures.FusionCache.Serialization.SystemTextJson`](https://www.nuget.org/packages/ZiggyCreatures.FusionCache.Serialization.SystemTextJson) | 2.10.x | A serialização dos valores                          |

---

## ⚠️ Códigos de Erro e Soluções

Os erros são `InternalServerErrorException`. O `Cache.NotRegistered` e o `Options.Configuration.UnknownKey` são
lançados no registro (`AddTooarkCacheDistributed`); os demais no início da aplicação, com as opções finais, ou, sem
host, no primeiro uso do cache:

| Mensagem                                                      | Descrição                                                                  | Solução                                                                 |
| ------------------------------------------------------------- | -------------------------------------------------------------------------- | ----------------------------------------------------------------------- |
| `Cache.NotRegistered;AddTooarkCacheDistributed`               | O `AddTooarkCache` não foi chamado antes                                   | Chame o `AddTooarkCache` primeiro                                       |
| `Options.Cache.Distributed.ConnectionStringRequired`          | `Cache:Distributed:ConnectionString` não está configurada                  | Informe a connection string, por um cofre ou variável de ambiente       |
| `Options.Cache.Distributed.ConnectionStringInvalid`           | A connection string não é legível, ou não tem host. O valor não é mostrado | Use o formato do StackExchange.Redis: `host:6379,password=...,ssl=true` |
| `Options.Cache.Distributed.InstanceNameRequired`              | `Cache:Distributed:InstanceName` não está configurado                      | Informe o nome da aplicação, como `pedidos-prod`                        |
| `Options.Cache.Distributed.InstanceNameInvalid;{value}`       | O nome tem outro caractere, mais de 64, ou começa ou termina com símbolo   | Use letras, dígitos, `.`, `-`, `_` e `:`                                |
| `Options.Cache.Distributed.TimeoutInvalid;{min};{max}`        | `TimeoutMilliseconds` fora de 100 a 60000                                  | Use um valor na faixa                                                   |
| `Options.Cache.Distributed.LockTimeoutInvalid;{min};{max}`    | `LockTimeoutMilliseconds` fora de 100 a 60000                              | Use um valor na faixa                                                   |
| `Options.Cache.Distributed.CircuitBreakerInvalid;{min};{max}` | `CircuitBreakerSeconds` fora de 0 a 3600                                   | Use um valor na faixa; `0` desliga o circuito                           |
| `Options.Cache.Distributed.RegistrationOnly;{option}`         | `Backplane` ou `DistributedLock` mudados num `Configure` à parte           | Informe-os em `Cache:Distributed` ou na `Action` do registro            |
| `Options.Configuration.UnknownKey;Cache:Distributed;{key}`    | Chave desconhecida em `Cache:Distributed`, com a configuração estrita      | Corrija o nome da chave, ou remova-a da seção                           |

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

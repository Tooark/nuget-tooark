# Tooark.Observability

Biblioteca de observabilidade para aplicações .NET, fornecendo integração simplificada com **OpenTelemetry** para coleta de **traces**, **metrics** e **logs** com configuração via `appsettings.json` e defaults sensatos.

📖 **Documentação:** [Tooark.Observability no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.observability.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Observability/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Conteúdo do Pacote](#-conteúdo-do-pacote)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Opções de Configuração](#-opções-de-configuração)
- [Comportamento Padrão](#-comportamento-padrão)
- [Integração com Coletores](#-integração-com-coletores)
- [Ambientes Serverless](#-ambientes-serverless)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Dependências](#-dependências)
- [Observações Importantes](#️-observações-importantes)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📦 Conteúdo do Pacote

### Classes de Configuração (Options)

| Classe                     | Descrição                                                               |
| -------------------------- | ----------------------------------------------------------------------- |
| `ObservabilityOptions`     | Configurações principais de Observability                               |
| `TracingOptions`           | Configurações de rastreamento (tracing)                                 |
| `MetricsOptions`           | Configurações de métricas                                               |
| `LoggingOptions`           | Configurações de logging                                                |
| `OtlpOptions`              | Configurações do exportador OTLP                                        |
| `OtlpBatchOptions`         | Configurações do processador Batch (OTLP)                               |
| `OtlpOverrideOptions`      | Overrides do OTLP por sinal (Tracing/Metrics/Logging), herdam do global |
| `OtlpBatchOverrideOptions` | Overrides do Batch por sinal, herdam do global                          |
| `DataSensitiveOptions`     | Configurações de sanitização de dados sensíveis para Tracing            |

### Enumerações

| Enum             | Descrição                                         |
| ---------------- | ------------------------------------------------- |
| `EProtocolOtlp`  | Protocolo de comunicação OTLP (grpc, http)        |
| `EProcessorType` | Tipo de processador de exportação (batch, simple) |

### Extensões de Injeção de Dependência

| Método                     | Descrição                                          |
| -------------------------- | -------------------------------------------------- |
| `AddTooarkOpenTelemetry()` | Configura OpenTelemetry com traces, metrics e logs |
| `AddTooarkObservability()` | Alias de `AddTooarkOpenTelemetry()`                |

Ambos recebem `IConfiguration` e uma `Action<ObservabilityOptions>` opcional, e produzem exatamente o mesmo
registro — `AddTooarkObservability` delega para `AddTooarkOpenTelemetry`. Use o que ficar mais legível no seu
`Program.cs`.

### Instrumentação

| Classe                  | Descrição                                                                                             |
| ----------------------- | ----------------------------------------------------------------------------------------------------- |
| `TooarkInstrumentation` | Singleton com o `ActivitySource` e o `Meter` já registrados, para os spans e as métricas da aplicação |

Registrado pelo `AddTooarkOpenTelemetry` mesmo com `Enabled = false` (uma fonte sem ouvinte não faz nada),
então injetá-lo nunca falha. Também expõe o `ServiceName` e o `ServiceVersion` resolvidos. Veja
[Criando Traces Customizados](#criando-traces-customizados).

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Observability
```

O pacote também vem no agregador `Tooark`: o `AddTooarkService(configuration)` chama o
`AddTooarkObservability(configuration)` quando a configuração tem a seção `Observability`, então não é preciso
chamá-lo de novo. Só o primeiro registro vale: um segundo confere a configuração dele e não registra nada, para que a
instrumentação e os exportadores nunca fiquem em dobro. Para passar uma ação `configure` numa aplicação que usa o
agregador, chame o `AddTooarkObservability(configuration, configure)` antes do `AddTooarkService`.

---

## ⚙️ Configuração

### appsettings.json - Configuração Completa

Exemplo com **todas as opções disponíveis** no pacote:

```json
{
  "Observability": {
    "Enabled": true,
    "ServiceName": "MeuServico",
    "ServiceVersion": "1.0.0",
    "ServiceInstanceId": "instancia-001",
    "UseConsoleExporterInDevelopment": true,
    "AllowSensitiveData": false,
    "ResourceAttributes": {
      "cloud.provider": "aws",
      "cloud.region": "us-east-1",
      "k8s.cluster.name": "cluster-a",
      "tenant.id": "tenant-123"
    },
    "Tracing": {
      "Enabled": true,
      "SamplingRatio": 1.0,
      "Otlp": {
        "Endpoint": "http://localhost:4318",
        "Protocol": "http"
      },
      "IgnorePathPrefix": "/api",
      "IgnorePaths": ["/status"],
      "ActivitySourceName": "Tooark",
      "AdditionalSources": ["MinhaActivitySource", "OutraSource"],
      "DataSensitive": {
        "HideQueryParameters": true,
        "HideHeaders": true,
        "SensitiveRequestHeaders": ["x-tenant-secret"]
      }
    },
    "Metrics": {
      "Enabled": true,
      "ExportIntervalMilliseconds": 60000,
      "RuntimeMetricsEnabled": true,
      "ProcessMetricsEnabled": true,
      "MeterName": "Tooark",
      "AdditionalMeters": ["MeuMeter", "OutroMeter"],
      "Otlp": {
        "Headers": "api-key=your-api-key,tenant-id=metrics-tenant"
      }
    },
    "Logging": {
      "Enabled": true,
      "IncludeFormattedMessage": true,
      "IncludeScopes": true,
      "ParseStateValues": true,
      "Otlp": {
        "Endpoint": "http://localhost:4320"
      }
    },
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://localhost:4317",
      "Protocol": "grpc",
      "ExportProcessorType": "batch",
      "ServerlessOptimized": false,
      "Headers": "api-key=your-api-key,tenant-id=tenant-123",
      "Batch": {
        "MaxQueueSize": 2048,
        "MaxExportBatchSize": 512,
        "ScheduledDelayMilliseconds": 5000,
        "ExporterTimeoutMilliseconds": 10000
      }
    }
  }
}
```

As listas `IgnorePaths` e `SensitiveRequestHeaders` do exemplo **somam-se** às listas padrão: `"/status"` passa a ser
ignorado junto com `/health`, `/metrics` e os demais, todos sob o prefixo `/api` do `IgnorePathPrefix`
(`/api/status`, `/api/health`), e `x-tenant-secret` é marcado junto com `authorization`, `cookie` e os demais. Veja
[Opções de Configuração](#-opções-de-configuração).

### Override de OTLP por sinal

As configurações em `Observability:Otlp` funcionam como base para `Tracing`, `Metrics` e `Logging`.

Se você definir `Tracing:Otlp`, `Metrics:Otlp` ou `Logging:Otlp`, apenas os campos informados naquele sinal sobrescrevem o OTLP global. Os demais continuam herdados do bloco principal.

Como os overrides usam campos anuláveis (`OtlpOverrideOptions`), qualquer valor informado é aplicado — inclusive valores iguais aos defaults. Por exemplo, `"Tracing": { "Otlp": { "Enabled": false } }` desabilita o OTLP apenas para tracing, mesmo com o OTLP global habilitado.

`Headers` é um campo só: o sinal que o informa substitui a lista global inteira, sem mesclar. Por isso, no exemplo completo acima, os `Headers` das métricas repetem a `api-key` da lista global.

Exemplo: neste caso, `Tracing` reutiliza `Enabled`, `Headers`, `Batch` e demais campos do OTLP global, alterando apenas `Endpoint` e `Protocol`.

```json
{
  "Observability": {
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://localhost:4317",
      "Headers": "api-key=global-key"
    },
    "Tracing": {
      "Otlp": {
        "Endpoint": "http://localhost:4318",
        "Protocol": "http"
      }
    }
  }
}
```

### appsettings.json - Configuração Mínima

Para a maioria dos casos, uma configuração mínima é suficiente para habilitar **tracing**, **metrics** e **logging** com export via **OTLP**:

```json
{
  "Observability": {
    "ServiceName": "MeuServico",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://localhost:4317"
    }
  }
}
```

ou com header personalizado:

```json
{
  "Observability": {
    "ServiceName": "MeuServico",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://localhost:4317",
      "Headers": "api-key=your-api-key"
    }
  }
}
```

### appsettings.json - Configuração Serverless

Para ambientes serverless (AWS ECS, GCP Cloud Run, Azure Container Apps) com scale-to-zero:

```json
{
  "Observability": {
    "ServiceName": "MeuServico",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4317",
      "ServerlessOptimized": true
    }
  }
}
```

Para AWS Lambda, GCP Cloud Functions ou Azure Functions (envio imediato):

```json
{
  "Observability": {
    "ServiceName": "MeuServico",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4317",
      "ExportProcessorType": "simple"
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Observability.Injections;

var builder = WebApplication.CreateBuilder(args);

// Adiciona OpenTelemetry com configurações do appsettings.json
builder.Services.AddTooarkOpenTelemetry(builder.Configuration);

var app = builder.Build();

app.Run();
```

### Configuração Programática

Você também pode configurar programaticamente ou combinar com `appsettings.json`:

```csharp
using Tooark.Observability.Injections;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddTooarkOpenTelemetry(builder.Configuration, options =>
{
    // Sobrescreve configurações do appsettings.json
    options.ServiceName = "MeuServicoCustomizado";
    options.Tracing.SamplingRatio = 0.5; // metade dos traces que começam nesta aplicação

    // Adiciona sources/meters customizados
    options.Tracing.AdditionalSources = ["MinhaActivitySource"];
    options.Metrics.AdditionalMeters = ["MeuMeter"];

    // Configuração avançada via callbacks
    options.ConfigureTracing = builder =>
    {
        // Adicionar instrumentações adicionais
        // builder.AddSqlClientInstrumentation();
    };

    options.ConfigureMetrics = builder =>
    {
        // Configuração adicional de métricas
    };

    options.ConfigureLogging = loggerOptions =>
    {
        // Configuração adicional de logging
    };

    options.ConfigureResource = resource =>
    {
        // Detectores de recurso dos pacotes contrib do OpenTelemetry (opcional, veja Comportamento Padrão)
        // resource.AddContainerDetector();
    };
});

var app = builder.Build();

app.Run();
```

### De onde vêm as opções

As opções se somam a partir de três lugares e são conferidas juntas no início da aplicação.

**1. A seção** (`appsettings.json` ou outra fonte de configuração):

```csharp
builder.Services.AddTooarkOpenTelemetry(builder.Configuration);
```

**2. A `Action` do registro**, que vale por cima da seção:

```csharp
builder.Services.AddTooarkOpenTelemetry(builder.Configuration, options => options.Tracing.SamplingRatio = 0.5);
```

**3. Um `services.Configure` ou `PostConfigure` à parte**, como o de um módulo da aplicação:

```csharp
using Tooark.Observability.Options;

builder.Services.AddTooarkOpenTelemetry(builder.Configuration);

builder.Services.PostConfigure<ObservabilityOptions>(options =>
{
    options.Tracing.SamplingRatio = 0.1;
    options.Tracing.IgnorePaths = [.. options.Tracing.IgnorePaths, "/interno"];
});
```

Aqui a `Action` do registro roda como um `PostConfigure`, depois de todo `services.Configure`: ela vence um
`Configure` à parte, registrado antes ou depois. Um `Configure` registrado antes do `AddTooarkOpenTelemetry` roda
antes da leitura da seção: uma chave que também está na seção fica com o valor da seção. Um `Configure` registrado
depois vale por cima da seção, e um `PostConfigure` registrado depois vale por cima da `Action`.

**O que vale num `Configure` à parte.** Os traces e as métricas leem das opções finais, quando o OpenTelemetry monta
os provedores:

- as configurações do exportador OTLP (`Endpoint`, `Protocol`, `Headers`, `ExportProcessorType`, `Batch` e
  `ServerlessOptimized`), no `Otlp` de `Tracing` e de `Metrics` e, com o OTLP dos logs desligado
  (`Logging.Otlp.Enabled: false`), no `Otlp` global: os logs herdam o `Otlp` global e usam as opções do registro;
- `Metrics.ExportIntervalMilliseconds`;
- `Tracing.SamplingRatio`;
- `Tracing.IgnorePathPrefix`, `Tracing.IgnorePaths`, `Tracing.DataSensitive` e `AllowSensitiveData`.

**O que é decidido no registro.** Estas opções valem da seção e da `Action`. Mudadas num `Configure` à parte, ou numa
fonte de configuração adicionada depois do registro, impedem a aplicação de subir, com
`Options.Observability.RegistrationOnly;{opção}`, como
`Options.Observability.RegistrationOnly;Tracing.AdditionalSources`: o registro já decidiu com o valor anterior.

- as chaves que decidem o que é registrado: `Enabled`, `Otlp.Enabled`, o `Enabled` e o `Otlp.Enabled` de cada sinal,
  `UseConsoleExporterInDevelopment`, `Metrics.RuntimeMetricsEnabled` e `Metrics.ProcessMetricsEnabled`;
- o resource: `ServiceName`, `ServiceVersion`, `ServiceInstanceId`, `ResourceAttributes` e `ConfigureResource`;
- as fontes e os medidores: `Tracing.ActivitySourceName`, `Tracing.AdditionalSources`, `Metrics.MeterName` e
  `Metrics.AdditionalMeters`;
- `ConfigureTracing` e `ConfigureMetrics`, que rodam sobre o builder no próprio registro;
- tudo o que os logs usam: `Logging.IncludeFormattedMessage`, `Logging.IncludeScopes`, `Logging.ParseStateValues`,
  `ConfigureLogging` e, com os logs exportando por OTLP, as configurações do exportador que valem para eles (as do
  `Otlp` global e as do `Logging.Otlp`).

Os logs são montados junto com o `ILoggerFactory`, que o host cria antes de tudo. Ler ali as opções finais travaria a
aplicação quando um `Configure` à parte depende do log, como um cliente de cofre que recebe um `ILogger`. Por isso,
com os logs exportando por OTLP, um `Otlp.Headers` informado à parte impede a aplicação de subir, com
`Options.Observability.RegistrationOnly;Otlp.Headers`. Para a credencial do coletor, o caminho indicado é a fonte de
configuração do `Tooark.Secrets` (`builder.Configuration.AddTooarkSecretsAws()`, por exemplo), adicionada antes do
registro: o valor chega à seção e vale para os três sinais. Sem endpoint no registro, os logs falham com
`Options.Observability.RegistrationOnly;Otlp.Endpoint` quando o `ILoggerFactory` é criado.

```csharp
using Tooark.Observability.Injections;
using Tooark.Secrets.Aws.Injections;

var builder = WebApplication.CreateBuilder(args);

// ✅ A fonte do cofre antes do registro. Com "Secrets": { "SecretsPrefix": "arkuest/prod" }, o segredo
// "arkuest/prod/Observability/Otlp/Headers" (por exemplo, "x-api-key=...") vira a chave Observability:Otlp:Headers
builder.Configuration.AddTooarkSecretsAws();
builder.Services.AddTooarkOpenTelemetry(builder.Configuration);

// ❌ A fonte depois do registro: os logs já foram montados sem a credencial, e a aplicação não sobe, com
// Options.Observability.RegistrationOnly;Otlp.Headers
// builder.Services.AddTooarkOpenTelemetry(builder.Configuration);
// builder.Configuration.AddTooarkSecretsAws();
```

A variável de ambiente `Observability__Otlp__Headers` também chega à seção antes do registro, porque o host lê as
variáveis de ambiente ao montar a configuração.

O endpoint e os cabeçalhos OTLP finais são conferidos no início da aplicação (`ValidateOnStart`). Sem host, como numa
aplicação de console que monta o `ServiceProvider` por conta própria, a falha chega quando o provedor do sinal é
montado. Para receber a falha logo depois de montar o container, chame
`provider.GetService<IStartupValidator>()?.Validate()`. O valor conferido vale até a aplicação reiniciar: a recarga da
seção não chega ao `IOptions<ObservabilityOptions>`, ao `IOptionsMonitor<ObservabilityOptions>` nem aos provedores, e
não é conferida. Na 5.0.0 o `IOptionsMonitor<ObservabilityOptions>` acompanhava a recarga, sem chegar aos provedores
já montados.

---

## 📊 Opções de Configuração

Cada tabela traz o padrão do Tooark e para que serve a opção; logo abaixo, o efeito na prática das opções que
pedem mais explicação. As listas (`IgnorePaths`, `SensitiveRequestHeaders`, `AdditionalSources`,
`AdditionalMeters`) informadas no `appsettings.json` **somam-se** aos padrões, e não os substituem. Para trocar uma
lista inteira, atribua o array pela sobrecarga com `Action<ObservabilityOptions>`.

A seção `Observability` é lida com a
[configuração estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita), no
registro e mesmo com `Enabled: false`: uma chave que o pacote não conhece, como
`"Tracing": { "SampligRatio": 0.1 }`, impede a aplicação de subir, com
`Options.Configuration.UnknownKey;Observability;SampligRatio` (`InternalServerErrorException`).
`"Tooark": { "StrictConfiguration": false }` desliga a conferência.

### ObservabilityOptions

| Propriedade                       | Tipo                      | Padrão  | Para que serve                                                                               |
| --------------------------------- | ------------------------- | ------- | -------------------------------------------------------------------------------------------- |
| `Enabled`                         | bool                      | `true`  | Liga o OpenTelemetry na aplicação; com `false`, nenhum sinal é coletado                      |
| `ServiceName`                     | string?                   | `null`  | Nome do serviço (`service.name`); ordem de resolução na seção Resource                       |
| `ServiceVersion`                  | string?                   | `null`  | Versão do serviço (`service.version`); ordem de resolução na seção Resource                  |
| `ServiceInstanceId`               | string?                   | `null`  | Identificador da réplica (`service.instance.id`); ordem de resolução na seção Resource       |
| `ResourceAttributes`              | Dictionary<string,string> | `{}`    | Atributos extras do Resource (nuvem, região, cluster), somados ao `OTEL_RESOURCE_ATTRIBUTES` |
| `AllowSensitiveData`              | bool                      | `false` | Desliga a sanitização dos spans feita pelo Tooark                                            |
| `UseConsoleExporterInDevelopment` | bool                      | `true`  | Em desenvolvimento, escreve no console os sinais que não vão para o OTLP                     |
| `Tracing`                         | TracingOptions            | (novo)  | Configurações de rastreamento                                                                |
| `Metrics`                         | MetricsOptions            | (novo)  | Configurações de métricas                                                                    |
| `Logging`                         | LoggingOptions            | (novo)  | Configurações de logging                                                                     |
| `Otlp`                            | OtlpOptions               | (novo)  | Exportador OTLP compartilhado pelos três sinais                                              |

- **`Enabled`**: com `false`, nenhum provedor de traces, métricas ou logs é registrado, qualquer que seja o valor
  das demais opções. O `TooarkInstrumentation` continua registrado, e o código que cria spans e métricas por ele
  funciona sem nada ser coletado.
- **`AllowSensitiveData`**: com `true`, as opções de `Tracing.DataSensitive` deixam de valer: a query string fica nos
  spans e os cabeçalhos sensíveis não são marcados. Os valores da query continuam mascarados pela própria
  instrumentação do OpenTelemetry (`?token=Redacted`), a menos que a aplicação desligue esse mascaramento pelas
  variáveis `OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION` e
  `OTEL_DOTNET_EXPERIMENTAL_HTTPCLIENT_DISABLE_URL_QUERY_REDACTION`. Não afeta os logs, que o Tooark nunca sanitiza.
- **`UseConsoleExporterInDevelopment`**: vale com o ambiente (`ASPNETCORE_ENVIRONMENT` ou `DOTNET_ENVIRONMENT`) em
  `Development` ou `Dev`, sinal a sinal: o sinal com o OTLP desligado vai para o console, e o com o OTLP ligado não
  vai. Em outros ambientes, nada é escrito no console.

Depois do registro, o `IOptions<ObservabilityOptions>` do container carrega os valores resolvidos:
`ServiceName`, `ServiceVersion`, `Tracing.ActivitySourceName` e `Metrics.MeterName` deixam de ser `null` ou o
padrão puro quando foram inferidos.

Além das opções vinculáveis por `appsettings.json`, `ObservabilityOptions` expõe quatro callbacks que só podem
ser definidos programaticamente, pela sobrecarga com `Action<ObservabilityOptions>`. Cada um roda depois da
configuração do Tooark:

| Callback            | Tipo                                  | Uso                                                                       |
| ------------------- | ------------------------------------- | ------------------------------------------------------------------------- |
| `ConfigureTracing`  | `Action<TracerProviderBuilder>?`      | Instrumentações, processadores e exportadores extras de trace             |
| `ConfigureMetrics`  | `Action<MeterProviderBuilder>?`       | Instrumentações, views e readers extras de métricas                       |
| `ConfigureLogging`  | `Action<OpenTelemetryLoggerOptions>?` | Processadores e exportadores extras de log                                |
| `ConfigureResource` | `Action<ResourceBuilder>?`            | Detectores de recurso (nuvem, contêiner); roda por último, após os demais |

### TracingOptions

| Propriedade          | Tipo                 | Padrão                    | Para que serve                                                                                                             |
| -------------------- | -------------------- | ------------------------- | -------------------------------------------------------------------------------------------------------------------------- |
| `Enabled`            | bool                 | `true`                    | Liga o tracing; métricas e logs não são afetados                                                                           |
| `SamplingRatio`      | double               | `1.0`                     | Fração dos traces **novos** que é gravada (0.0 a 1.0)                                                                      |
| `IgnorePathPrefix`   | string?              | `null`                    | Caminho base colocado antes de cada item de `IgnorePaths`                                                                  |
| `IgnorePaths`        | string[]             | sondas, telemetria, robôs | Caminhos das requisições recebidas que não geram span                                                                      |
| `ActivitySourceName` | string               | `Tooark`                  | ActivitySource principal; deixado no padrão, vira o nome do serviço, com `Tooark` como fallback e sempre registrado também |
| `AdditionalSources`  | string[]             | `[]`                      | Outras ActivitySources coletadas; span de fonte não registrada não é gravado                                               |
| `DataSensitive`      | DataSensitiveOptions | (padrões)                 | Query string e cabeçalhos sensíveis nos spans                                                                              |
| `Otlp`               | OtlpOverrideOptions? | `null`                    | Ajustes do OTLP só para os traces                                                                                          |

- **`SamplingRatio`**: decide só os traces que começam nesta aplicação. Uma requisição que chega com `traceparent`
  segue a decisão de quem chamou: se o chamador gravou, esta aplicação grava; se não gravou, esta também não grava,
  qualquer que seja a taxa. Com `0.25`, cerca de um em cada quatro traces novos é gravado, escolhido pelo TraceId;
  com `0.0`, nenhum trace novo é gravado, mas os que chegam marcados como gravados continuam. Valores fora da faixa
  viram `0.0` ou `1.0`.
- **`IgnorePaths`**: tira do tracing as chamadas de infraestrutura, que são frequentes e não dizem nada sobre o uso
  da aplicação. Vale só para as requisições recebidas pelo ASP.NET Core; métricas e logs dessas requisições
  continuam. A comparação é **por segmento inteiro**, sem diferenciar maiúsculas de minúsculas: `/health` ignora
  `/health`, `/health/` e `/health/live`, mas não `/healthcare`. Entradas em branco são descartadas. Padrão:
  - sondas de saúde: `/health`, `/healthz`, `/livez`, `/ready`, `/readyz`, `/alive` e `/ping`;
  - coleta de telemetria: `/metrics`, `/traces` e `/logs`;
  - arquivos pedidos por navegadores e robôs: `/favicon.ico` e `/robots.txt`.

  Se a aplicação tem uma rota de negócio com um desses nomes (`/logs`, por exemplo), troque a lista inteira por
  código: pelo `appsettings.json` os itens só se somam.

- **`IgnorePathPrefix`**: para aplicações publicadas sob um caminho base. Com `"/api"`, o `/health` da lista passa a
  ignorar `/api/health`, e o `/health` sem o prefixo volta a ser rastreado. `"api/"` e `"/api"` têm o mesmo efeito.

### DataSensitiveOptions (Tracing)

| Propriedade               | Tipo     | Padrão                        | Para que serve                                                     |
| ------------------------- | -------- | ----------------------------- | ------------------------------------------------------------------ |
| `HideQueryParameters`     | bool     | `true`                        | Tira a query string (nomes e valores) dos atributos dos spans      |
| `HideHeaders`             | bool     | `true`                        | Marca nos spans a presença dos cabeçalhos sensíveis, sem o valor   |
| `SensitiveRequestHeaders` | string[] | credenciais e tokens (abaixo) | Cabeçalhos de requisição tratados como sensíveis por `HideHeaders` |

As três valem para os spans das requisições recebidas (ASP.NET Core) e das enviadas (HttpClient). Não valem para
logs nem para métricas.

- **`HideQueryParameters`**: com `true`, o atributo `url.query` sai dos spans das requisições recebidas e a query
  sai do `url.full` das enviadas; o `http.target` legado, quando presente com query, é reescrito só com o caminho
  (`/api/users?token=xxx` → `/api/users`). Com `false`, a query fica, com os nomes dos parâmetros e os valores
  mascarados pela instrumentação do OpenTelemetry (veja `AllowSensitiveData`).
- **`HideHeaders`**: com `true`, para cada cabeçalho da lista presente na requisição, o span recebe
  `http.request.header.{nome}` com o valor `[REDACTED]`, para saber pelo trace que a chamada levava credencial sem
  expô-la. Com `false`, nada é gravado sobre esses cabeçalhos. O Tooark nunca copia o valor de um cabeçalho para o
  span.
- **`SensitiveRequestHeaders`**: comparados sem diferenciar maiúsculas de minúsculas. Só cabeçalhos de requisição
  são conferidos; os de resposta, como `set-cookie`, não entram. Padrão:
  - `authorization`, `proxy-authorization` e `cookie`;
  - `x-api-key`, `api-key` e `apikey`;
  - `x-auth-token` e `x-access-token`;
  - `x-csrf-token` e `x-xsrf-token` (tokens antifalsificação);
  - `x-functions-key` e `ocp-apim-subscription-key` (Azure Functions e API Management);
  - `x-ms-token-aad-access-token` e `x-ms-token-aad-id-token` (autenticação do Azure App Service) e `x-azure-access-token`;
  - `x-amz-security-token`, `x-amzn-oidc-accesstoken` e `x-amzn-oidc-data` (AWS e autenticação do Application Load Balancer);
  - `x-goog-api-key`, `x-goog-iap-jwt-assertion` e `x-google-oauth-access-token` (Google Cloud e Identity-Aware Proxy);
  - `x-vault-token` (HashiCorp Vault, usado pelo `Tooark.Secrets.Vault`).

### MetricsOptions

| Propriedade                  | Tipo                 | Padrão   | Para que serve                                                                                                    |
| ---------------------------- | -------------------- | -------- | ----------------------------------------------------------------------------------------------------------------- |
| `Enabled`                    | bool                 | `true`   | Liga a coleta de métricas; traces e logs não são afetados                                                         |
| `ExportIntervalMilliseconds` | int?                 | `null`   | Intervalo entre envios pelo OTLP: 60000, ou 5000 com `ServerlessOptimized`                                        |
| `RuntimeMetricsEnabled`      | bool                 | `true`   | Métricas do runtime .NET: coletas de lixo, memória gerenciada, thread pool, JIT, exceções e locks                 |
| `ProcessMetricsEnabled`      | bool                 | `true`   | Métricas do processo vistas pelo sistema operacional: CPU, memória e threads                                      |
| `MeterName`                  | string               | `Tooark` | Meter principal; deixado no padrão, vira o nome do serviço, com `Tooark` como fallback e sempre registrado também |
| `AdditionalMeters`           | string[]             | `[]`     | Outros Meters coletados; métrica de Meter não registrado não é coletada                                           |
| `Otlp`                       | OtlpOverrideOptions? | `null`   | Ajustes do OTLP só para as métricas                                                                               |

- **`ExportIntervalMilliseconds`**: a cada intervalo, o valor acumulado de cada métrica é lido e enviado. Menor
  deixa os painéis mais próximos do tempo real e reduz o que se perde num encerramento sem aviso, com mais envios.
  Valores menores ou iguais a zero aplicam o padrão. As opções de `Otlp:Batch` não valem para as métricas.
- **`RuntimeMetricsEnabled`** e **`ProcessMetricsEnabled`**: desligue para reduzir o volume de séries no backend,
  por exemplo quando a plataforma (Kubernetes, ECS, Cloud Run) já mede o contêiner.

### LoggingOptions

| Propriedade               | Tipo                 | Padrão | Para que serve                                                      |
| ------------------------- | -------------------- | ------ | ------------------------------------------------------------------- |
| `Enabled`                 | bool                 | `true` | Envia os logs do `ILogger` pelo OpenTelemetry, com TraceId e SpanId |
| `IncludeFormattedMessage` | bool                 | `true` | Corpo do log com a mensagem já montada, com os valores no texto     |
| `IncludeScopes`           | bool                 | `true` | Inclui nos logs os valores dos escopos abertos com `BeginScope`     |
| `ParseStateValues`        | bool                 | `true` | `LogRecord.State` sempre nulo, com os valores só nos atributos      |
| `Otlp`                    | OtlpOverrideOptions? | `null` | Ajustes do OTLP só para os logs                                     |

- **`Enabled`**: o OpenTelemetry entra como mais um provedor do `ILogger`; os demais provedores continuam. Os
  filtros de nível da seção `Logging` valem nos dois casos.
- **`IncludeFormattedMessage`**: para `logger.LogInformation("Pedido {PedidoId} do cliente {Cliente}", 7, "Ana")`,
  com `true` o corpo é `Pedido 7 do cliente Ana` e o modelo vai no atributo `{OriginalFormat}`; com `false`, o corpo
  é o modelo. Nos dois casos `PedidoId` e `Cliente` vão como atributos: desligar não esconde dados sensíveis.
  Desligue quando a ferramenta de logs agrupa pelo corpo.
- **`IncludeScopes`**: cada log de uma requisição leva `RequestId`, `RequestPath`, `ConnectionId`, `TraceId`,
  `SpanId`, `ParentId` e os escopos da aplicação, para filtrar todos os logs de uma requisição ou de um pedido. Aumenta
  o tamanho de cada log. No OTLP, um escopo de texto puro (`BeginScope("pedido 7")`) não é enviado: use pares
  chave/valor, com chaves que não se repetem entre escopos aninhados.
- **`ParseStateValues`**: os atributos exportados são os mesmos nos dois valores. Com `false`, `LogRecord.State`
  guarda o objeto passado ao `ILogger`. Só mude se um processador seu lê `LogRecord.State`.

O conteúdo dos logs não passa pela sanitização de `DataSensitiveOptions`: não registre segredos nas mensagens nem
nos escopos.

### OtlpOptions

| Propriedade           | Tipo             | Padrão    | Para que serve                                                          |
| --------------------- | ---------------- | --------- | ----------------------------------------------------------------------- |
| `Enabled`             | bool             | `false`   | Liga o envio de traces, métricas e logs para um coletor OTLP            |
| `Endpoint`            | string?          | `null`    | Endereço do coletor; obrigatório com `Enabled`                          |
| `Protocol`            | EProtocolOtlp    | `grpc`    | `grpc` (porta 4317) ou `http` (porta 4318, corpo em protobuf)           |
| `ExportProcessorType` | EProcessorType   | `batch`   | `batch` (fila e envio em segundo plano) ou `simple` (envio item a item) |
| `ServerlessOptimized` | bool             | `false`   | Envia com mais frequência, para perder menos num encerramento abrupto   |
| `Headers`             | string?          | `null`    | Cabeçalhos de cada envio, em geral a credencial do provedor             |
| `Batch`               | OtlpBatchOptions | (padrões) | Fila, lote e tempo limite do envio em lote                              |

- **`Endpoint`**: é o que vale; a variável `OTEL_EXPORTER_OTLP_ENDPOINT` não é lida pelo Tooark. Um endereço ausente
  ou que não é uma URL absoluta impede a aplicação de subir (`Options.Otlp.Endpoint.Invalid`), conferido no início com
  as opções finais. Os logs usam o endereço do registro: sem ele, falham com
  `Options.Observability.RegistrationOnly;Otlp.Endpoint` (veja [De onde vêm as opções](#de-onde-vêm-as-opções)).
- **`ExportProcessorType`**: com `batch`, a requisição da aplicação não espera o envio. Com `simple`, cada span ou
  log é enviado assim que termina, na thread que o terminou, que espera a resposta do coletor: serve para depuração e
  deixa as requisições mais lentas em produção. Vale para traces e logs; as métricas seguem o próprio intervalo.
- **`ServerlessOptimized`**: para plataformas que encerram ou congelam a instância sem esperar o envio. Os valores
  aplicados estão em [Ambientes Serverless](#-ambientes-serverless).
- **`Headers`**: formato `chave1=valor1,chave2=valor2`. Cada par é separado no primeiro `=`, então o valor pode ter
  `=`, como o preenchimento de um Base64 (`Authorization=Basic dXNlcjpzZW5oYQ==`). Os nomes aceitam letras,
  números, `.`, `_` e `-`; um par sem nome ou sem valor, ou com quebra de linha, impede a aplicação de subir. Guarde o
  valor num cofre de segredos ou numa variável de ambiente.

**Protocolo HTTP e o caminho do sinal.** Com `"Protocol": "http"`, cada sinal é enviado para o seu caminho: `/v1/traces`, `/v1/metrics` e `/v1/logs`. Informe só o endereço do coletor (`http://otel-collector:4318`) ou a URL base do provedor (`https://.../otlp`), no OTLP global ou no de um sinal: o pacote acrescenta o caminho. Um endereço que já termina em um desses caminhos é usado como está. No gRPC o endereço nunca é alterado.

`http/protobuf`, como o OpenTelemetry escreve, é aceito como `http`. Um valor que não existe em `Protocol` ou em `ExportProcessorType` impede a aplicação de subir, com `Invalid.Parameter;{valor}`.

### OtlpBatchOptions

Valem para traces e logs com `ExportProcessorType` `batch`. Os spans e os logs entram numa fila em memória, e uma
thread de fundo os envia em lotes.

| Propriedade                   | Tipo | Padrão  | Para que serve                                                                  |
| ----------------------------- | ---- | ------- | ------------------------------------------------------------------------------- |
| `MaxQueueSize`                | int  | `2048`  | Quantos itens podem esperar na fila; com a fila cheia, os novos são descartados |
| `MaxExportBatchSize`          | int  | `512`   | Quantos itens vão, no máximo, em cada envio (limitado a `MaxQueueSize`)         |
| `ScheduledDelayMilliseconds`  | int  | `5000`  | Intervalo entre dois envios; a fila também sai quando junta um lote cheio       |
| `ExporterTimeoutMilliseconds` | int  | `10000` | Tempo máximo de cada envio ao coletor                                           |

- **`MaxQueueSize`**: a fila enche quando o coletor está lento ou fora do ar. Os itens novos são descartados até
  abrir espaço; a aplicação não espera nem falha. Aumente para absorver picos, ao custo de mais memória.
- **`ScheduledDelayMilliseconds`**: menor faz os dados aparecerem antes no backend e reduz o que se perde num
  encerramento abrupto, com mais envios. Zero ou um valor negativo aplica o padrão, porque o processador em lote precisa
  de ao menos 1 milissegundo.
- **`ExporterTimeoutMilliseconds`**: passado esse tempo, o envio é cancelado e conta como falha, e os itens daquele
  lote não são reenviados. O tempo inclui montar o lote e esperar a resposta do coletor. Aumente para um coletor
  distante ou lento; diminua para a thread de envio não ficar presa quando o coletor não responde.

Valores menores ou iguais a zero aplicam o padrão. Com `ServerlessOptimized`, os campos não informados seguem os
valores serverless.

### OtlpOverrideOptions e OtlpBatchOverrideOptions

Usadas em `Tracing:Otlp`, `Metrics:Otlp` e `Logging:Otlp`. Possuem os mesmos campos de `OtlpOptions` e `OtlpBatchOptions`, porém todos anuláveis: campos não informados (`null`) herdam o valor do OTLP global; campos informados sobrescrevem o global, mesmo quando iguais aos defaults (ex: `Enabled: false` desabilita o OTLP apenas naquele sinal).

---

## 🎯 Comportamento Padrão

### Resource (Identificação do Serviço)

O OpenTelemetry usa Resource para identificar a origem dos dados de telemetria. Cada valor vem da primeira fonte
preenchida na linha; valores vazios ou só com espaços passam para a próxima:

| Atributo                      | Fonte                                                                                                                                                         |
| ----------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `service.name`                | `ServiceName` → `OTEL_SERVICE_NAME` → nome do assembly de entrada → `"unknown_service"`                                                                       |
| `service.version`             | `ServiceVersion` → `service.version` em `OTEL_RESOURCE_ATTRIBUTES` → `AssemblyInformationalVersion` sem o `+commit` → `AssemblyVersion` → `"unknown_version"` |
| `service.instance.id`         | `ServiceInstanceId` → `OTEL_SERVICE_INSTANCE_ID` → `Guid.NewGuid()`                                                                                           |
| `deployment.environment.name` | `ASPNETCORE_ENVIRONMENT` → `DOTNET_ENVIRONMENT` (do `IConfiguration`, depois das variáveis do processo) → `"unknown_environment"`                             |
| `deployment.environment`      | Mesmo valor acima (chave legada, mantida para compatibilidade)                                                                                                |
| `host.name`                   | `Environment.MachineName`                                                                                                                                     |
| `process.pid`                 | `Environment.ProcessId`, como número                                                                                                                          |
| `process.runtime.*`           | Informações do runtime .NET                                                                                                                                   |

A versão informacional é o `<Version>` do projeto (`2.3.0`, `2.3.0-beta.1`); o sufixo `+<commit>` que o SDK
anexa é descartado. Sem `<Version>`, o padrão do SDK resulta em `1.0.0`.

> **Mudou na 4.8.0**: o `service.version` era lido da `AssemblyVersion` de quatro partes (`2.3.0.0`) e agora
> vem da versão informacional (`2.3.0`); o `process.pid` era texto e agora é número; e a `OTEL_SERVICE_NAME`
> era sobrescrita pelo nome do assembly e agora vence sobre ele. Revise filtros de dashboard que dependam dos
> valores antigos.

#### Atributos do ambiente (`OTEL_*`)

As variáveis de Resource `OTEL_SERVICE_NAME`, `OTEL_SERVICE_INSTANCE_ID` e `OTEL_RESOURCE_ATTRIBUTES` são
respeitadas sem nenhum código. A `OTEL_RESOURCE_ATTRIBUTES` recebe uma lista
`chave=valor` separada por vírgula e coloca cada par no Resource de traces, métricas e logs:

```bash
OTEL_SERVICE_NAME=orders-api
OTEL_RESOURCE_ATTRIBUTES=cloud.provider=aws,cloud.region=us-east-1,k8s.cluster.name=cluster-a,tenant.id=tenant-123
```

Quando a mesma chave também está em `Observability:ResourceAttributes`, o valor do `appsettings.json` vence.
Prefira as chaves das [convenções semânticas do OpenTelemetry](https://opentelemetry.io/docs/specs/semconv/resource/)
(`cloud.provider`, `cloud.region`, `k8s.cluster.name`): os backends as reconhecem, ao contrário de chaves
livres. Um valor que muda a cada requisição, como o tenant em um deploy multi-tenant, não é atributo de
Resource — vai no span ou no Baggage.

#### Detectores de recurso (`ConfigureResource`)

A detecção automática de metadados de nuvem, contêiner e host fica nos pacotes **contrib** do OpenTelemetry
(`OpenTelemetry.Resources.AWS`, `.Azure`, `.Gcp`, `.Container`, `.Host`, `.Process`). Eles consultam o serviço
de metadados da nuvem na inicialização, e alguns ainda estão em beta, então **não** são dependências do
`Tooark.Observability`. Instale só os que quiser e ligue-os pelo callback `ConfigureResource`, que roda por
último, depois dos atributos do Tooark e de `ResourceAttributes`:

```csharp
// dotnet add package OpenTelemetry.Resources.AWS
// dotnet add package OpenTelemetry.Resources.Container
builder.Services.AddTooarkOpenTelemetry(builder.Configuration, options =>
{
    options.ConfigureResource = resource => resource
        .AddAWSECSDetector()       // OpenTelemetry.Resources.AWS
        .AddContainerDetector();   // OpenTelemetry.Resources.Container
});
```

O callback é opcional: o Tooark funciona igual sem ele e não depende desses pacotes. Os nomes dos métodos dos
detectores variam entre as versões dos pacotes contrib, então confira na versão instalada. O Tooark não garante
que os atributos adicionados por detectores de terceiros sejam aplicados — isso depende da versão do pacote e do
ambiente em que a aplicação roda (um detector fora da sua nuvem não adiciona nada).

### Tracing

Quando habilitado (`Tracing.Enabled = true`):

- **Fontes**: o `ActivitySource` nomeado por `ActivitySourceName` (o nome do serviço quando o padrão é mantido)
  mais `Tooark`, sempre registrado, mais `AdditionalSources`. Um span de uma fonte não registrada é descartado
  em silêncio.
- **ASP.NET Core Instrumentation**: captura automaticamente traces de requisições HTTP de entrada
- **HTTP Client Instrumentation**: captura traces de requisições HTTP de saída (HttpClient)
- **Caminhos ignorados**: as requisições recebidas em `IgnorePaths` não geram span. A comparação é por segmento
  inteiro: `/health` ignora `/health/live`, mas não `/healthcare`. A lista padrão está em `TracingOptions`.
- **RecordException**: exceções são registradas automaticamente nos spans
- **Amostragem**: `SamplingRatio` decide a fração dos traces que começam nesta aplicação; uma requisição que chega
  com `traceparent` segue a decisão de quem chamou.

### Sanitização de Dados Sensíveis

Quando `AllowSensitiveData = false` (padrão):

- **Query string**: removida dos atributos das convenções semânticas atuais — `url.query` (ASP.NET Core) e `url.full` (HttpClient); o atributo legado `http.target` é reescrito quando presente com query (ex: `/api/users?token=xxx` → `/api/users`)
- **Cabeçalhos sensíveis**: o span recebe `http.request.header.{nome}` com `[REDACTED]` para cada cabeçalho da lista presente na requisição; o valor nunca é copiado

Com `AllowSensitiveData = true`, as opções de `Tracing.DataSensitive` deixam de valer. A sanitização vale só para os spans: o conteúdo dos logs não é mascarado.

### Metrics

Quando habilitado (`Metrics.Enabled = true`):

- **Medidores**: o `Meter` nomeado por `MeterName` (o nome do serviço quando o padrão é mantido) mais `Tooark`,
  sempre registrado, mais `AdditionalMeters`. Uma medição de um medidor não registrado é descartada em silêncio.
- **ASP.NET Core Instrumentation**: métricas de requisições HTTP de entrada
- **HTTP Client Instrumentation**: métricas de chamadas HTTP de saída
- **Runtime Instrumentation**: métricas do runtime .NET (GC, threads, etc.) quando `RuntimeMetricsEnabled = true`
- **Process Instrumentation**: métricas de processo (CPU, memória) quando `ProcessMetricsEnabled = true`
- **Intervalo de exportação**: métricas são exportadas via OTLP a cada `ExportIntervalMilliseconds` (padrão: 60s; 5s quando o OTLP efetivo tem `ServerlessOptimized` habilitado)

### Logging

Quando habilitado (`Logging.Enabled = true`):

- Integra com `Microsoft.Extensions.Logging`
- Exporta logs via OTLP junto com traces e metrics
- Correlaciona automaticamente logs com traces (TraceId/SpanId)

### Exportadores

| Exportador  | Ativação                                                                                      | Tipo |
| ----------- | --------------------------------------------------------------------------------------------- | ---- |
| **OTLP**    | `Otlp.Enabled = true` + `Otlp.Endpoint` configurado, no global ou no sinal                    | Push |
| **Console** | Ambiente `Development` ou `Dev` + `UseConsoleExporterInDevelopment` + OTLP do sinal desligado | Push |

> **Nota**: Este pacote **não expõe endpoints HTTP** para coleta de métricas (como `/metrics` do Prometheus). Usa apenas o modelo **push** via OTLP.

---

## 🔌 Integração com Coletores

### OpenTelemetry Collector (gRPC)

```json
{
  "Observability": {
    "ServiceName": "MeuServico",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4317",
      "Protocol": "grpc"
    }
  }
}
```

### OpenTelemetry Collector (HTTP)

```json
{
  "Observability": {
    "ServiceName": "MeuServico",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4318",
      "Protocol": "http"
    }
  }
}
```

### Jaeger

```json
{
  "Observability": {
    "ServiceName": "MeuServico",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://jaeger:4317",
      "Protocol": "grpc"
    }
  }
}
```

### Grafana Cloud / Tempo

```json
{
  "Observability": {
    "ServiceName": "MeuServico",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "https://otlp-gateway-prod-us-central-0.grafana.net/otlp",
      "Protocol": "http",
      "Headers": "Authorization=Basic <base64-encoded-credentials>"
    }
  }
}
```

### Azure Monitor / Application Insights

Para Azure Monitor, use o pacote `Azure.Monitor.OpenTelemetry.Exporter` e configure via callback:

```csharp
builder.Services.AddTooarkOpenTelemetry(builder.Configuration, options =>
{
    options.ConfigureTracing = builder =>
    {
        builder.AddAzureMonitorTraceExporter(o =>
        {
            o.ConnectionString = "<connection-string>";
        });
    };

    options.ConfigureMetrics = builder =>
    {
        builder.AddAzureMonitorMetricExporter(o =>
        {
            o.ConnectionString = "<connection-string>";
        });
    };
});
```

---

## 🚀 Ambientes Serverless

Containers serverless podem ser desligados a qualquer momento (scale-to-zero), causando **perda de dados de telemetria** se o shutdown acontecer antes do flush do buffer.

### ServerlessOptimized

Otimiza automaticamente as configurações de batch para minimizar perda de dados:

| Parâmetro                              | Valor Padrão | Valor Serverless | Impacto                                 |
| -------------------------------------- | ------------ | ---------------- | --------------------------------------- |
| `ScheduledDelayMilliseconds`           | 5000ms       | 1000ms           | Flush a cada 1 segundo                  |
| `MaxExportBatchSize`                   | 512          | 128              | Lotes menores, envios mais frequentes   |
| `MaxQueueSize`                         | 2048         | 512              | Menos dados em risco de perda           |
| `Metrics.ExportIntervalMilliseconds`\* | 60000ms      | 5000ms           | Métricas exportadas com mais frequência |

\* Métricas usam um reader periódico (não o processador Batch); o intervalo serverless só é aplicado quando `Metrics.ExportIntervalMilliseconds` não foi informado.

Os valores serverless são aplicados apenas aos campos de batch **não customizados**: qualquer valor definido explicitamente pelo usuário é mantido, mesmo que seja igual ao default padrão.

### Recomendações por Ambiente

| Cenário                                   | Configuração Recomendada              |
| ----------------------------------------- | ------------------------------------- |
| Servidores tradicionais (VMs, bare metal) | Padrão (`ServerlessOptimized: false`) |
| Kubernetes com pods persistentes          | Padrão (`ServerlessOptimized: false`) |
| AWS ECS (Fargate ou EC2)                  | `ServerlessOptimized: true`           |
| GCP Cloud Run                             | `ServerlessOptimized: true`           |
| Azure Container Apps                      | `ServerlessOptimized: true`           |
| AWS Lambda                                | `ExportProcessorType: simple`         |
| GCP Cloud Functions                       | `ExportProcessorType: simple`         |
| Azure Functions                           | `ExportProcessorType: simple`         |

### Graceful Shutdown

O OpenTelemetry SDK faz `ForceFlush` automaticamente durante o shutdown. Configure tempo suficiente:

- **AWS ECS**: `stopTimeout` no task definition (padrão: 30s)
- **GCP Cloud Run**: `terminationGracePeriodSeconds` (padrão: 10s)
- **Kubernetes**: `terminationGracePeriodSeconds` no Pod spec

---

## 📝 Exemplos de Uso

### Exemplo Completo com API

```csharp
using Tooark.Observability.Injections;

var builder = WebApplication.CreateBuilder(args);

// Configura serviços
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Configura OpenTelemetry
builder.Services.AddTooarkOpenTelemetry(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
```

Com `appsettings.json`:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Observability": {
    "ServiceName": "MinhaAPI",
    "ServiceVersion": "1.0.0",
    "Otlp": {
      "Enabled": true,
      "Endpoint": "http://otel-collector:4317"
    }
  }
}
```

### Criando Traces Customizados

Injete `TooarkInstrumentation`: o `ActivitySource` dele já está registrado com o nome resolvido (o nome do
serviço, `orders-api` por exemplo), então os spans aparecem no backend sob o serviço, e não sob `Tooark`, e a
aplicação nunca repete a string:

```csharp
using System.Diagnostics;
using Tooark.Observability;

public class PedidoService
{
    private readonly ActivitySource _activitySource;

    public PedidoService(TooarkInstrumentation telemetry)
    {
        _activitySource = telemetry.ActivitySource;   // nome: "orders-api"
    }

    public async Task ProcessarPedido(int pedidoId)
    {
        using var activity = _activitySource.StartActivity("ProcessarPedido");
        activity?.SetTag("pedido.id", pedidoId);

        try
        {
            // Lógica de processamento...
            activity?.SetTag("pedido.status", "sucesso");
        }
        catch (Exception ex)
        {
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.AddException(ex);
            throw;
        }
    }
}
```

Um `new ActivitySource("Tooark")` estático, como nas versões anteriores, continua funcionando: a fonte `Tooark`
está sempre registrada. Uma fonte estática com qualquer outro nome precisa constar em `Tracing.AdditionalSources`,
ou os spans dela são descartados sem nenhum erro.

### Criando Métricas Customizadas

O mesmo singleton expõe o `Meter`, registrado com o `MeterName` resolvido:

```csharp
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Tooark.Observability;

public class PedidoService
{
    private readonly Counter<long> _pedidosProcessados;
    private readonly Histogram<double> _tempoProcessamento;

    public PedidoService(TooarkInstrumentation telemetry)
    {
        _pedidosProcessados = telemetry.Meter.CreateCounter<long>("pedidos.processados");
        _tempoProcessamento = telemetry.Meter.CreateHistogram<double>("pedidos.tempo_ms");
    }

    public async Task ProcessarPedido(int pedidoId)
    {
        var sw = Stopwatch.StartNew();

        // Lógica de processamento...

        sw.Stop();
        _pedidosProcessados.Add(1, new KeyValuePair<string, object?>("tipo", "novo"));
        _tempoProcessamento.Record(sw.ElapsedMilliseconds);
    }
}
```

Os instrumentos são criados uma vez por nome de medidor, então mantenha-os em campos de um singleton ou crie-os no
construtor, como acima, em vez de a cada chamada. Um `new Meter("Tooark")` estático também continua funcionando.

---

## 📋 Dependências

| Pacote                                                                  | Versão      | Descrição                               |
| ----------------------------------------------------------------------- | ----------- | --------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) | 5.x         | Exceções customizadas                   |
| `Microsoft.AspNetCore.App` (referência de framework)                    | 10.x        | Framework compartilhado do ASP.NET Core |
| `OpenTelemetry`                                                         | 1.21.x      | SDK base do OpenTelemetry               |
| `OpenTelemetry.Exporter.Console`                                        | 1.21.x      | Exporter para console (desenvolvimento) |
| `OpenTelemetry.Exporter.OpenTelemetryProtocol`                          | 1.21.x      | Exporter OTLP (gRPC/HTTP)               |
| `OpenTelemetry.Extensions.Hosting`                                      | 1.21.x      | Integração com Host do .NET             |
| `OpenTelemetry.Instrumentation.AspNetCore`                              | 1.21.x      | Instrumentação automática ASP.NET Core  |
| `OpenTelemetry.Instrumentation.Http`                                    | 1.21.x      | Instrumentação automática HttpClient    |
| `OpenTelemetry.Instrumentation.Process`                                 | 1.21.0-rc.1 | Instrumentação automática Process       |
| `OpenTelemetry.Instrumentation.Runtime`                                 | 1.21.x      | Métricas do runtime .NET                |

> O `OpenTelemetry.Instrumentation.Process` só é publicado como pré-lançamento (`rc`) pelo projeto
> OpenTelemetry. Este pacote fixa o `rc` correspondente à linha do OpenTelemetry em uso, e por isso o NuGet
> mostra uma dependência pré-lançamento num pacote estável (aviso `NU5104`). É a única dependência
> pré-lançamento da família Tooark.

---

## ⚠️ Observações Importantes

1. **Lifecycle gerenciado pelo host**: O OpenTelemetry é registrado via `services.AddOpenTelemetry()`, garantindo gerenciamento correto de `TracerProvider`, `MeterProvider` e shutdown graceful.

2. **Sem quebra silenciosa**: Se nenhum exportador estiver configurado, a aplicação continua funcionando normalmente, apenas sem exportar telemetria.

3. **Console Exporter em Development**: no ambiente `Development` ou `Dev`, com `UseConsoleExporterInDevelopment = true`, cada sinal com o OTLP desligado é escrito no console.

4. **Sem endpoint /metrics**: Este pacote usa modelo **push** (OTLP). Não expõe endpoints HTTP para scraping estilo Prometheus.

5. **Normalização de ResourceAttributes**: Chaves são normalizadas automaticamente: `lowercase`, espaços → `.`, caracteres inválidos → `_`. Os pares de `OTEL_RESOURCE_ATTRIBUTES` também são aplicados; na mesma chave, o `appsettings.json` vence.

6. **Callbacks para customização**: Use `ConfigureTracing`, `ConfigureMetrics` e `ConfigureLogging` para adicionar instrumentações ou configurações avançadas, e `ConfigureResource` para os detectores de recurso dos pacotes contrib.

7. **Nomes da fonte e do medidor**: com `ActivitySourceName` e `MeterName` deixados no padrão, a fonte e o medidor principais recebem o nome do serviço, e `Tooark` segue registrado também. O `TooarkInstrumentation` entrega os dois à aplicação já registrados.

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

# Tooark.Mediator.EntityFrameworkCore

Biblioteca que move a persistência do Entity Framework Core para o pipeline do `Tooark.Mediator`, mantendo os handlers livres de `SaveChanges`.

📖 **Documentação:** [Tooark.Mediator.EntityFrameworkCore no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.mediator.entityframeworkcore.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.EntityFrameworkCore/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Componentes](#-componentes)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Dependências](#-dependências)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📖 Visão Geral

Cada handler de comando termina com `await context.SaveChangesAsync(...)`. Repetida em dezenas de handlers, a linha vira ruído — e esquecê-la produz um comando que "funciona" sem gravar nada.

O pacote registra um behavior no pipeline do `Tooark.Mediator` que persiste as alterações uma única vez, ao final do comando:

- os handlers apenas descrevem as alterações no `DbContext`;
- a persistência ocorre somente quando o pipeline conclui sem exceção (veja
  [Depois de um comando que lança](#depois-de-um-comando-que-lança));
- consultas não passam pela persistência;
- comandos aninhados participam da mesma unidade de trabalho.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Mediator.EntityFrameworkCore
```

---

## ⚙️ Configuração

```csharp
using Tooark.Mediator.EntityFrameworkCore.Injections;
using Tooark.Mediator.Injections;

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddTooarkMediator(typeof(Program).Assembly);
builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>();
```

Com transação explícita, para quando o handler persiste mais de uma vez ou combina o `DbContext` com outro recurso transacional:

```csharp
using Tooark.Mediator.EntityFrameworkCore.Enums;

builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>(EUnitOfWorkStrategy.Transaction);
```

> **Ordem de registro**: o behavior ocupa a posição em que `AddTooarkMediatorUnitOfWork` é chamado, e os
> behaviors do pipeline executam na ordem de registro. Registre a validação **antes** da unidade de
> trabalho — não faz sentido preparar a persistência para em seguida rejeitar a requisição.

---

## 📦 Componentes

### Estratégias de persistência

| Estratégia    | Comportamento                                                                       |
| ------------- | ----------------------------------------------------------------------------------- |
| `SaveChanges` | Persiste ao final do comando, com a transação implícita do Entity Framework Core    |
| `Transaction` | Executa o comando dentro de uma transação explícita, persistindo antes de confirmar |

`SaveChanges` é o padrão e atende o caso comum: uma única chamada a `SaveChangesAsync` já é atômica, pois o Entity Framework Core envolve o lote em uma transação. A transação explícita só é necessária quando há mais de uma persistência no mesmo comando, ou quando o `DbContext` é combinado com outro recurso transacional.

Na estratégia `Transaction`, a transação é aberta dentro da estratégia de resiliência do provedor. Isso evita o erro que ocorre ao abrir transação explícita com retentativa configurada (`EnableRetryOnFailure`), mas implica que a operação pode ser executada mais de uma vez em caso de falha transitória — o handler precisa ser idempotente.

Cada vez que o handler roda de novo, ele começa com o `DbContext` vazio, para ler do banco o estado que o rollback
deixou. A falha ao abrir a conexão acontece antes do handler e mantém o contexto como estava. Por isso, quando o handler
roda de novo:

- a entidade que a aplicação carregou antes do comando deixa de ser rastreada, e a alteração que ela tinha pendente antes
  do comando não é gravada. Faça as duas coisas dentro do handler;
- a conexão pode cair depois de o banco confirmar. O handler que não pode rodar duas vezes confere no banco se o comando
  já foi gravado, por exemplo com uma chave de idempotência.

### Injeção de dependência

- `TooarkDependencyInjection.AddTooarkMediatorUnitOfWork<TContext>(IServiceCollection, EUnitOfWorkStrategy)`

A unidade de trabalho atende um `DbContext` com uma estratégia. Chamar de novo com os mesmos argumentos não muda nada.
Outro contexto falha no registro com `UnitOfWork.ContextConflict;{registrado};{novo}`, e a outra estratégia, com
`UnitOfWork.StrategyConflict;{registrada};{nova}` (`InternalServerErrorException`, 500). Até a v5.0.0, o segundo
contexto era ignorado sem erro, e a outra estratégia empilhava os dois behaviors. Um `IUnitOfWork` próprio, registrado
antes, continua prevalecendo.

### Abstração

- `IUnitOfWork` (`Tooark.Mediator.EntityFrameworkCore.Interfaces`): expõe `SaveChangesAsync` e `ExecuteInTransactionAsync`, sem tipos do Entity Framework, permitindo substituir a implementação em testes.

### Comportamento com comandos aninhados

Um comando despachado de dentro de outro comando participa da unidade de trabalho já iniciada: apenas o comando mais externo persiste. Sem esse controle, o comando interno gravaria no meio da operação do externo, e uma falha posterior deixaria o banco em estado parcial.

### Um comando por vez em cada escopo

O `DbContext` não aceita uso simultâneo e tem um único conjunto de alterações, então a unidade de trabalho aceita um comando por vez em cada escopo. O aninhamento é o da cadeia de chamadas: o comando despachado de dentro de outro, e aguardado por ele, é aninhado. O comando despachado enquanto outro, que não é quem o despachou, ainda está em andamento no mesmo escopo é recusado antes de o handler rodar, com `UnitOfWork.CommandOverlap;{comando}` (`InternalServerErrorException`, 500).

O caso mais comum são os handlers de uma notificação com `ParallelWhenAll` (o padrão), cada um despachando um comando. Até a v5.0.0, o segundo comando era tratado como aninhado: o primeiro a terminar gravava as alterações pela metade do outro, e o que o outro alterasse depois não era gravado, sem erro. Para despachar os comandos, use uma destas saídas:

- `NotifyPublishStrategy = ENotifyStrategy.Sequential`, e os handlers rodam um depois do outro;
- um escopo por comando (`IServiceScopeFactory.CreateScope()`), e cada um tem o próprio `DbContext` e a própria unidade de trabalho.

### Depois de um comando que lança

A exceção impede a gravação do comando, mas não desfaz o que o handler já pôs no `DbContext`: as alterações continuam
pendentes, e o próximo comando que termina bem no mesmo escopo as grava junto com as dele. Quando foi o banco que recusou
a gravação, os comandos seguintes do escopo falham com o mesmo erro.

**Descarte o escopo depois da exceção.** Numa requisição web com um comando, isso já acontece. Onde um escopo atende
vários comandos (um lote com `try/catch` por item, um consumidor de fila, um circuito do Blazor Server), crie um escopo
por comando:

```csharp
foreach (var item in items)
{
  await using var scope = scopeFactory.CreateAsyncScope();
  var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();

  try
  {
    await mediator.SendAsync(new ImportItem(item), cancellationToken);
  }
  catch (TooarkException exception)
  {
    // O escopo sai com o que o comando deixou pendente
    logger.LogWarning(exception, "O item foi recusado");
  }
}
```

### Comportamento com notificações

Notificações não passam pelo pipeline: os handlers delas executam dentro do handler do comando, portanto **antes** da persistência. O que escreverem no `DbContext` é gravado junto, na mesma unidade de trabalho.

---

## 📝 Exemplos de Uso

### Handler sem persistência

```csharp
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Handlers;

public sealed record CreateProduct(string Name) : ICommand<Guid>;

public sealed class CreateProductHandler(AppDbContext context) : ICommandHandler<CreateProduct, Guid>
{
  public Task<Guid> HandleAsync(CreateProduct request, CancellationToken cancellationToken = default)
  {
    var product = new Product(request.Name);

    context.Products.Add(product);

    // Sem SaveChanges: a persistência é responsabilidade do pipeline
    return Task.FromResult(product.Id);
  }
}
```

### Consulta, que não passa pela persistência

```csharp
public sealed record CountProducts : IQuery<int>;

public sealed class CountProductsHandler(AppDbContext context) : IQueryHandler<CountProducts, int>
{
  public Task<int> HandleAsync(CountProducts request, CancellationToken cancellationToken = default)
  {
    return context.Products.CountAsync(cancellationToken);
  }
}
```

O behavior é restrito a `ICommand<TResponse>`, então o container o ignora ao despachar a consulta — sem verificação de tipo em tempo de execução.

### Pipeline completo

```csharp
builder.Services.AddTooarkMediator(typeof(Program).Assembly);
builder.Services.AddTooarkMediatorBehavior(typeof(LoggingBehavior<,>));
builder.Services.AddTooarkMediatorBehavior(typeof(ValidationBehavior<,>));
builder.Services.AddTooarkMediatorUnitOfWork<AppDbContext>();
```

Do mais externo para o mais interno: log, validação, unidade de trabalho e, por último, o handler.

Com o [`Tooark.Mediator.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.Caching/README.pt-BR.md), o `AddTooarkMediatorCaching()` vai
entre a validação e a unidade de trabalho: envolvendo a unidade de trabalho, ele remove as chaves do cache dos comandos
uma vez, depois do commit do comando mais externo, e nunca num rollback.

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão   | Uso                                 |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | -------- | ----------------------------------- |
| [`Tooark.Mediator`](https://www.nuget.org/packages/Tooark.Mediator)                                                                             | 5.x      | Pipeline de behaviors e registro    |
| [`Tooark.Mediator.Abstractions`](https://www.nuget.org/packages/Tooark.Mediator.Abstractions)                                                   | 5.x      | Contratos de mensagens (`ICommand`) |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                         | 5.x      | Erros de configuração               |
| [`Microsoft.EntityFrameworkCore`](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore)                                                 | 10.x     | Contexto, persistência e transações |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x     | Registro no container               |

O pacote integra o agregador `Tooark`, então quem instala `Tooark` já o recebe.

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

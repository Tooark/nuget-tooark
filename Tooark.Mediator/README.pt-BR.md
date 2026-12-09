# Tooark.Mediator

Biblioteca com implementação de Mediator para projetos .NET, focada em CQRS/CQS com baixo acoplamento entre camadas.

📖 **Documentação:** [Tooark.Mediator no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.mediator.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator/README.md) · 🇧🇷 **Português (este arquivo)**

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

O pacote `Tooark.Mediator` fornece:

- implementação concreta de `IMediator`;
- registro automático de handlers por assembly;
- pipeline de behaviors para preocupações transversais;
- estratégia configurável de publicação de notificações;
- integração com DI do `Microsoft.Extensions.DependencyInjection`.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Mediator
```

---

## ⚙️ Configuração

```csharp
using Tooark.Mediator.Injections;

builder.Services.AddTooarkMediator(typeof(Program).Assembly);
```

Também é possível configurar as opções do mediador:

```csharp
using Tooark.Mediator.Enums;
using Tooark.Mediator.Injections;

builder.Services.AddTooarkMediator(options =>
{
  options.NotifyPublishStrategy = ENotifyStrategy.Sequential;
}, typeof(Program).Assembly);
```

> **Recomendação**: informe sempre os assemblies explicitamente (ex: `typeof(Program).Assembly`).
> Sem assemblies, o assembly chamador é escaneado como fallback — funciona para o caso comum,
> mas a forma explícita é imune a refatorações que movam a chamada para outro projeto.
> Classes genéricas abertas são ignoradas pelo scan (o dispatch não suporta open generics).

---

## 📦 Componentes

### Classe principal

- `Mediator`: implementação de `IMediator`.

### Injeção de dependência

- `TooarkDependencyInjection.AddTooarkMediator(IServiceCollection, params Assembly[])`
- `TooarkDependencyInjection.AddTooarkMediator(IServiceCollection, Action<MediatorOptions>, params Assembly[])`
- `TooarkDependencyInjection.AddTooarkMediatorBehavior<TBehavior>(IServiceCollection)`
- `TooarkDependencyInjection.AddTooarkMediatorBehavior(IServiceCollection, Type)`

### Opções

`MediatorOptions` só é definida por código, pela `Action<MediatorOptions>` do `AddTooarkMediator` ou por
`services.Configure<MediatorOptions>(...)`: não há seção de configuração. Chamadas múltiplas de `AddTooarkMediator`
compõem as configurações em ordem de registro. O `Mediator` recebe `IOptions<MediatorOptions>`: registrar
`MediatorOptions` diretamente no container não tem efeito.

| Propriedade             | Tipo            | Padrão            | Para que serve                                                       |
| ----------------------- | --------------- | ----------------- | -------------------------------------------------------------------- |
| `NotifyPublishStrategy` | ENotifyStrategy | `ParallelWhenAll` | Como os handlers de uma notificação são executados no `PublishAsync` |

### Estratégias de publicação

- `ENotifyStrategy.ParallelWhenAll` (padrão): inicia todos os handlers, um depois do outro, sem esperar o anterior
  terminar, e aguarda todos com `Task.WhenAll`. Melhor latência quando os handlers são independentes. Os handlers
  correm juntos a partir do primeiro `await` de cada um; um handler sem `await` roda inteiro antes de o próximo
  começar. Se algum falha, mesmo ao iniciar, os demais continuam, e o chamador recebe, depois que todos terminam, só
  a exceção do primeiro que falhou na ordem de registro (não na ordem do tempo); as dos demais não chegam a ele.
- `ENotifyStrategy.Sequential`: inicia cada handler só depois que o anterior termina, na ordem de registro. O tempo
  do `PublishAsync` é a soma dos tempos dos handlers. Se um handler falha, os seguintes não são executados
  (fail-fast).

Os handlers são resolvidos do escopo em que o mediador foi resolvido (o da requisição, numa API) e recebem as mesmas
instâncias scoped. Com `ParallelWhenAll`, dois handlers que usam o mesmo `DbContext` ao mesmo tempo fazem o EF Core
recusar a segunda operação com `InvalidOperationException`: use `Sequential` quando os handlers compartilham um
recurso que não aceita uso simultâneo ou quando a ordem dos efeitos importa.

Um valor fora de `ENotifyStrategy`, como `(ENotifyStrategy)7`, falha com `Mediator.NotifyStrategyNotSupported;{valor}`
(`InternalServerErrorException`) e nunca cai no `ParallelWhenAll`. As opções finais, da `Action` do
`AddTooarkMediator` e de um `services.Configure<MediatorOptions>` ou `PostConfigure` à parte, são conferidas no início
da aplicação (`ValidateOnStart`): o host não sobe. Sem host, a falha chega na primeira injeção do `IMediator`; com o
mediador registrado à mão, sem o `AddTooarkMediator`, no `PublishAsync`. Com o `AddTooarkMediator`, para receber a
falha logo depois de montar o container, chame `provider.GetService<IStartupValidator>()?.Validate()`.

O mediador mantém o contexto de sincronização de quem chamou para o código da aplicação. Numa aplicação com um (Blazor
Server, WPF, WinForms, MAUI), com `Sequential` cada handler começa no contexto em que o `PublishAsync` foi chamado,
mesmo quando o anterior termina numa thread do pool. A unidade de trabalho do `Tooark.Mediator.EntityFrameworkCore`
também roda nele o handler, dentro da transação, e o `SaveChangesAsync` do `DbContext` da aplicação. Um handler que
usa `ConfigureAwait(false)` sai do contexto só no próprio código. Com o cache do `Tooark.Mediator.Caching`, quando a
resposta não está no cache o handler roda dentro do factory do motor do cache e também começa no contexto de quem
chamou: com o nível distribuído do `Tooark.Caching.Distributed`, o motor lê o Redis antes e chama o factory numa
thread do pool, e o handler é devolvido ao contexto, com os valores de `AsyncLocal`. A exceção é a consulta com a
atualização antecipada ligada (`EagerRefresh = true`): o handler dela fica onde o motor o chama, para que a renovação
em segundo plano nunca ocupe o contexto. Com o Redis, quem bloqueia a thread do contexto esperando o `SendAsync`
(`.Result`, `.Wait()`) trava, mesmo com um handler síncrono: o handler espera pela thread que está bloqueada. Só com a
memória, a chamada trava quando o handler espera algo que volta ao contexto. O código de quem chamou, depois do
`SendAsync`, continua no contexto dele. O ASP.NET Core e os workers não têm contexto de sincronização, e os valores de
`AsyncLocal` seguem como sempre.

### Pipeline de behaviors

`IPipelineBehavior<TRequest, TResponse>` envolve a execução do handler, permitindo tratar preocupações
transversais — validação, log, transação, cache, autorização — sem repeti-las em cada handler. Cada
behavior decide se invoca a etapa seguinte: não invocar interrompe o pipeline (curto-circuito) e a
resposta do próprio behavior é devolvida ao chamador.

Os behaviors se aplicam apenas a requisições; notificações não passam pelo pipeline. O handler é
resolvido antes da montagem da cadeia, então `Handler.NotFound` continua falhando antes de qualquer
behavior executar. Sem behaviors registrados, o despacho permanece sendo a invocação direta do handler.

Behaviors prontos: a unidade de trabalho do Entity Framework Core, no
[`Tooark.Mediator.EntityFrameworkCore`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.EntityFrameworkCore/README.pt-BR.md), e o cache das consultas com
a invalidação depois do commit, no [`Tooark.Mediator.Caching`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Mediator.Caching/README.pt-BR.md).

O `CancellationToken` é parâmetro obrigatório da etapa seguinte — repasse o token recebido para propagar
o cancelamento, ou informe um token encadeado para aplicar um limite próprio.

Um behavior genérico aberto pode restringir a quais requisições se aplica pela restrição de tipo. Um
behavior declarado com `where TRequest : ICommand<TResponse>` envolve apenas comandos, e o container o
ignora ao despachar consultas — sem necessidade de verificação de tipo em tempo de execução. O mesmo vale
para restrições sobre interfaces próprias da aplicação.

### Validação no registro

Uma requisição é processada por um único handler. Se o scan ou o registro manual resultar em mais de um
handler para a mesma requisição, `AddTooarkMediator` lança `InternalServerErrorException` com o código
`Handler.Duplicated`, identificando a requisição e os handlers em conflito. A validação cobre os handlers
registrados até essa chamada. Notificações continuam aceitando quantos handlers forem registrados.

### Desempenho do dispatch

O despacho usa wrappers genéricos em cache estático: reflection ocorre apenas na primeira chamada de
cada tipo de mensagem. As exceções lançadas pelos handlers chegam ao chamador diretamente (sem
`TargetInvocationException`).

### Handlers suportados

- `IRequestHandler<TRequest, TResponse>`
- `ICommandHandler<TCommand, TResponse>`
- `ICommandHandler<TCommand>`
- `IQueryHandler<TQuery, TResponse>`
- `INotifyHandler<TNotify>`

### Behaviors suportados

- `IPipelineBehavior<TRequest, TResponse>`

Os handlers ficam no namespace `Tooark.Mediator.Handlers` e os behaviors em `Tooark.Mediator.Behaviors`.

---

## 📝 Exemplos de Uso

### Exemplo CQRS

```csharp
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Handlers;

public sealed record CreateUserCommand(string Name) : ICommand<Guid>;

public sealed class CreateUserCommandHandler : ICommandHandler<CreateUserCommand, Guid>
{
  public Task<Guid> HandleAsync(CreateUserCommand request, CancellationToken cancellationToken = default)
  {
    return Task.FromResult(Guid.NewGuid());
  }
}

public sealed record GetUserByIdQuery(Guid Id) : IQuery<string>;

public sealed class GetUserByIdQueryHandler : IQueryHandler<GetUserByIdQuery, string>
{
  public Task<string> HandleAsync(GetUserByIdQuery request, CancellationToken cancellationToken = default)
  {
    return Task.FromResult($"Usuário {request.Id}");
  }
}
```

### Exemplo de uso com IMediator

```csharp
using Tooark.Mediator.Abstractions;

public sealed class UsersService(IMediator mediator)
{
  public Task<Guid> CreateAsync(string name, CancellationToken cancellationToken)
  {
    return mediator.SendAsync(new CreateUserCommand(name), cancellationToken);
  }

  public Task<string> GetAsync(Guid id, CancellationToken cancellationToken)
  {
    return mediator.SendAsync(new GetUserByIdQuery(id), cancellationToken);
  }
}
```

### Exemplo de publicação de notificação

```csharp
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Handlers;

public sealed record UserCreatedNotify(Guid UserId) : INotify;

public sealed class UserCreatedNotifyHandler : INotifyHandler<UserCreatedNotify>
{
  public Task HandleAsync(UserCreatedNotify notification, CancellationToken cancellationToken = default)
  {
    Console.WriteLine($"Usuário criado: {notification.UserId}");
    return Task.CompletedTask;
  }
}

await mediator.PublishAsync(new UserCreatedNotify(Guid.NewGuid()), cancellationToken);
```

### Exemplo de behavior de pipeline

Behavior genérico aberto, aplicado a todas as requisições:

```csharp
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Behaviors;

public sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
  : IPipelineBehavior<TRequest, TResponse>
  where TRequest : IRequest<TResponse>
{
  public async Task<TResponse> HandleAsync(
    TRequest request,
    RequestHandlerDelegate<TResponse> next,
    CancellationToken cancellationToken = default)
  {
    logger.LogInformation("Iniciando {Request}", typeof(TRequest).Name);

    var response = await next(cancellationToken);

    logger.LogInformation("Concluído {Request}", typeof(TRequest).Name);

    return response;
  }
}
```

Behavior fechado, aplicado a uma requisição específica, que interrompe o pipeline quando a requisição é inválida:

```csharp
using Tooark.Exceptions;
using Tooark.Mediator.Behaviors;
using Tooark.Validations;

public sealed class CreateUserValidationBehavior : IPipelineBehavior<CreateUserCommand, Guid>
{
  public Task<Guid> HandleAsync(
    CreateUserCommand request,
    RequestHandlerDelegate<Guid> next,
    CancellationToken cancellationToken = default)
  {
    var validation = new Validation()
      .IsNotNullOrEmpty(request.Name, nameof(request.Name), "User.NameRequired");

    // Curto-circuito: o handler não é executado
    if (!validation.IsValid)
    {
      throw new BadRequestException(validation);
    }

    return next(cancellationToken);
  }
}
```

Behavior de unidade de trabalho, movendo o `SaveChanges` do Entity Framework para a esteira — os handlers
apenas descrevem as alterações e a persistência acontece uma única vez, ao final:

```csharp
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Behaviors;

public sealed class UnitOfWorkBehavior<TRequest, TResponse>(AppDbContext context)
  : IPipelineBehavior<TRequest, TResponse>
  where TRequest : ICommand<TResponse>
{
  public async Task<TResponse> HandleAsync(
    TRequest request,
    RequestHandlerDelegate<TResponse> next,
    CancellationToken cancellationToken = default)
  {
    var response = await next(cancellationToken);

    // Exceção do handler impede esta linha: nada é persistido
    await context.SaveChangesAsync(cancellationToken);

    return response;
  }
}
```

A restrição `where TRequest : ICommand<TResponse>` mantém as consultas fora da esteira — sem ela, toda
leitura chamaria `SaveChanges` sem ter o que persistir. Um único `SaveChangesAsync` já é atômico, pois o
Entity Framework envolve o lote em uma transação; `BeginTransaction` explícito só é necessário quando o
handler persiste mais de uma vez ou combina o `DbContext` com outro recurso transacional.

> O exemplo acima ilustra o padrão. Para Entity Framework Core, o pacote
> [`Tooark.Mediator.EntityFrameworkCore`](https://www.nuget.org/packages/Tooark.Mediator.EntityFrameworkCore) entrega esse
> behavior pronto, com tratamento de comandos aninhados e estratégia de transação explícita.

Com esse behavior registrado, o handler não toca em persistência:

```csharp
public sealed class CreateUserHandler(AppDbContext context) : ICommandHandler<CreateUserCommand, Guid>
{
  public Task<Guid> HandleAsync(CreateUserCommand request, CancellationToken cancellationToken = default)
  {
    var user = new User(request.Name);

    context.Users.Add(user);

    return Task.FromResult(user.Id);
  }
}
```

Registro, na ordem em que devem executar — o primeiro registrado é o mais externo:

```csharp
using Tooark.Mediator.Injections;

builder.Services.AddTooarkMediator(typeof(Program).Assembly);
builder.Services.AddTooarkMediatorBehavior(typeof(LoggingBehavior<,>));
builder.Services.AddTooarkMediatorBehavior<CreateUserValidationBehavior>();
builder.Services.AddTooarkMediatorBehavior(typeof(UnitOfWorkBehavior<,>));
```

A validação vem antes da unidade de trabalho: não faz sentido preparar a persistência para em seguida
rejeitar a requisição.

> Os behaviors não são descobertos pelo scan de assemblies: a ordem de execução é semântica e a ordem
> retornada pelo scan não é garantida. O registro é sempre explícito.
>
> Dois pontos de atenção com a unidade de trabalho na esteira. Um comando despachado de dentro de outro
> comando persiste no meio da operação do externo, que persiste novamente ao final — evite o aninhamento
> ou trate a reentrância. E notificações não passam pelo pipeline: os handlers delas executam dentro do
> handler do comando, portanto antes do `SaveChanges`, e o que escreverem no contexto é persistido junto.

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão | Descrição                             |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | ------ | ------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                         | 5.x    | Exceções (ex.: `BadRequestException`) |
| [`Tooark.Mediator.Abstractions`](https://www.nuget.org/packages/Tooark.Mediator.Abstractions)                                                   | 5.x    | Contratos base do padrão Mediator     |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 10.x   | Abstrações de injeção de dependência  |
| [`Microsoft.Extensions.Options`](https://www.nuget.org/packages/Microsoft.Extensions.Options)                                                   | 10.x   | Padrão Options para `MediatorOptions` |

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

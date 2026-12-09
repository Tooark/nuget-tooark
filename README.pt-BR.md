# Tooark

<p align="center">
  <img src="https://raw.githubusercontent.com/Tooark/nuget-tooark/main/Media/tooark.png" alt="Tooark" width="220">
</p>

[![NuGet](https://img.shields.io/nuget/v/Tooark.svg?label=NuGet)](https://www.nuget.org/packages/Tooark)
[![Downloads](https://img.shields.io/nuget/dt/Tooark.svg)](https://www.nuget.org/packages/Tooark)
[![Build and deploy](https://github.com/Tooark/nuget-tooark/actions/workflows/tooark.yml/badge.svg)](https://github.com/Tooark/nuget-tooark/actions/workflows/tooark.yml)
[![License: BSD-3-Clause](https://img.shields.io/badge/license-BSD--3--Clause-blue.svg)](https://github.com/Tooark/nuget-tooark/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](https://github.com/Tooark/nuget-tooark/blob/main/global.json)

Blocos modulares para aplicações .NET: validações, objetos de valor, notificações, segurança,
observabilidade, mediator e mais — cada um em um pacote, todos lançados juntos.

📖 **Documentação:** [tooark.com/nuget-tooark/pt-BR](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html) · [Notas de release](https://github.com/Tooark/nuget-tooark/tree/main/Notes)

🌍 **Idiomas:** [![USA Flag](https://flagcdn.com/w20/us.png) English](https://github.com/Tooark/nuget-tooark/blob/main/README.md) · ![Brazil Flag](https://flagcdn.com/w20/br.png) **Português (este arquivo)**

---

## 📑 Sumário

- [Sobre o Projeto](#-sobre-o-projeto)
- [Instalação](#-instalação)
- [Configuração estrita](#️-configuração-estrita)
- [Pacotes](#-pacotes)
- [Documentação](#-documentação)
- [Desenvolvimento local](#-desenvolvimento-local)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📖 Sobre o Projeto

Tooark é uma biblioteca voltada para projetos .NET, oferecendo uma coleção de pacotes modulares que facilitam
o desenvolvimento de aplicações robustas e escaláveis. Cada pacote foi projetado para atender a uma necessidade
específica — validações, notificações, objetos de valor, JWT e criptografia, SSO com OpenID Connect,
observabilidade com OpenTelemetry, pipeline de mediator, sanitização de HTML e URL, HTTP de saída com guarda
contra SSRF, isolamento por tenant, storage de objetos em nuvem com upload direto do navegador, segredos de cofres,
cache da aplicação, variantes de imagem e de vídeo — e pode ser instalado sozinho ou pelo agregador `Tooark`, que
referencia todos, menos os provedores de storage e de segredos, os pacotes de cache e os pacotes de mídia.

Todos os pacotes têm como alvo o **.NET 10.0**, compartilham um único número de versão e são publicados juntos
no [perfil da Tooark no NuGet](https://www.nuget.org/profiles/Tooark).

> **.NET 8:** a v5 deixou de ter o `net8.0` como alvo, porque o .NET 8 saiu do suporte da Microsoft em novembro
> de 2026. Aplicações ainda no .NET 8 ficam na linha 4.x, que tem os dois alvos.

---

## 🔧 Instalação

O agregador `Tooark` traz todos os pacotes, menos os provedores de storage e de segredos, os pacotes de cache e os
pacotes de mídia:

```bash
dotnet add package Tooark
```

Esses provedores são instalados à parte, só o da nuvem que você usa:

```bash
dotnet add package Tooark.Storage.Aws   # ou Tooark.Storage.Gcp
dotnet add package Tooark.Secrets.Aws   # ou Tooark.Secrets.Gcp, Tooark.Secrets.Vault
```

Os pacotes de cache (`Tooark.Caching`, `Tooark.Caching.Distributed` e `Tooark.Mediator.Caching`) também são
instalados à parte, como esses provedores: trazem um motor de cache de terceiros (FusionCache) e, no nível
distribuído, o cliente do Redis, de que uma aplicação sem cache não precisa.

Os pacotes de mídia (`Tooark.Media.Image` e `Tooark.Media.Video`) também são instalados à parte: o de imagem traz o
Magick.NET com os binários nativos do ImageMagick (de 20 a 40 MB por plataforma), e o de vídeo chama o FFmpeg que a
aplicação instala. Uma aplicação que não processa uploads não precisa de nenhum dos dois.

Ou apenas o que você precisa — cada pacote pode ser instalado individualmente (veja a tabela abaixo). O código
de cada pacote fica na sua própria pasta deste repositório, junto com o README.

Instalar pelo agregador não registra tudo: o `AddTooarkService` deixa de fora o que depende da sua aplicação — a
unidade de trabalho, a auditoria das entidades, as respostas do ASP.NET Core, a resolução do tenant, a autenticação
JWT Bearer, o SSO com OpenID Connect, o cliente HTTP, o storage e os segredos —, que se configura à parte. Veja a
[configuração do agregador](https://github.com/Tooark/nuget-tooark/blob/main/Tooark/README.pt-BR.md#️-configuração).

---

## ⚙️ Configuração estrita

Sozinho, o .NET ignora em silêncio uma chave digitada errada numa seção de configuração: a opção fica no
valor padrão e nada avisa.

```json
"Observability": {
  "Tracing": { "SampligRatio": 0.1 }
}
```

No exemplo, `SampligRatio` está escrito errado, e a amostragem continuaria em `1.0`. Por isso toda seção lida
por um pacote Tooark falha no startup quando traz uma chave que o pacote não conhece: a aplicação não sobe, com
`Options.Configuration.UnknownKey;Observability;SampligRatio` (`InternalServerErrorException`), que aponta a
seção e a chave.

A conferência vem ligada por padrão (na linha 4.x era opcional). Para desligá-la:

```json
"Tooark": { "StrictConfiguration": false }
```

- **Seções conferidas:** `Cache`, `Cache:Distributed`, `Cryptography`, `DataProtection`, `HttpClient`,
  `HttpClients:{nome}`, `Jwt`, `Media:Image`, `Media:Video`, `Observability`, `OpenId:{provedor}`, `PasswordHash`,
  `ProblemDetails` (quando lida pela sobrecarga do `AddTooarkProblemDetails` com `IConfiguration`), `Sanitizers`,
  `Secrets` e `Storage`.
- **Só o que os pacotes registrados leem.** A conferência acontece no registro (`AddTooark...`): um pacote que a
  aplicação não registra não confere nada, e as outras seções da aplicação (`Logging`, as suas) não são tocadas.
- **Chaves ausentes continuam opcionais.** A opção só recusa o que sobra, nunca o que falta.
- **Toda fonte de configuração conta.** Uma variável de ambiente como `Jwt__Qualquer`, ou um segredo carregado
  de um cofre para dentro da seção, também é uma chave da seção e é recusada.
- **Dois provedores da mesma família:** `Tooark.Storage.Aws` e `Tooark.Storage.Gcp` leem a seção `Storage`, e os
  provedores do `Tooark.Secrets` leem a seção `Secrets`, cada um com as próprias chaves. Com dois deles
  registrados na mesma aplicação, um recusa as chaves do outro: desligue a opção nesse caso.
- **Valor inválido:** qualquer coisa diferente de `true` ou `false` falha no startup
  (`Options.Configuration.StrictInvalid`), em vez de ser ignorada.
- **Recarga depois do início:** as opções dos pacotes ficam com o valor conferido no início até a aplicação
  reiniciar. Uma chave desconhecida que chega por uma recarga da configuração (um `appsettings.json` com
  `reloadOnChange`) não derruba a aplicação que está no ar: ela falha no próximo início. A exceção são as
  `TooarkProblemDetailsOptions` do `Tooark.AspNetCore`, que acompanham a recarga com a mesma conferência: a chave
  desconhecida descarta o valor novo, com um aviso no log, e o anterior continua valendo.
- **Sem host:** a chave desconhecida falha no registro, com ou sem host. As conferências do início da aplicação
  (valores ausentes ou inválidos e opções decididas no registro que mudaram depois dele) rodam, numa aplicação de
  console que monta o `ServiceProvider` por conta própria, no primeiro uso de cada serviço. Para receber a falha
  logo depois de montar o container, como o host faz, chame
  `provider.GetService<IStartupValidator>()?.Validate()`.

> ⚠️ **Mudou na v5:** na linha 4.x a opção vinha desligada. Ela existe desde a v4.9.0: ligue-a na 4.x, em
> homologação, para encontrar as chaves erradas antes da troca de versão.

---

## 📦 Pacotes

| Pacote                                | Versão                                                                                                                                             | Downloads                                                                                                                                           | Instalação individual                                    |
| ------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------- |
| `Tooark`                              | [![NuGet](https://img.shields.io/nuget/v/Tooark.svg)](https://nuget.org/packages/Tooark)                                                           | [![Nuget](https://img.shields.io/nuget/dt/Tooark.svg)](https://nuget.org/packages/Tooark)                                                           | `dotnet add package Tooark`                              |
| `Tooark.AspNetCore`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.AspNetCore.svg)](https://nuget.org/packages/Tooark.AspNetCore)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.AspNetCore.svg)](https://nuget.org/packages/Tooark.AspNetCore)                                     | `dotnet add package Tooark.AspNetCore`                   |
| `Tooark.Attributes`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Attributes.svg)](https://nuget.org/packages/Tooark.Attributes)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Attributes.svg)](https://nuget.org/packages/Tooark.Attributes)                                     | `dotnet add package Tooark.Attributes`                   |
| `Tooark.Caching`                      | [![NuGet](https://img.shields.io/nuget/v/Tooark.Caching.svg)](https://nuget.org/packages/Tooark.Caching)                                           | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Caching.svg)](https://nuget.org/packages/Tooark.Caching)                                           | `dotnet add package Tooark.Caching`                      |
| `Tooark.Caching.Distributed`          | [![NuGet](https://img.shields.io/nuget/v/Tooark.Caching.Distributed.svg)](https://nuget.org/packages/Tooark.Caching.Distributed)                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Caching.Distributed.svg)](https://nuget.org/packages/Tooark.Caching.Distributed)                   | `dotnet add package Tooark.Caching.Distributed`          |
| `Tooark.Dtos`                         | [![NuGet](https://img.shields.io/nuget/v/Tooark.Dtos.svg)](https://nuget.org/packages/Tooark.Dtos)                                                 | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Dtos.svg)](https://nuget.org/packages/Tooark.Dtos)                                                 | `dotnet add package Tooark.Dtos`                         |
| `Tooark.Entities`                     | [![NuGet](https://img.shields.io/nuget/v/Tooark.Entities.svg)](https://nuget.org/packages/Tooark.Entities)                                         | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Entities.svg)](https://nuget.org/packages/Tooark.Entities)                                         | `dotnet add package Tooark.Entities`                     |
| `Tooark.Entities.EntityFrameworkCore` | [![NuGet](https://img.shields.io/nuget/v/Tooark.Entities.EntityFrameworkCore.svg)](https://nuget.org/packages/Tooark.Entities.EntityFrameworkCore) | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Entities.EntityFrameworkCore.svg)](https://nuget.org/packages/Tooark.Entities.EntityFrameworkCore) | `dotnet add package Tooark.Entities.EntityFrameworkCore` |
| `Tooark.Enums`                        | [![NuGet](https://img.shields.io/nuget/v/Tooark.Enums.svg)](https://nuget.org/packages/Tooark.Enums)                                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Enums.svg)](https://nuget.org/packages/Tooark.Enums)                                               | `dotnet add package Tooark.Enums`                        |
| `Tooark.Exceptions`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Exceptions.svg)](https://nuget.org/packages/Tooark.Exceptions)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Exceptions.svg)](https://nuget.org/packages/Tooark.Exceptions)                                     | `dotnet add package Tooark.Exceptions`                   |
| `Tooark.Extensions`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Extensions.svg)](https://nuget.org/packages/Tooark.Extensions)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Extensions.svg)](https://nuget.org/packages/Tooark.Extensions)                                     | `dotnet add package Tooark.Extensions`                   |
| `Tooark.Http`                         | [![NuGet](https://img.shields.io/nuget/v/Tooark.Http.svg)](https://nuget.org/packages/Tooark.Http)                                                 | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Http.svg)](https://nuget.org/packages/Tooark.Http)                                                 | `dotnet add package Tooark.Http`                         |
| `Tooark.Media.Image`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Media.Image.svg)](https://nuget.org/packages/Tooark.Media.Image)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Media.Image.svg)](https://nuget.org/packages/Tooark.Media.Image)                                   | `dotnet add package Tooark.Media.Image`                  |
| `Tooark.Media.Video`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Media.Video.svg)](https://nuget.org/packages/Tooark.Media.Video)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Media.Video.svg)](https://nuget.org/packages/Tooark.Media.Video)                                   | `dotnet add package Tooark.Media.Video`                  |
| `Tooark.Mediator`                     | [![NuGet](https://img.shields.io/nuget/v/Tooark.Mediator.svg)](https://nuget.org/packages/Tooark.Mediator)                                         | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Mediator.svg)](https://nuget.org/packages/Tooark.Mediator)                                         | `dotnet add package Tooark.Mediator`                     |
| `Tooark.Mediator.Abstractions`        | [![NuGet](https://img.shields.io/nuget/v/Tooark.Mediator.Abstractions.svg)](https://nuget.org/packages/Tooark.Mediator.Abstractions)               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Mediator.Abstractions.svg)](https://nuget.org/packages/Tooark.Mediator.Abstractions)               | `dotnet add package Tooark.Mediator.Abstractions`        |
| `Tooark.Mediator.Caching`             | [![NuGet](https://img.shields.io/nuget/v/Tooark.Mediator.Caching.svg)](https://nuget.org/packages/Tooark.Mediator.Caching)                         | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Mediator.Caching.svg)](https://nuget.org/packages/Tooark.Mediator.Caching)                         | `dotnet add package Tooark.Mediator.Caching`             |
| `Tooark.Mediator.EntityFrameworkCore` | [![NuGet](https://img.shields.io/nuget/v/Tooark.Mediator.EntityFrameworkCore.svg)](https://nuget.org/packages/Tooark.Mediator.EntityFrameworkCore) | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Mediator.EntityFrameworkCore.svg)](https://nuget.org/packages/Tooark.Mediator.EntityFrameworkCore) | `dotnet add package Tooark.Mediator.EntityFrameworkCore` |
| `Tooark.Notifications`                | [![NuGet](https://img.shields.io/nuget/v/Tooark.Notifications.svg)](https://nuget.org/packages/Tooark.Notifications)                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Notifications.svg)](https://nuget.org/packages/Tooark.Notifications)                               | `dotnet add package Tooark.Notifications`                |
| `Tooark.Observability`                | [![NuGet](https://img.shields.io/nuget/v/Tooark.Observability.svg)](https://nuget.org/packages/Tooark.Observability)                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Observability.svg)](https://nuget.org/packages/Tooark.Observability)                               | `dotnet add package Tooark.Observability`                |
| `Tooark.Sanitizers`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Sanitizers.svg)](https://nuget.org/packages/Tooark.Sanitizers)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Sanitizers.svg)](https://nuget.org/packages/Tooark.Sanitizers)                                     | `dotnet add package Tooark.Sanitizers`                   |
| `Tooark.Secrets`                      | [![NuGet](https://img.shields.io/nuget/v/Tooark.Secrets.svg)](https://nuget.org/packages/Tooark.Secrets)                                           | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Secrets.svg)](https://nuget.org/packages/Tooark.Secrets)                                           | `dotnet add package Tooark.Secrets`                      |
| `Tooark.Secrets.Aws`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Secrets.Aws.svg)](https://nuget.org/packages/Tooark.Secrets.Aws)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Secrets.Aws.svg)](https://nuget.org/packages/Tooark.Secrets.Aws)                                   | `dotnet add package Tooark.Secrets.Aws`                  |
| `Tooark.Secrets.Gcp`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Secrets.Gcp.svg)](https://nuget.org/packages/Tooark.Secrets.Gcp)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Secrets.Gcp.svg)](https://nuget.org/packages/Tooark.Secrets.Gcp)                                   | `dotnet add package Tooark.Secrets.Gcp`                  |
| `Tooark.Secrets.Vault`                | [![NuGet](https://img.shields.io/nuget/v/Tooark.Secrets.Vault.svg)](https://nuget.org/packages/Tooark.Secrets.Vault)                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Secrets.Vault.svg)](https://nuget.org/packages/Tooark.Secrets.Vault)                               | `dotnet add package Tooark.Secrets.Vault`                |
| `Tooark.Securities`                   | [![NuGet](https://img.shields.io/nuget/v/Tooark.Securities.svg)](https://nuget.org/packages/Tooark.Securities)                                     | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Securities.svg)](https://nuget.org/packages/Tooark.Securities)                                     | `dotnet add package Tooark.Securities`                   |
| `Tooark.Securities.OpenId`            | [![NuGet](https://img.shields.io/nuget/v/Tooark.Securities.OpenId.svg)](https://nuget.org/packages/Tooark.Securities.OpenId)                       | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Securities.OpenId.svg)](https://nuget.org/packages/Tooark.Securities.OpenId)                       | `dotnet add package Tooark.Securities.OpenId`            |
| `Tooark.Storage`                      | [![NuGet](https://img.shields.io/nuget/v/Tooark.Storage.svg)](https://nuget.org/packages/Tooark.Storage)                                           | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Storage.svg)](https://nuget.org/packages/Tooark.Storage)                                           | `dotnet add package Tooark.Storage`                      |
| `Tooark.Storage.Aws`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Storage.Aws.svg)](https://nuget.org/packages/Tooark.Storage.Aws)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Storage.Aws.svg)](https://nuget.org/packages/Tooark.Storage.Aws)                                   | `dotnet add package Tooark.Storage.Aws`                  |
| `Tooark.Storage.Gcp`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Storage.Gcp.svg)](https://nuget.org/packages/Tooark.Storage.Gcp)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Storage.Gcp.svg)](https://nuget.org/packages/Tooark.Storage.Gcp)                                   | `dotnet add package Tooark.Storage.Gcp`                  |
| `Tooark.Utils`                        | [![NuGet](https://img.shields.io/nuget/v/Tooark.Utils.svg)](https://nuget.org/packages/Tooark.Utils)                                               | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Utils.svg)](https://nuget.org/packages/Tooark.Utils)                                               | `dotnet add package Tooark.Utils`                        |
| `Tooark.Validations`                  | [![NuGet](https://img.shields.io/nuget/v/Tooark.Validations.svg)](https://nuget.org/packages/Tooark.Validations)                                   | [![Nuget](https://img.shields.io/nuget/dt/Tooark.Validations.svg)](https://nuget.org/packages/Tooark.Validations)                                   | `dotnet add package Tooark.Validations`                  |
| `Tooark.ValueObjects`                 | [![NuGet](https://img.shields.io/nuget/v/Tooark.ValueObjects.svg)](https://nuget.org/packages/Tooark.ValueObjects)                                 | [![Nuget](https://img.shields.io/nuget/dt/Tooark.ValueObjects.svg)](https://nuget.org/packages/Tooark.ValueObjects)                                 | `dotnet add package Tooark.ValueObjects`                 |

---

## 📚 Documentação

- **Site** — o [tooark.com/nuget-tooark/pt-BR](https://tooark.com/nuget-tooark/pt-BR/) reúne os guias de todos os
  pacotes, com busca e a referência da API, em português e em [inglês](https://tooark.com/nuget-tooark/). Ele
  é gerado a partir dos READMEs abaixo.
- **Por pacote** — cada pasta de pacote tem um `README.md` em inglês (o mesmo arquivo exibido na página do
  NuGet) e um `README.pt-BR.md` em português, ex.:
  [`Tooark.Securities`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities/README.pt-BR.md),
  [`Tooark.Securities.OpenId`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities.OpenId/README.pt-BR.md),
  [`Tooark.Observability`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Observability/README.pt-BR.md).
- **Notas de release** — um arquivo por versão em
  [`Notes/`](https://github.com/Tooark/nuget-tooark/tree/main/Notes); a mais recente é o corpo da
  [GitHub Release](https://github.com/Tooark/nuget-tooark/releases).
- **Testes** — [`Tooark.Tests/README.pt-BR.md`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Tests/README.pt-BR.md)
  descreve a organização da suíte e as convenções de teste.

---

## 💻 Desenvolvimento local

### Pré-requisitos

- **.NET SDK 10.0.100 ou 10.x posterior** — a versão está fixada no
  [`global.json`](https://github.com/Tooark/nuget-tooark/blob/main/global.json) com `rollForward: latestMinor`.
  A solução compila e testa só o `net10.0` (`dotnet --list-runtimes` mostra o que você tem).
- **Git**.
- Opcional: Docker, para rodar localmente o mesmo scanner de segurança do pipeline de release (veja
  [Tooark/base-images](https://github.com/Tooark/base-images) → `samples/security-scanner-local.sh`).

### Clonar e restaurar

```bash
git clone https://github.com/Tooark/nuget-tooark.git
cd nuget-tooark
dotnet restore
```

As versões dos pacotes são gerenciadas centralmente no
[`Directory.Packages.props`](https://github.com/Tooark/nuget-tooark/blob/main/Directory.Packages.props); o
número de versão compartilhado e as configurações de build ficam no
[`Directory.Build.props`](https://github.com/Tooark/nuget-tooark/blob/main/Directory.Build.props).

### Build

Warnings são tratados como erros, então compile em `Release` antes de abrir um pull request — é o que o CI
executa:

```bash
# Solução inteira
dotnet build --configuration Release

# Um único pacote
dotnet build Tooark.Securities/Tooark.Securities.csproj --configuration Release

# Empacotar localmente (saída em <pacote>/bin/Release/*.nupkg e *.snupkg com os símbolos);
# o pack também valida a API pública contra a última versão publicada
dotnet pack Tooark.Securities/Tooark.Securities.csproj --configuration Release
```

### Testes

Um único projeto, [`Tooark.Tests`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Tests), cobre
todos os pacotes, com uma pasta por pacote.

A suíte roda pelo [Microsoft.Testing.Platform](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-intro),
o runner nativo do xunit.v3 4.x; o `dotnet test` entra nesse modo pela configuração `test.runner` do
`global.json`. O projeto é informado com `--project`, e os argumentos do runner de testes (filtros, relatórios,
cobertura) vêm depois de `--`:

```bash
# Tudo
dotnet test --project Tooark.Tests/Tooark.Tests.csproj

# Um pacote só (namespace)
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-namespace Tooark.Tests.ValueObjects

# Uma classe só, um teste só (o curinga substitui o prefixo do namespace)
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-class "*CpfTests"
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --filter-method "*Equals_ShouldBeFalse_WhenTypesDiffer"
```

### Cobertura de testes

A cobertura é coletada pelo [coverlet](https://github.com/coverlet-coverage/coverlet) por meio da sua extensão
para o Microsoft.Testing.Platform (`coverlet.MTP`), já referenciada pelo projeto de testes. Adicione
`--coverlet` à execução; o arquivo Cobertura sai em `TestResults/` no diretório atual (ou onde
`--results-directory` apontar), e o nome pode levar um timestamp (`coverage.cobertura.<timestamp>.xml`),
porque uma execução nunca sobrescreve um relatório existente:

```bash
dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- \
  --coverlet --coverlet-output-format cobertura
```

**Resumo e relatório HTML** — o coverlet.MTP não imprime resumo no console; renderize o arquivo com o
[ReportGenerator](https://github.com/danielpalme/ReportGenerator). O comando `reportgenerator` vem da
ferramenta global (`dotnet tool install -g dotnet-reportgenerator-globaltool`):

```bash
reportgenerator \
  -reports:"TestResults/coverage.cobertura*.xml" \
  -targetdir:TestResults/coveragereport \
  -reporttypes:"Html;TextSummary"
```

`TestResults/coveragereport/Summary.txt` traz os totais por assembly; o `index.html` dá a cada tipo uma
página com o código-fonte marcando linha coberta, linha descoberta e branch parcialmente coberta. Rodar a
suíte duas vezes no mesmo diretório deixa dois arquivos, e o ReportGenerator funde os dois. A pasta `TestResults/`
está no `.gitignore`. O CI coleta a mesma cobertura em todo pull request e publica o relatório como artefato,
com um resumo na página do job.

**Meta:** 100% de linhas, branches e métodos nos pacotes já revisados; onde não foi possível, o motivo fica
registrado nas notas da versão, em `Notes/`.

### Antes de abrir um pull request

O [`CONTRIBUTING.md`](https://github.com/Tooark/nuget-tooark/blob/main/CONTRIBUTING.md) tem o checklist
completo — em resumo: `dotnet format` limpo, build `Release` sem warnings, testes verdes,
comportamento novo coberto por testes, chaves de mensagem novas traduzidas nos três arquivos de recurso do
`Tooark.Extensions`, READMEs dos pacotes (inglês e português) e notas de release atualizados.

---

## 🤝 Contribuindo

Contribuições são bem-vindas! Comece pelo
[CONTRIBUTING.md](https://github.com/Tooark/nuget-tooark/blob/main/CONTRIBUTING.md) — ele cobre o layout do
repositório, o fluxo de desenvolvimento, as convenções de código e de commit, o sign-off DCO e o processo de
release.

Notas rápidas:

- Leia o README do pacote antes de abrir um PR — cada um documenta as opções, o comportamento e os códigos de erro
- Siga o estilo de código do [`.editorconfig`](https://github.com/Tooark/nuget-tooark/blob/main/.editorconfig):
  o `dotnet format --verify-no-changes` precisa passar
- Rode localmente o build `Release` e os testes antes de enviar as mudanças
- Assine todo commit com sign-off (`git commit -s`) — um check da CI exige

Ao participar, você concorda com o
[Código de Conduta](https://github.com/Tooark/nuget-tooark/blob/main/CODE_OF_CONDUCT.md) (Contributor Covenant 2.1).

---

## 🆘 Ajuda & Segurança

- ❓ **Dúvidas, bugs e ideias** — veja o
  [SUPPORT.md](https://github.com/Tooark/nuget-tooark/blob/main/SUPPORT.md) para escolher o canal certo e os
  prazos de resposta
- 🔒 **Vulnerabilidades de segurança** — **não** abra issue pública; siga o
  [SECURITY.md](https://github.com/Tooark/nuget-tooark/blob/main/SECURITY.md)

Atalhos para cada canal:

| Quero…                           | Onde                                                                                                                                                                                                             |
| -------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Reportar um **bug**              | [Abrir um bug report](https://github.com/Tooark/nuget-tooark/issues/new?template=bug_report.yml) — pacote, versão, alvo, reprodução mínima                                                                       |
| Sugerir uma **funcionalidade**   | [Abrir um feature request](https://github.com/Tooark/nuget-tooark/issues/new?template=feature_request.yml) — o problema primeiro, depois a solução                                                               |
| Tirar uma **dúvida**             | [Abrir uma discussão em Q&A](https://github.com/Tooark/nuget-tooark/discussions/new?category=q-a) depois de procurar nas [existentes](https://github.com/Tooark/nuget-tooark/discussions)                        |
| Reportar uma **vulnerabilidade** | **Não** abra issue — use o [advisory privado de segurança](https://github.com/Tooark/nuget-tooark/security/advisories/new), veja o [`SECURITY.md`](https://github.com/Tooark/nuget-tooark/blob/main/SECURITY.md) |

---

## 💖 Apoie

Se o Tooark ajuda nos seus projetos, considere apoiar o desenvolvimento:

- 💙 [GitHub Sponsors](https://github.com/sponsors/paulosfjunior)
- ☕ [Ko-fi](https://ko-fi.com/paulosfjunior)

Cada contribuição ajuda a manter o projeto ativo e em evolução. Obrigado! 🙏

---

## 📄 Licença

Este projeto está licenciado sob a
[Licença BSD 3-Clause](https://github.com/Tooark/nuget-tooark/blob/main/LICENSE). Consulte o arquivo `LICENSE`
para mais detalhes.

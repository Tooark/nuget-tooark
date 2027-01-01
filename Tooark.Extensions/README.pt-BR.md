# Tooark.Extensions

Biblioteca para gerenciar extensões e utilitários, facilitando o desenvolvimento e a manutenção de projetos .NET.

📖 **Documentação:** [Tooark.Extensions no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.extensions.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Extensions/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Extensões](#-extensões)
  - [EnumerableExtensions](#1-extensão-de-enumeráveis)
  - [AddJsonStringLocalizer](#2-configuração-do-jsonstringlocalizer-extensão-localiza-string-dentro-de-json)
  - [JsonStringLocalizerExtension](#3-extensão-localiza-string-dentro-de-json-extensão-para-istringlocalizer)
  - [StringExtensions](#4-extensões-de-string)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Catálogo de mensagens](#-catálogo-de-mensagens)
- [Dependências](#-dependências)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Extensions
```

---

## ⚙️ Configuração

Os arquivos de idioma acompanham o assembly, então **não há nada a configurar** para as traduções
funcionarem — nem em aplicação, nem em contêiner, nem em publicação single-file.

As imagens Alpine e chiseled do .NET são a exceção: vêm sem o ICU, em modo invariante, e nelas as mensagens saem só em
inglês. Para português ou espanhol, use a imagem comum ou a variante `-extra`, que trazem o ICU, ou defina
`DOTNET_SYSTEM_GLOBALIZATION_PREDEFINED_CULTURES_ONLY=false`.

Adicione a seguinte linha no seu arquivo `Program.cs`:

```csharp
// Importando o namespace necessário
using Tooark.Extensions.Injections;

// Nas suas configurações de serviços
services.AddTooarkExtensions();
```

---

## 🧩 Extensões

As extensões disponíveis são:

### 1. Extensão de Enumeráveis

**Funcionalidade:**
Ordenação de coleções de objetos por propriedades específicas e propriedades de sub classes. Suporta ordenação ascendente e descendente de coleções de objetos.

O nome aceita propriedades e campos públicos e atravessa objetos aninhados com ponto (`Address.City`). Um objeto
nulo no meio do caminho ordena como o valor padrão do tipo. Um passo que é uma coleção (qualquer `IEnumerable<T>`:
uma lista, um array ou um conjunto, mas não um texto) usa o primeiro elemento dela (`Itens.Preco`), salvo quando o
próximo passo é da própria coleção (`Itens.Count`). Nome nulo, vazio ou inexistente, ou um caminho com mais de 8
passos, devolve a sequência sem ordenar.

**Métodos:**

- `OrderByProperty<T>(string sortProperty)`: Ordena uma coleção de objetos de forma ascendente por uma propriedade específica.
- `OrderByPropertyDescending<T>(string sortProperty)`: Ordena uma coleção de objetos de forma descendente por uma propriedade específica.

[**Exemplo de Uso**](#extensão-de-enumeráveis)

### 2. Configuração do JsonStringLocalizer (Extensão Localiza String dentro de Json)

**Funcionalidade:**
Adiciona a injeção de dependência do serviço de localização de strings com base em arquivos JSON.

**Métodos:**

- `AddJsonStringLocalizer`: Adiciona a injeção de dependência do serviço de localização de strings com base em arquivos JSON.
  Chama o `AddLocalization` e registra o `JsonStringLocalizerFactory` como `IStringLocalizerFactory` (singleton) e
  o `JsonStringLocalizerExtension` como `IStringLocalizer` (transitório). O `AddTooarkExtensions` o chama.
  Chamar mais de uma vez, direto ou por outro registro do Tooark, não duplica os descritores: os do Tooark saem
  da coleção e entram de novo no fim. Como em uma chamada só, vale o último registro feito na coleção: uma fábrica
  ou um localizador da aplicação registrado depois do Tooark é o resolvido, e um registro do Tooark feito depois
  dele volta a valer.

[**Exemplo de Uso**](#configuração-do-jsonstringlocalizer)

### 3. Extensão Localiza String dentro de Json (Extensão para IStringLocalizer)

**Funcionalidade:**
Utiliza os arquivos padrão de recursos multiculturais para localização de strings.

**Métodos:**

- `LocalizedString this[string name]`: Representa um valor localizado.
- `LocalizedString this[string name, params object[] arguments]`: Representa um valor localizado com argumentos.
- `GetAllStrings(bool includeParentCultures)`: Obtém todos os valores localizados de um idioma. `includeParentCultures` seleciona os valores do idioma `default` quando `true` ou do `current` quando `false`. Não há busca no idioma padrão: um idioma sem arquivo próprio devolve uma sequência vazia.

[**Exemplo de Uso**](#extensão-localiza-string-dentro-de-json-extensões-para-istringlocalizer)

### 4. Extensões de String

**Funcionalidade:**
Extensões para manipulação de strings.

**Métodos:**

- `ToBase64`: Converte uma string para Base64 (UTF-8).
- `FromBase64`: Converte uma string Base64 de volta para uma string normal (UTF-8). Um valor que não é Base64 válido lança `FormatException`.
- `ToSlug`: Converte uma string para um formato de slug: minúscula, sem acentos, com alguns símbolos transliterados (`&` vira `and`) e cada sequência de outros caracteres trocada por um único hífen, sem hífen no início nem no fim.
- `ToNormalize`: Normaliza uma string com o `Normalize.Value` do Tooark.Utils: remove os acentos, translitera alguns símbolos (`&` vira `AND`), descarta todo caractere que não seja letra de A a Z ou dígito, incluindo espaços e pontuação, e converte para maiúscula.
- `FromSnakeToPascalCase`: Converte uma string de snake_case para PascalCase.
- `FromSnakeToCamelCase`: Converte uma string de snake_case para camelCase.
- `FromSnakeToKebabCase`: Converte uma string de snake_case para kebab-case.
- `FromPascalToSnakeCase`: Converte uma string de PascalCase para snake_case.
- `FromCamelToSnakeCase`: Converte uma string de camelCase para snake_case.
- `FromKebabToSnakeCase`: Converte uma string de kebab-case para snake_case.

Todos os métodos aceitam `null` e devolvem uma string vazia quando o valor é nulo ou vazio.

[**Exemplos de Uso**](#extensões-de-string)

---

## 📝 Exemplos de Uso

### Extensão de Enumeráveis

**OrderByProperty com Parâmetro Simples:**

```csharp
using Tooark.Extensions;

List<MyObject> list = [new("B", 20), new("A", 30), new("C", 10)];

var sortedList = list.OrderByProperty("Name").ToList();
// [{ Name = A, Age = 30 }, { Name = B, Age = 20 }, { Name = C, Age = 10 }]

record MyObject(string Name, int Age);
```

**OrderByPropertyDescending com Parâmetro Simples:**

```csharp
using Tooark.Extensions;

List<MyObject> list = [new("B", 20), new("A", 30), new("C", 10)];

var sortedList = list.OrderByPropertyDescending("Name").ToList();
// [{ Name = C, Age = 10 }, { Name = B, Age = 20 }, { Name = A, Age = 30 }]

record MyObject(string Name, int Age);
```

**OrderByProperty com Parâmetro Complexo:**

```csharp
using Tooark.Extensions;

List<MyObject> list =
[
  new("B", 20, new("City C")),
  new("A", 30, new("City B")),
  new("C", 10, new("City A"))
];

var sortedList = list.OrderByProperty("Address.City").ToList();
// [
//   { Name = C, Age = 10, Address = { City = City A } },
//   { Name = A, Age = 30, Address = { City = City B } },
//   { Name = B, Age = 20, Address = { City = City C } }
// ]

record Address(string City);
record MyObject(string Name, int Age, Address Address);
```

### Configuração do JsonStringLocalizer

```csharp
using Microsoft.Extensions.DependencyInjection;
using Tooark.Extensions.Injections;

var services = new ServiceCollection();

services.AddJsonStringLocalizer();
```

### Extensão Localiza String dentro de Json (Extensões para IStringLocalizer)

`_localizer` é o `IStringLocalizer` recebido por injeção de dependência.

**Obter Valor Localizado:**

```csharp
using Microsoft.Extensions.Localization;

var localizedString = _localizer["Field"]; // "Campo"
```

**Obter Valor Localizado com Argumentos juntos:**

```csharp
using Microsoft.Extensions.Localization;

var localizedString = _localizer["Field.Empty;Name"]; // "O campo Name está vazio"
```

**Obter Valor Localizado com Argumentos:**

```csharp
using Microsoft.Extensions.Localization;

var localizedString = _localizer["Field.Empty", "Name"]; // "O campo Name está vazio"
```

### Extensões de String

**ToBase64:**

```csharp
using Tooark.Extensions;
string value = "Hello World!";
string base64Value = value.ToBase64(); // SGVsbG8gV29ybGQh
```

**FromBase64:**

```csharp
using Tooark.Extensions;
string base64Value = "SGVsbG8gV29ybGQh";
string normalValue = base64Value.FromBase64(); // Hello World!
```

**ToSlug:**

```csharp
using Tooark.Extensions;
string value = "Hello World!";
string slugValue = value.ToSlug(); // hello-world
```

**ToNormalize:**

```csharp
using Tooark.Extensions;

string value = "Olá Mundo!";
string normalizedValue = value.ToNormalize(); // OLAMUNDO
```

**FromSnakeToPascalCase:**

```csharp
using Tooark.Extensions;

string value = "hello_world";
string pascalCaseValue = value.FromSnakeToPascalCase(); // HelloWorld
```

**FromSnakeToCamelCase:**

```csharp
using Tooark.Extensions;

string value = "hello_world";
string camelCaseValue = value.FromSnakeToCamelCase(); // helloWorld
```

**FromSnakeToKebabCase:**

```csharp
using Tooark.Extensions;

string value = "hello_world";
string kebabCaseValue = value.FromSnakeToKebabCase(); // hello-world
```

**FromPascalToSnakeCase:**

```csharp
using Tooark.Extensions;

string value = "HelloWorld";
string snakeCaseValue = value.FromPascalToSnakeCase(); // hello_world
```

**FromCamelToSnakeCase:**

```csharp
using Tooark.Extensions;

string value = "helloWorld";
string snakeCaseValue = value.FromCamelToSnakeCase(); // hello_world
```

**FromKebabToSnakeCase:**

```csharp
using Tooark.Extensions;

string value = "hello-world";
string snakeCaseValue = value.FromKebabToSnakeCase(); // hello_world
```

---

## 🌐 Catálogo de mensagens

Os arquivos de recurso cobrem **todas as mensagens emitidas pelos pacotes Tooark**: validações, atributos,
exceções, notificações, entidades e tenant, mediador, unidade de trabalho, cache, cliente HTTP, storage,
segredos, sanitizadores, mídia, criptografia, JWT, OpenID Connect, observabilidade, enumeradores e
utilitários. São 371 chaves, com o mesmo conjunto nos três idiomas.

| Idioma    | Arquivo                                                                                                               |
| --------- | --------------------------------------------------------------------------------------------------------------------- |
| Inglês    | [en-US.default.json](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Extensions/Resources/en-US.default.json) |
| Espanhol  | [es-ES.default.json](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Extensions/Resources/es-ES.default.json) |
| Português | [pt-BR.default.json](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Extensions/Resources/pt-BR.default.json) |

O idioma atual é a cultura do fluxo de execução (`CultureInfo.CurrentCulture`, lida pelo `Language.Current`
do Tooark.Utils). O idioma padrão da aplicação é o `en-US`, e é para ele que a busca cai quando o idioma
atual não tem tradução para a chave. Um idioma sem arquivo próprio — o `pt-PT`, por exemplo, que deixou de
ser distribuído na v4.0.0 — funciona pelo mesmo caminho, respondendo em inglês.

### Formato das chaves

A chave pode trazer parâmetros separados por ponto e vírgula, no formato `Chave;parametro1;parametro2`.
Os parâmetros substituem os marcadores `{0}`, `{1}` e assim por diante, e são eles próprios traduzidos
quando correspondem a uma chave existente:

```csharp
localizer["Field.Required;Email"]              // pt-BR: "O campo E-mail é obrigatório"
localizer["Validation.IsBetween;Idade;18;65"]  // pt-BR: "O valor da propriedade Idade está entre 18 e 65."
```

Quando a chave não existe, `LocalizedString.ResourceNotFound` é verdadeiro e `Value` traz o texto recebido
inalterado — mesmo comportamento do `ResourceManagerStringLocalizer` do framework. Isso permite passar pelo
localizador um texto que não é chave do Tooark, como as mensagens que o model binding do ASP.NET Core gera,
sem que ele seja alterado.

### Sobrescrevendo ou acrescentando traduções

Coloque um arquivo `Resources/{idioma}.json` na saída da sua aplicação. Ele é mesclado sobre o
`{idioma}.default.json` embutido no pacote, **chave a chave**: você sobrescreve apenas o que quiser e
pode acrescentar chaves próprias. As traduções são lidas uma vez por idioma, no primeiro uso, e ficam em
memória: um arquivo alterado em disco só passa a valer quando o processo reinicia.

```xml
<ItemGroup>
  <None Update="Resources\**\*.json" CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

O arquivo do consumidor **não** leva o `.default` no nome — esse sufixo identifica o que vem do pacote.

---

## 📋 Dependências

| Dependência                                                                                             | Versão | Uso                                          |
| ------------------------------------------------------------------------------------------------------- | ------ | -------------------------------------------- |
| [`Tooark.Utils`](https://www.nuget.org/packages/Tooark.Utils)                                           | 5.x    | Normalização e idioma                        |
| [`Microsoft.Extensions.Localization`](https://www.nuget.org/packages/Microsoft.Extensions.Localization) | 10.x   | `IStringLocalizer` e o registro no container |

> **O pacote não exige o runtime do ASP.NET Core.** Até a v3 ele declarava o framework compartilhado por
> causa do `ModelStateExtension`, e esse requisito se propagava para o `Tooark.Dtos`, o `Tooark.ValueObjects`,
> o `Tooark.Entities` e o agregador. Na v4 o `ModelStateExtension` passou para o
> [`Tooark.AspNetCore`](https://www.nuget.org/packages/Tooark.AspNetCore), e este pacote voltou a
> ser de uso geral: funciona em console, worker e função serverless sem o runtime do ASP.NET Core instalado.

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

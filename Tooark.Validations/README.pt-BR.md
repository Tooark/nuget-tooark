# Tooark.Validations

Biblioteca para validação de tipos e padrões, fornecendo métodos para garantir a integridade e conformidade dos dados para projetos .NET.

📖 **Documentação:** [Tooark.Validations no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.validations.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Validations/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Instalação](#-instalação)
- [Validações](#-validações)
  - [Validação de Boolean](#1-booleano)
  - [Validação de Datas](#2-datas)
  - [Validação de Decimal](#3-decimal)
  - [Validação de Documentos](#4-documentos)
  - [Validação de Double](#5-double)
  - [Validação de Email](#6-email)
  - [Validação de Float](#7-float)
  - [Validação de Guid](#8-guid)
  - [Validação de Int](#9-int)
  - [Validação de Link de Vídeo](#10-link-de-vídeo)
  - [Validação de Listas](#11-listas)
  - [Validação de Long](#12-long)
  - [Validação de Rede (Network)](#13-rede-network)
  - [Validação de Objeto](#14-objeto)
  - [Validação de Protocolo](#15-protocolo)
  - [Validação de Regex](#16-regex)
  - [Validação de String](#17-string)
  - [Validação de TimeSpan](#18-timespan)
  - [Validação de Tipo](#19-tipos)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Métodos Disponíveis](#-métodos-disponíveis)
- [Mensagens de Erro](#-mensagens-de-erro)
- [Códigos de Erro](#️-códigos-de-erro)
- [Dependências](#-dependências)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Validations
```

O pacote não tem configuração: `Validation` é usada por composição, criando uma instância e encadeando as
verificações, sozinha ou dentro de classes que derivam de `Notification` — como as entidades e os value
objects do Tooark.

---

## ✅ Validações

As validações disponíveis são:

### 1. Booleano

**Funcionalidade:**
Validações para valores booleanos.

[**Exemplo de Uso**](#booleano)

### 2. Datas

**Funcionalidade:**
Validações para valores de data.

[**Exemplo de Uso**](#datas)

### 3. Decimal

**Funcionalidade:**
Validações para valores decimais.

[**Exemplo de Uso**](#decimal)

### 4. Documentos

**Funcionalidade:**
Validações para documentos.

**Tipos de Documentos:**

| Documento        | Validação                            |
| ---------------- | ------------------------------------ |
| `CPF`            | Formato e dígitos verificadores      |
| `CNPJ`           | Formato e dígitos verificadores      |
| `RG`             | Formato e dígito, quando informado   |
| `CNH`            | Formato e dígitos verificadores      |
| `CPF ou RG`      | Cada um com os dígitos verificadores |
| `CPF, RG ou CNH` | Cada um com os dígitos verificadores |
| `CPF ou CNPJ`    | Ambos com dígitos verificadores      |

CPF e CNPJ são validados por formato **e** por dígitos verificadores. Sequências de um único caractere repetido (`111.111.111-11`, `00.000.000/0000-00`) satisfazem o módulo 11 e são rejeitadas por regra própria. RG e CNH também têm os dígitos verificadores conferidos. O dígito do RG é opcional: o RG informado sem ele, como `12.345.678`, é aceito só pelo formato.

**CNPJ alfanumérico:**
O cálculo segue o material publicado pelo Serpro, vigente desde julho de 2026: os doze primeiros caracteres admitem letras e dígitos, e os dois verificadores permanecem numéricos. O valor de cada caractere é o código ASCII menos 48 — dígitos mantêm o próprio valor e letras assumem de 17 (`A`) a 42 (`Z`) —, com pesos de 2 a 9 distribuídos da direita para a esquerda, recomeçando após o oitavo caractere. Como os dígitos preservam o valor, o mesmo cálculo atende aos CNPJ numéricos anteriores.

A caixa das letras é normalizada antes do cálculo, então `12.abc.345/01DE-35` e `12.ABC.345/01DE-35` são o mesmo CNPJ.

A verificação também está disponível fora da validação, por `DocumentDigit.IsCpf`, `DocumentDigit.IsCnpj`, `DocumentDigit.IsRg` e `DocumentDigit.IsCnh`.

[**Exemplo de Uso**](#documentos)

### 5. Double

**Funcionalidade:**
Validações para valores double.

[**Exemplo de Uso**](#double)

### 6. Email

**Funcionalidade:**
Validações para endereços de email.

[**Exemplo de Uso**](#email)

### 7. Float

**Funcionalidade:**
Validações para valores float.

[**Exemplo de Uso**](#float)

### 8. Guid

**Funcionalidade:**
Validações para valores guid.

[**Exemplo de Uso**](#guid)

### 9. Int

**Funcionalidade:**
Validações para valores inteiros.

[**Exemplo de Uso**](#int)

### 10. Link de Vídeo

**Funcionalidade:**
Validações para links de vídeo, pelo formato da URL.

**Plataformas:**

| Método                   | Aceita                        |
| ------------------------ | ----------------------------- |
| `IsLinkVideo`            | YouTube, Vimeo ou Dailymotion |
| `IsLinkVideoYouTube`     | Apenas YouTube                |
| `IsLinkVideoVimeo`       | Apenas Vimeo                  |
| `IsLinkVideoDailymotion` | Apenas Dailymotion            |

A validação é de **formato da URL**, não de existência do vídeo: um link bem formado de um vídeo removido
continua sendo aprovado.

[**Exemplo de Uso**](#link-de-vídeo)

### 11. Listas

**Funcionalidade:**
Validações para listas.

[**Exemplo de Uso**](#listas)

### 12. Long

**Funcionalidade:**
Validações para valores long.

[**Exemplo de Uso**](#long)

### 13. Rede (Network)

**Funcionalidade:**
Validações para endereços de rede.

**Tipos de Endereços:**

- `IP`
- `IPv4`
- `IPv6` — aceita a forma completa e as formas comprimidas (`::1`, `2001:db8::1`)
- `MacAddress`

[**Exemplo de Uso**](#rede-network)

### 14. Objeto

**Funcionalidade:**
Validações para objetos.

[**Exemplo de Uso**](#objeto)

### 15. Protocolo

**Funcionalidade:**
Validações para protocolos.

**Tipos de Protocolos:**

- `Url`
- `Ftp`
- `Sftp`
- `ProtocolFtp`
- `Http`
- `Https`
- `ProtocolHttp`
- `Imap`
- `Pop3`
- `ProtocolEmailReceiver`
- `Smtp`
- `ProtocolEmailSender`
- `Ws`
- `Wss`
- `ProtocolWebSocket`

O `Url` confere o endereço inteiro: esquema, host com domínio de topo de 2 a 6 letras, e caminho, query e
fragmento opcionais. Os demais tipos conferem só o esquema no início do valor — `http://` sozinho passa no `IsHttp`.

No caminho, o `Url` só aceita letras, dígitos, hífen e barra, e não aceita a porta. Por isso recusa endereços válidos, como
`https://example.com/manual.pdf`, `https://example.com/a_b` e `https://example.com:8443/`. Para o link que uma pessoa
digita, confira com o `Uri.TryCreate` e recuse à parte o que não deve passar: outros esquemas, usuário e senha, endereço
IP e host sem domínio, como `localhost`.

[**Exemplo de Uso**](#protocolo)

### 16. Regex

**Funcionalidade:**
Validações para expressões regulares. O tempo limite padrão de avaliação é a constante pública
`Validation.DefaultTimeout` (300 ms), disponível para consulta externa. Passado o tempo, não há resposta nem exceção: o
`Match` e o `NotMatch` reprovam o valor. As mensagens padrão levam só a propriedade: nem o padrão nem o valor digitado
vão para o texto.

Cada expressão compilada fica em um cache por padrão, opções e tempo limite, e o padrão não é compilado de novo a cada
validação. O cache guarda até `Validation.RegexCacheLimit` (256) combinações. Depois de cheio, não recebe novas: uma
combinação fora dele é compilada a cada validação e descartada em seguida, e um padrão montado com dado variável não faz
o cache crescer sem limite.

O método estático `Validation.IsMatch(value, pattern)` dá só a resposta, sem registrar notificação: usa o mesmo cache e
o `Validation.DefaultTimeout`, sem opções, devolve `false` quando o tempo acaba, trata valor nulo como texto vazio e
lança `ArgumentNullException` para padrão nulo. O `Tooark.Attributes` e o `LinkVideo` do `Tooark.ValueObjects` o usam.

[**Exemplo de Uso**](#regex)

### 17. String

**Funcionalidade:**
Validações para strings.

[**Exemplo de Uso**](#string)

### 18. TimeSpan

**Funcionalidade:**
Validações para valores de tempo.

[**Exemplo de Uso**](#timespan)

### 19. Tipos

**Funcionalidade:**
Validações para tipos de string.

**Tipos de Disponíveis:**

- `Guid`
- `Letter`
- `LetterLower`
- `LetterUpper`
- `Numeric`
- `LetterNumeric`
- `Hexadecimal`
- `ZipCode`
- `Base64`
- `Password`
- `Culture`
- `CultureIgnoreCase`

[**Exemplo de Uso**](#tipos)

---

## 📝 Exemplos de Uso

### Booleano

```csharp
using Tooark.Validations;

bool value = true;
bool[] list = [true, false];
string property = "Booleano";
var validation = new Validation()
    .IsTrue(value, property, "O valor deve ser verdadeiro.")
    .IsFalse(value, property, "O valor deve ser falso.")
    .Contains(value, list, property, "O valor deve estar na lista.")
    .NotContains(value, list, property, "O valor não deve estar na lista.")
    .All(value, list, property, "Todos os valores da lista devem ser iguais ao valor.")
    .NotAll(value, list, property, "Nem todos os valores da lista podem ser iguais ao valor.")
    .IsNull(value, property, "O valor deve ser nulo.")
    .IsNotNull(value, property, "O valor não deve ser nulo.");
```

### Datas

```csharp
using Tooark.Validations;

DateTime date = DateTime.Now;
DateTime[] list = [date];
string property = "Data";
var validation = new Validation()
    .IsGreater(date, Comparer, property, "A data deve ser maior que a data comparada.")
    .IsGreaterOrEquals(date, Comparer, property, "A data deve ser maior ou igual que a data comparada.")
    .IsLower(date, Comparer, property, "A data deve ser menor que a data comparada.")
    .IsLowerOrEquals(date, Comparer, property, "A data deve ser menor ou igual que a data comparada.")
    .IsBetween(date, Start, End, property, "A data deve estar entre as datas.")
    .IsNotBetween(date, Start, End, property, "A data não deve estar entre as datas.")
    .IsMin(date, property, "A data deve ser o valor mínimo do tipo.")
    .IsNotMin(date, property, "A data não deve ser o valor mínimo do tipo.")
    .IsMax(date, property, "A data deve ser o valor máximo do tipo.")
    .IsNotMax(date, property, "A data não deve ser o valor máximo do tipo.")
    .AreEquals(date, Comparer, property, "As datas devem ser iguais.")
    .AreNotEquals(date, Comparer, property, "As datas não devem ser iguais.")
    .Contains(date, list, property, "A data deve estar na lista.")
    .NotContains(date, list, property, "A data não deve estar na lista.")
    .All(date, list, property, "Todos os valores da lista devem ser iguais à data.")
    .NotAll(date, list, property, "Nem todos os valores da lista podem ser iguais à data.")
    .IsNull(date, property, "A data deve ser nula.")
    .IsNotNull(date, property, "A data não deve ser nula.");
```

### Decimal

```csharp
using Tooark.Validations;

decimal value = 10.5m;
decimal[] list = [10.5m, 20m];
string property = "Decimal";
var validation = new Validation()
    .IsGreater(value, Comparer, property, "O valor deve ser maior que o valor comparado.")
    .IsGreaterOrEquals(value, Comparer, property, "O valor deve ser maior ou igual que o valor comparado.")
    .IsLower(value, Comparer, property, "O valor deve ser menor que o valor comparado.")
    .IsLowerOrEquals(value, Comparer, property, "O valor deve ser menor ou igual que o valor comparado.")
    .IsBetween(value, Start, End, property, "O valor deve estar entre os valores.")
    .IsNotBetween(value, Start, End, property, "O valor não deve estar entre os valores.")
    .IsMin(value, property, "O valor deve ser o valor mínimo do tipo.")
    .IsNotMin(value, property, "O valor não deve ser o valor mínimo do tipo.")
    .IsMax(value, property, "O valor deve ser o valor máximo do tipo.")
    .IsNotMax(value, property, "O valor não deve ser o valor máximo do tipo.")
    .AreEquals(value, Comparer, property, "Os valores devem ser iguais.")
    .AreNotEquals(value, Comparer, property, "Os valores não devem ser iguais.")
    .Contains(value, list, property, "O valor deve estar na lista.")
    .NotContains(value, list, property, "O valor não deve estar na lista.")
    .All(value, list, property, "Todos os valores da lista devem ser iguais ao valor.")
    .NotAll(value, list, property, "Nem todos os valores da lista podem ser iguais ao valor.")
    .IsNull(value, property, "O valor deve ser nulo.")
    .IsNotNull(value, property, "O valor não deve ser nulo.");
```

### Documentos

```csharp
using Tooark.Validations;

string document = "529.982.247-25";
string property = "Document";
var validation = new Validation()
    .IsCpf(document, property, "Tem que ser um CPF válido")
    .IsRg(document, property, "Tem que ser um RG válido")
    .IsCnh(document, property, "Tem que ser um CNH válido")
    .IsCpfRg(document, property, "Tem que ser um CPF ou RG válido")
    .IsCpfRgCnh(document, property, "Tem que ser um CPF, RG ou CNH válido")
    .IsCnpj(document, property, "Tem que ser um CNPJ válido")
    .IsCpfCnpj(document, property, "Tem que ser um CPF ou CNPJ válido");
```

### Double

```csharp
using Tooark.Validations;

double value = 10.5;
double[] list = [10.5, 20.0];
string property = "Double";
var validation = new Validation()
    .IsGreater(value, Comparer, property, "O valor deve ser maior que o valor comparado.")
    .IsGreaterOrEquals(value, Comparer, property, "O valor deve ser maior ou igual que o valor comparado.")
    .IsLower(value, Comparer, property, "O valor deve ser menor que o valor comparado.")
    .IsLowerOrEquals(value, Comparer, property, "O valor deve ser menor ou igual que o valor comparado.")
    .IsBetween(value, Start, End, property, "O valor deve estar entre os valores.")
    .IsNotBetween(value, Start, End, property, "O valor não deve estar entre os valores.")
    .IsMin(value, property, "O valor deve ser o valor mínimo do tipo.")
    .IsNotMin(value, property, "O valor não deve ser o valor mínimo do tipo.")
    .IsMax(value, property, "O valor deve ser o valor máximo do tipo.")
    .IsNotMax(value, property, "O valor não deve ser o valor máximo do tipo.")
    .AreEquals(value, Comparer, property, "Os valores devem ser iguais.")
    .AreNotEquals(value, Comparer, property, "Os valores não devem ser iguais.")
    .Contains(value, list, property, "O valor deve estar na lista.")
    .NotContains(value, list, property, "O valor não deve estar na lista.")
    .All(value, list, property, "Todos os valores da lista devem ser iguais ao valor.")
    .NotAll(value, list, property, "Nem todos os valores da lista podem ser iguais ao valor.")
    .IsNull(value, property, "O valor deve ser nulo.")
    .IsNotNull(value, property, "O valor não deve ser nulo.");
```

### Email

```csharp
using Tooark.Validations;

string email = "exemplo@dominio.com";
string property = "Email";
var validation = new Validation()
    .IsEmail(email, property, "Tem que ser um email válido")
    .IsEmailOrEmpty(email, property, "Tem que ser um email válido ou vazio");
```

### Domínio de Email

```csharp
using Tooark.Validations;

string email = "@domain.com";
string property = "EmailDomain";
var validation = new Validation()
    .IsEmailDomain(email, property, "Tem que ser domínio de email válido")
    .IsEmailDomainOrEmpty(email, property, "Tem que ser domínio de email válido ou vazio");
```

### Float

```csharp
using Tooark.Validations;

float value = 10.5f;
float[] list = [10.5f, 20f];
string property = "Float";
var validation = new Validation()
    .IsGreater(value, Comparer, property, "O valor deve ser maior que o valor comparado.")
    .IsGreaterOrEquals(value, Comparer, property, "O valor deve ser maior ou igual que o valor comparado.")
    .IsLower(value, Comparer, property, "O valor deve ser menor que o valor comparado.")
    .IsLowerOrEquals(value, Comparer, property, "O valor deve ser menor ou igual que o valor comparado.")
    .IsBetween(value, Start, End, property, "O valor deve estar entre os valores.")
    .IsNotBetween(value, Start, End, property, "O valor não deve estar entre os valores.")
    .IsMin(value, property, "O valor deve ser o valor mínimo do tipo.")
    .IsNotMin(value, property, "O valor não deve ser o valor mínimo do tipo.")
    .IsMax(value, property, "O valor deve ser o valor máximo do tipo.")
    .IsNotMax(value, property, "O valor não deve ser o valor máximo do tipo.")
    .AreEquals(value, Comparer, property, "Os valores devem ser iguais.")
    .AreNotEquals(value, Comparer, property, "Os valores não devem ser iguais.")
    .Contains(value, list, property, "O valor deve estar na lista.")
    .NotContains(value, list, property, "O valor não deve estar na lista.")
    .All(value, list, property, "Todos os valores da lista devem ser iguais ao valor.")
    .NotAll(value, list, property, "Nem todos os valores da lista podem ser iguais ao valor.")
    .IsNull(value, property, "O valor deve ser nulo.")
    .IsNotNull(value, property, "O valor não deve ser nulo.");
```

### Guid

```csharp
using Tooark.Validations;

Guid guid = Guid.NewGuid();
Guid[] list = [guid];
string property = "Guid";
var validation = new Validation()
    .AreEquals(guid, Comparer, property, "Os valores devem ser iguais.")
    .AreNotEquals(guid, Comparer, property, "Os valores não devem ser iguais.")
    .Contains(guid, list, property, "O valor deve estar na lista.")
    .NotContains(guid, list, property, "O valor não deve estar na lista.")
    .All(guid, list, property, "Todos os valores da lista devem ser iguais ao valor.")
    .NotAll(guid, list, property, "Nem todos os valores da lista podem ser iguais ao valor.")
    .IsNull(guid, property, "O valor deve ser nulo.")
    .IsNotNull(guid, property, "O valor não deve ser nulo.")
    .IsEmpty(guid, property, "O valor deve ser vazio.")
    .IsNotEmpty(guid, property, "O valor não deve ser vazio.");
```

### Int

```csharp
using Tooark.Validations;

int value = 10;
int[] list = [10, 20];
string property = "Int";
var validation = new Validation()
    .IsGreater(value, Comparer, property, "O valor deve ser maior que o valor comparado.")
    .IsGreaterOrEquals(value, Comparer, property, "O valor deve ser maior ou igual que o valor comparado.")
    .IsLower(value, Comparer, property, "O valor deve ser menor que o valor comparado.")
    .IsLowerOrEquals(value, Comparer, property, "O valor deve ser menor ou igual que o valor comparado.")
    .IsBetween(value, Start, End, property, "O valor deve estar entre os valores.")
    .IsNotBetween(value, Start, End, property, "O valor não deve estar entre os valores.")
    .IsMin(value, property, "O valor deve ser o valor mínimo do tipo.")
    .IsNotMin(value, property, "O valor não deve ser o valor mínimo do tipo.")
    .IsMax(value, property, "O valor deve ser o valor máximo do tipo.")
    .IsNotMax(value, property, "O valor não deve ser o valor máximo do tipo.")
    .AreEquals(value, Comparer, property, "Os valores devem ser iguais.")
    .AreNotEquals(value, Comparer, property, "Os valores não devem ser iguais.")
    .Contains(value, list, property, "O valor deve estar na lista.")
    .NotContains(value, list, property, "O valor não deve estar na lista.")
    .All(value, list, property, "Todos os valores da lista devem ser iguais ao valor.")
    .NotAll(value, list, property, "Nem todos os valores da lista podem ser iguais ao valor.")
    .IsNull(value, property, "O valor deve ser nulo.")
    .IsNotNull(value, property, "O valor não deve ser nulo.");
```

### Link de Vídeo

```csharp
using Tooark.Validations;

string property = "Video";
var validation = new Validation()
    .IsLinkVideo(Value, property, "Tem que ser um link de vídeo válido.")
    .IsLinkVideoYouTube(Value, property, "Tem que ser um link do YouTube.")
    .IsLinkVideoVimeo(Value, property, "Tem que ser um link do Vimeo.")
    .IsLinkVideoDailymotion(Value, property, "Tem que ser um link do Dailymotion.");
```

### Listas

```csharp
using Tooark.Validations;

int[] list = [1, 2, 3];
string property = "Valores";
var validation = new Validation()
    .IsGreater(list, Value, property, "A lista tem que ser maior que o valor permitido.")
    .IsGreaterOrEquals(list, Value, property, "A lista tem que ser maior ou igual que o valor permitido.")
    .IsLower(list, Value, property, "A lista tem que ser menor que o valor permitido.")
    .IsLowerOrEquals(list, Value, property, "A lista tem que ser menor ou igual que o valor permitido.")
    .AreEquals(list, ListComparer, property, "As listas tem que ser iguais.")
    .AreNotEquals(list, ListComparer, property, "As listas não podem ser iguais.")
    .IsNull(list, property, "A lista tem que ser nula.")
    .IsNotNull(list, property, "A lista não pode ser nula.")
    .IsEmpty(list, property, "A lista tem que ser vazia.")
    .IsNotEmpty(list, property, "A lista não pode ser vazia.");
```

### Long

```csharp
using Tooark.Validations;

long value = 10L;
long[] list = [10L, 20L];
string property = "Long";
var validation = new Validation()
    .IsGreater(value, Comparer, property, "O valor deve ser maior que o valor comparado.")
    .IsGreaterOrEquals(value, Comparer, property, "O valor deve ser maior ou igual que o valor comparado.")
    .IsLower(value, Comparer, property, "O valor deve ser menor que o valor comparado.")
    .IsLowerOrEquals(value, Comparer, property, "O valor deve ser menor ou igual que o valor comparado.")
    .IsBetween(value, Start, End, property, "O valor deve estar entre os valores.")
    .IsNotBetween(value, Start, End, property, "O valor não deve estar entre os valores.")
    .IsMin(value, property, "O valor deve ser o valor mínimo do tipo.")
    .IsNotMin(value, property, "O valor não deve ser o valor mínimo do tipo.")
    .IsMax(value, property, "O valor deve ser o valor máximo do tipo.")
    .IsNotMax(value, property, "O valor não deve ser o valor máximo do tipo.")
    .AreEquals(value, Comparer, property, "Os valores devem ser iguais.")
    .AreNotEquals(value, Comparer, property, "Os valores não devem ser iguais.")
    .Contains(value, list, property, "O valor deve estar na lista.")
    .NotContains(value, list, property, "O valor não deve estar na lista.")
    .All(value, list, property, "Todos os valores da lista devem ser iguais ao valor.")
    .NotAll(value, list, property, "Nem todos os valores da lista podem ser iguais ao valor.")
    .IsNull(value, property, "O valor deve ser nulo.")
    .IsNotNull(value, property, "O valor não deve ser nulo.");
```

### Rede (Network)

```csharp
using Tooark.Validations;

string property = "IP";
var validation = new Validation()
    .IsIp(Value, property, "Tem que ser um IP válido.")
    .IsIpv4(Value, property, "Tem que ser um IPV4 válido.")
    .IsIpv6(Value, property, "Tem que ser um IPV6 válido.")
    .IsMacAddress(Value, property, "Tem que ser um MacAddress válido.");
```

### Objeto

```csharp
using Tooark.Validations;

object obj = new object();
string property = "Objeto";
var validation = new Validation()
    .AreEquals(obj, Comparer, property, "Os objetos devem ser iguais.")
    .AreNotEquals(obj, Comparer, property, "Os objetos não devem ser iguais.")
    .IsNull(obj, property, "O objeto deve ser nulo.")
    .IsNotNull(obj, property, "O objeto não deve ser nulo.");
```

### Protocolo

```csharp
using Tooark.Validations;

string property = "Protocolo";
var validation = new Validation()
    .IsUrl(Protocol, property, "O protocolo deve ser uma Url válida.")
    .IsFtp(Protocol, property, "O protocolo deve ser um Ftp válido.")
    .IsSftp(Protocol, property, "O protocolo deve ser um Sftp válido.")
    .IsProtocolFtp(Protocol, property, "O protocolo deve ser um ProtocolFtp válido.")
    .IsHttp(Protocol, property, "O protocolo deve ser um Http válido.")
    .IsHttps(Protocol, property, "O protocolo deve ser um Https válido.")
    .IsProtocolHttp(Protocol, property, "O protocolo deve ser um ProtocolHttp válido.")
    .IsImap(Protocol, property, "O protocolo deve ser um Imap válido.")
    .IsPop3(Protocol, property, "O protocolo deve ser um Pop3 válido.")
    .IsProtocolEmailReceiver(Protocol, property, "O protocolo deve ser um ProtocolEmailReceiver válido.")
    .IsSmtp(Protocol, property, "O protocolo deve ser um Smtp válido.")
    .IsProtocolEmailSender(Protocol, property, "O protocolo deve ser um ProtocolEmailSender válido.")
    .IsWs(Protocol, property, "O protocolo deve ser um Ws válido.")
    .IsWss(Protocol, property, "O protocolo deve ser um Wss válido.")
    .IsProtocolWebSocket(Protocol, property, "O protocolo deve ser um ProtocolWebSocket válido.");
```

### Regex

```csharp
using Tooark.Validations;

string property = "Email";
var validation = new Validation()
    .Match(Value, Pattern, property, "O valor deve corresponder ao padrão.")
    .NotMatch(Value, Pattern, property, "O valor não deve corresponder ao padrão.");

// Só a resposta, sem notificação: mesmo cache e tempo limite, falso quando o tempo acaba
bool corresponde = Validation.IsMatch(Value, Pattern);
```

### String

```csharp
using Tooark.Validations;

string value = "exemplo";
string[] list = ["exemplo", "amostra"];
string property = "Texto";
var validation = new Validation()
    .IsGreater(value, Comparer, property, "O tamanho da string do valor deve ser maior que o valor comparado.")
    .IsGreaterOrEquals(value, Comparer, property, "O tamanho da string do valor deve ser maior ou igual que o valor comparado.")
    .IsLower(value, Comparer, property, "O tamanho da string do valor deve ser menor que o valor comparado.")
    .IsLowerOrEquals(value, Comparer, property, "O tamanho da string do valor deve ser menor ou igual que o valor comparado.")
    .IsBetween(value, Start, End, property, "O tamanho da string do valor deve estar entre os valores.")
    .IsNotBetween(value, Start, End, property, "O tamanho da string do valor não deve estar entre os valores.")
    .AreEquals(value, Comparer, property, "Os valores devem ser iguais.")
    .AreNotEquals(value, Comparer, property, "Os valores não devem ser iguais.")
    .Contains(value, list, property, "O valor deve estar na lista.")
    .NotContains(value, list, property, "O valor não deve estar na lista.")
    .IsNull(value, property, "O valor deve ser nulo.")
    .IsNotNull(value, property, "O valor não deve ser nulo.")
    .IsNullOrEmpty(value, property, "O valor deve ser nulo ou vazio.")
    .IsNotNullOrEmpty(value, property, "O valor não deve ser nulo ou vazio.")
    .IsNullOrWhiteSpace(value, property, "O valor deve ser nulo, vazio ou espaço em branco.")
    .IsNotNullOrWhiteSpace(value, property, "O valor não deve ser nulo, vazio ou espaço em branco.");
```

### TimeSpan

```csharp
using Tooark.Validations;

TimeSpan value = TimeSpan.FromHours(2);
TimeSpan[] list = [value];
string property = "Duração";
var validation = new Validation()
    .IsGreater(value, Comparer, property, "O valor deve ser maior que o valor comparado.")
    .IsGreaterOrEquals(value, Comparer, property, "O valor deve ser maior ou igual que o valor comparado.")
    .IsLower(value, Comparer, property, "O valor deve ser menor que o valor comparado.")
    .IsLowerOrEquals(value, Comparer, property, "O valor deve ser menor ou igual que o valor comparado.")
    .IsBetween(value, Start, End, property, "O valor deve estar entre os valores.")
    .IsNotBetween(value, Start, End, property, "O valor não deve estar entre os valores.")
    .IsMin(value, property, "O valor deve ser o valor mínimo do tipo.")
    .IsNotMin(value, property, "O valor não deve ser o valor mínimo do tipo.")
    .IsMax(value, property, "O valor deve ser o valor máximo do tipo.")
    .IsNotMax(value, property, "O valor não deve ser o valor máximo do tipo.")
    .AreEquals(value, Comparer, property, "Os valores devem ser iguais.")
    .AreNotEquals(value, Comparer, property, "Os valores não devem ser iguais.")
    .Contains(value, list, property, "O valor deve estar na lista.")
    .NotContains(value, list, property, "O valor não deve estar na lista.")
    .All(value, list, property, "Todos os valores da lista devem ser iguais ao valor.")
    .NotAll(value, list, property, "Nem todos os valores da lista podem ser iguais ao valor.")
    .IsNull(value, property, "O valor deve ser nulo.")
    .IsNotNull(value, property, "O valor não deve ser nulo.");
```

### Tipos

```csharp
using Tooark.Validations;

string value = "abc";
string zipCode = "10000-000";
string property = "Tipos";
var validation = new Validation()
    .IsGuid(value, property, "Tem que ser um Guid válido.")
    .IsLetter(value, property, "Tem que ser letras.")
    .IsLetterLower(value, property, "Tem que ser letras minúsculas.")
    .IsLetterUpper(value, property, "Tem que ser letras maiúsculas.")
    .IsNumeric(value, property, "Tem que ser números.")
    .IsLetterNumeric(value, property, "Tem que ser letras ou números.")
    .IsHexadecimal(value, property, "Tem que ser hexadecimal.")
    .IsZipCode(zipCode, property, "Tem que ser um código postal.")
    .IsBase64(value, property, "Tem que ser um Base64.")
    .IsPassword(value, property, "Tem que ser uma senha complexa.")
    .IsPassword(value, 10, property, "Tem que ser uma senha complexa e com no mínimo 10 caracteres.")
    .IsCulture(value, property, "Tem que ser uma cultura.")
    .IsCultureIgnoreCase(value, property, "Tem que ser uma cultura ignorando case sensitive.");
```

---

## 📚 Métodos Disponíveis

A biblioteca `Tooark.Validations` oferece uma ampla gama de métodos de validação, incluindo:

- `Join`: Agrega as notificações das validações informadas que estiverem inválidas.

- `All`: Validação de que todos os valores de uma lista são iguais ao valor.
- `AreEquals`: Validação de valores ou listas iguais. String comparada com `int` tem o tamanho comparado.
- `AreNotEquals`: Validação de valores ou listas diferentes. String comparada com `int` tem o tamanho comparado.
- `Contains`: Validação de que uma lista contém o valor, ou de que uma string contém outra.
- `IsBase64`: Validação de data URL em Base64 (`data:{mime};base64,{dados}`). O conteúdo depois da vírgula não é verificado.
- `IsBetween`: Validação de valor entre dois valores ou tamanho da string está entre dois tamanhos.
- `IsCnh`: Validação de CNH.
- `IsCnpj`: Validação de CNPJ.
- `IsCpf`: Validação de CPF.
- `IsCpfCnpj`: Validação de CPF ou CNPJ.
- `IsCpfRg`: Validação de CPF ou RG.
- `IsCpfRgCnh`: Validação de CPF, RG ou CNH.
- `IsCulture`: Validação de Cultura.
- `IsCultureIgnoreCase`: Validação de Cultura ignorando maiúsculas e minúsculas.
- `IsEmail`: Validação de e-mail.
- `IsEmailDomain`: Validação de domínio de e-mail.
- `IsEmailDomainOrEmpty`: Validação de domínio de e-mail ou vazio. Aceita valor ausente.
- `IsEmailOrEmpty`: Validação de e-mail ou vazio. Aceita valor ausente.
- `IsEmpty`: Validação se é vazia.
- `IsFalse`: Validação de valor falso.
- `IsFtp`: Validação de FTP.
- `IsGreater`: Validação de valor, tamanho da string ou tamanho da lista maior.
- `IsGreaterOrEquals`: Validação de valor, tamanho da string ou tamanho da lista maior ou igual.
- `IsGuid`: Validação de GUID.
- `IsHexadecimal`: Validação de hexadecimal.
- `IsHttp`: Validação de HTTP.
- `IsHttps`: Validação de HTTPS.
- `IsImap`: Validação de IMAP.
- `IsIp`: Validação de endereço IPV4 ou IPV6.
- `IsIpv4`: Validação de endereço IPV4.
- `IsIpv6`: Validação de endereço IPV6.
- `IsLetter`: Validação de apenas letras.
- `IsLetterLower`: Validação de apenas letras minúsculas.
- `IsLetterNumeric`: Validação de letras e números.
- `IsLetterUpper`: Validação de apenas letras maiúsculas.
- `IsLinkVideo`: Validação de link de vídeo do YouTube, Vimeo ou Dailymotion.
- `IsLinkVideoDailymotion`: Validação de link de vídeo do Dailymotion.
- `IsLinkVideoVimeo`: Validação de link de vídeo do Vimeo.
- `IsLinkVideoYouTube`: Validação de link de vídeo do YouTube.
- `IsLower`: Validação de valor, tamanho da string ou tamanho da lista menor.
- `IsLowerOrEquals`: Validação de valor, tamanho da string ou tamanho da lista menor ou igual.
- `IsMacAddress`: Validação de endereço MAC.
- `IsMax`: Validação de valor máximo.
- `IsMin`: Validação de valor mínimo.
- `IsNotBetween`: Validação de valor não está entre dois valores ou tamanho da string não está entre dois tamanhos.
- `IsNotEmpty`: Validação se não é vazia.
- `IsNotMax`: Validação de valor não máximo.
- `IsNotMin`: Validação de valor não mínimo.
- `IsNotNull`: Validação se não é nulo.
- `IsNotNullOrEmpty`: Validação se não é nulo ou vazio.
- `IsNotNullOrWhiteSpace`: Validação se não é nulo, vazio ou espaço em branco.
- `IsNull`: Validação se é nulo.
- `IsNullOrEmpty`: Validação se é nulo ou vazio.
- `IsNullOrWhiteSpace`: Validação se é nulo, vazio ou espaço em branco.
- `IsNumeric`: Validação de apenas números.
- `IsPassword`: Validação de senha complexa: minúscula, maiúscula, número e carácter especial, com no mínimo 8
  caracteres (`length` menor assume 8).
- `IsPop3`: Validação de POP3.
- `IsProtocolEmailReceiver`: Validação de Protocolo de Recebimento de E-mail.
- `IsProtocolEmailSender`: Validação de Protocolo de Envio de E-mail.
- `IsProtocolFtp`: Validação de Protocolo FTP.
- `IsProtocolHttp`: Validação de Protocolo HTTP.
- `IsProtocolWebSocket`: Validação de Protocolo WebSocket.
- `IsRg`: Validação de RG.
- `IsSftp`: Validação de SFTP.
- `IsSmtp`: Validação de SMTP.
- `IsTrue`: Validação de valor verdadeiro.
- `IsUrl`: Validação de URL.
- `IsWs`: Validação de WS.
- `IsWss`: Validação de WSS.
- `IsZipCode`: Validação de Código Postal.
- `Match`: Validação de valor correspondente a um padrão.
- `NotAll`: Validação de que nem todos os valores de uma lista são iguais ao valor.
- `NotContains`: Validação de que uma lista não contém o valor, ou de que uma string não contém outra.
- `NotMatch`: Validação de valor não correspondente a um padrão.

Para uma lista completa de métodos e suas descrições, consulte a documentação XML gerada com a biblioteca.

---

## 💬 Mensagens de Erro

A classe estática `ValidationErrorMessages` reúne as mensagens padrão das validações. Cada método devolve uma
**chave de tradução**, e não o texto final, no formato `Validation.{Regra};{Propriedade}`, seguido dos
parâmetros da regra quando ela os tem (`;{valor}`) — a propriedade tem os espaços removidos.

```csharp
ValidationErrorMessages.BooleanIsFalse("Ativo");   // "Validation.IsNotFalse;Ativo"
ValidationErrorMessages.IsGreater("Idade", "18");  // "Validation.IsNotGreater;Idade;18"
```

As sobrecargas sem o parâmetro `message` usam essas chaves; as sobrecargas com `message` usam o texto que
você informar, sem passar por elas.

Os formatadores `Field*` montam as chaves de campo que os value objects, as entidades e a integração com o
ASP.NET Core emitem, para a chave nunca ser digitada à mão — um erro de digitação como `Field.Invalido;Email`
compila e só quebra a tradução em execução. Desde a v4.8.0 os pacotes do Tooark os usam internamente; as chaves
são as mesmas.

```csharp
ValidationErrorMessages.FieldInvalid("Email");         // "Field.Invalid;Email"
ValidationErrorMessages.FieldRequired("Email");        // "Field.Required;Email"
ValidationErrorMessages.FieldEmpty("Id");              // "Field.Empty;Id"
ValidationErrorMessages.FieldChangeBlocked("Id");      // "Field.ChangeBlocked;Id"
```

---

## ⚠️ Códigos de Erro

Cada notificação carrega um código que identifica a família da validação. Os códigos em uso:

| Família        | Códigos                     |
| -------------- | --------------------------- |
| Booleano       | `T.VLD.BOO1`, `T.VLD.BOO2`  |
| Datas          | `T.VLD.DTT1`, `T.VLD.DTT2`  |
| Decimal        | `T.VLD.DEC1`, `T.VLD.DEC2`  |
| Documentos     | `T.VLD.DOC1`                |
| Double         | `T.VLD.DBL1`, `T.VLD.DBL2`  |
| Float          | `T.VLD.FLT1`, `T.VLD.FLT2`  |
| Guid           | `T.VLD.GUI1` a `T.VLD.GUI4` |
| Int            | `T.VLD.INT1`, `T.VLD.INT2`  |
| Listas         | `T.VLD.LST1` a `T.VLD.LST6` |
| Long           | `T.VLD.LNG1`, `T.VLD.LNG2`  |
| Objeto         | `T.VLD.OBJ1`                |
| Regex          | `T.VLD.RGX1`                |
| String         | `T.VLD.STR1` a `T.VLD.STR7` |
| TimeSpan       | `T.VLD.TMS1`, `T.VLD.TMS2`  |
| Validação nula | `T.VLD.NUL1`                |

Duas observações importantes para quem filtra notificações por código:

- **As validações baseadas em expressão regular compartilham o `T.VLD.RGX1`**: Email, Rede, Protocolo, Tipos
  e Link de Vídeo.
- **`T.VLD.DOC1` cobre todas as validações de documento**, todas com dígito verificador: `IsCpf`, `IsCnpj`,
  `IsRg`, `IsCnh`, `IsCpfCnpj`, `IsCpfRg` e `IsCpfRgCnh`. Na v3.3.4 essas validações usavam `T.VLD.RGX1`.

---

## 📋 Dependências

| Dependência                                                                   | Versão | Uso                                  |
| ----------------------------------------------------------------------------- | ------ | ------------------------------------ |
| [`Tooark.Notifications`](https://www.nuget.org/packages/Tooark.Notifications) | 5.x    | `Notification`, base de `Validation` |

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

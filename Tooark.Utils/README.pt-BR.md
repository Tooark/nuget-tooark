# Tooark.Utils

Biblioteca de funções utilitárias gerais que auxiliam no desenvolvimento, incluindo métodos para manipulação de strings, arquivos, idiomas e listas localizadas.

📖 **Documentação:** [Tooark.Utils no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.utils.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Utils/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Instalação](#-instalação)
- [Utilitários](#-utilitários)
  - [FileConvert](#1-conversão-de-arquivos-e-extração-de-extensões)
  - [FileValid](#2-validação-de-arquivos)
  - [FileSignature](#3-assinatura-de-arquivos)
  - [GenerateString](#4-geração-de-strings)
  - [GetInfo](#5-busca-de-informações)
  - [Language](#6-idiomas)
  - [Normalize](#7-normalização)
  - [UtilErrorMessages](#8-mensagens-de-erro)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Dependências](#-dependências)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Utils
```

---

## 🧰 Utilitários

Os utilitários disponíveis são:

### 1. Conversão de Arquivos e Extração de Extensões

**Funcionalidade:**
Conversão de arquivos e extração de extensões.

**Métodos:**

- `ToMemoryStream(string? stringFile, long maxBytes = 0)`: Converte uma string base64 para `MemoryStream`.
- `CopyToMemoryStream(Stream? stream, long maxBytes = 0)`: Copia o conteúdo de um `Stream` para um `MemoryStream`.
- `CopyToMemoryStreamAsync(Stream? stream, long maxBytes = 0, CancellationToken cancellationToken = default)`: Copia o conteúdo de um `Stream` para um `MemoryStream` de forma assíncrona.
- `Extension(string? stringFile)`: Extrai a extensão do arquivo de uma string base64.
- `ExtensionFromFileName(string? fileName)`: Extrai a extensão a partir do nome do arquivo.

`CopyToMemoryStream`, `CopyToMemoryStreamAsync` e `ExtensionFromFileName` existem desde a v4.11.0.

**Constante:**

- `DefaultMaxBytes`: Tamanho máximo padrão do conteúdo convertido. 5242880 bytes (5MB).

A chave da mensagem de erro do limite está em [`UtilErrorMessages`](#8-mensagens-de-erro).

**Comportamento:**

- A cópia de um `Stream` começa na **posição atual** da origem e leva o conteúdo binário até o fim. A origem não é fechada: quem abriu o fluxo é quem o descarta. O `MemoryStream` retornado já vem posicionado no início.
- A conversão retorna `null` quando o fluxo é nulo, está vazio ou já foi lido até o fim, e quando a string não contém um base64 válido.
- **Limite de tamanho**: acima de `maxBytes` é lançada uma `PayloadTooLargeException` (HTTP 413), com a mensagem `File.SizeExceeded;{limite}`. Valor não positivo aplica `DefaultMaxBytes`; o teto absoluto é `int.MaxValue`, que é o que um `MemoryStream` comporta. Em uma string, o limite é conferido pelo comprimento do trecho base64, **antes** de reservar memória. Em um `Stream` que informa o tamanho, o excesso também é recusado antes de qualquer alocação; nos demais, como o corpo de uma requisição, o limite é conferido bloco a bloco durante a cópia.
- A string precisa trazer o marcador `;base64,`, e o conteúdo é lido logo depois dele. Um `base64,` solto em outra posição não é aceito.
- A extensão extraída de uma string base64 vem do tipo declarado no formato `data:tipo/extensao;base64,conteudo`, e o tipo pode trazer parâmetros (`data:image/png;charset=utf-8;base64,...`).
- A extensão extraída de um nome de arquivo é o que vem depois do último ponto. O que vier antes de um separador de diretório é descartado.
- **A extensão é validada**: só passam letras e dígitos ASCII, com no máximo dez caracteres. Qualquer outra coisa resulta em `null`. Como a extensão vem do que o cliente declarou — o nome do arquivo ou o tipo da data URL — sem essa validação o retorno poderia carregar separador de diretório, marcação ou texto de tamanho arbitrário para dentro de quem a consome. Tipos MIME que não têm forma de extensão, como `image/svg+xml` e `application/vnd.ms-excel`, resultam em `null`.
- A extensão é sempre retornada em maiúsculas e sem o ponto inicial. Ela reflete o que foi **declarado**, e não o conteúdo real do arquivo.

**Métodos com `IFormFile`:**

Os três métodos do `FileConvert` que recebiam um `IFormFile` **foram removidos na v5**, junto com a dependência do pacote no `Microsoft.AspNetCore.Http` 2.x: o `IFormFile` é um tipo do ASP.NET Core, e o pacote só referenciava o ASP.NET Core por causa deles. Estavam obsoletos desde a v4.11.0, que trouxe os substitutos. As versões que recebem uma string (`ToMemoryStream(string?)` e `Extension(string?)`) continuam.

| Removido                                                   | Com `IFormFile` (`Tooark.AspNetCore.Files`) | Sem `IFormFile`                   |
| ---------------------------------------------------------- | ------------------------------------------- | --------------------------------- |
| `ToMemoryStream(IFormFile?, long)`                         | `arquivo.ToMemoryStream()`                  | `CopyToMemoryStream(stream)`      |
| `ToMemoryStreamAsync(IFormFile?, long, CancellationToken)` | `arquivo.ToMemoryStreamAsync()`             | `CopyToMemoryStreamAsync(stream)` |
| `Extension(IFormFile?)`                                    | `arquivo.GetExtension()`                    | `ExtensionFromFileName(nome)`     |

Em uma aplicação ASP.NET Core, use as extensões de `IFormFile` do [`Tooark.AspNetCore`](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.AspNetCore), que aplicam as mesmas regras. Fora dela, use as versões por `Stream` e por nome de arquivo.

[**Exemplo de Uso**](#conversão-de-arquivos-e-extração-de-extensões)

### 2. Validação de Arquivos

**Funcionalidade:**
Verificação da validade de arquivos.

**Métodos:**

- `IsImageFile(string? fileName, long length, long maxBytes = 0)`: Verifica, pelo nome e pelo tamanho, se o arquivo é uma imagem válida.
- `IsDocumentFile(string? fileName, long length, long maxBytes = 0)`: Verifica, pelo nome e pelo tamanho, se o arquivo é um documento válido.
- `IsVideoFile(string? fileName, long length, long maxBytes = 0)`: Verifica, pelo nome e pelo tamanho, se o arquivo é um vídeo válido.
- `IsCustomFile(string? fileName, long length, long maxBytes = 0, string[]? permittedExtensions = null)`: Verifica, pelo nome e pelo tamanho, se o arquivo é válido para extensões personalizadas.
- `IsImageFile(string? fileName, Stream content, long maxBytes = 0)`: Verifica, pelo nome, pelo tamanho e pelo **conteúdo**, se o arquivo é uma imagem válida.
- `IsDocumentFile(string? fileName, Stream content, long maxBytes = 0)`: Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é um documento válido.
- `IsVideoFile(string? fileName, Stream content, long maxBytes = 0)`: Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é um vídeo válido.
- `IsCustomFile(string? fileName, Stream content, IReadOnlyCollection<EFileFormat> permittedFormats, long maxBytes = 0)`: Verifica, pelo nome, pelo tamanho e pelo conteúdo, se o arquivo é de um dos formatos informados.

Os quatro com `length` existem desde a v4.11.0; os quatro com `Stream`, desde a v5. `fileName` é o nome do arquivo, de onde sai a extensão, `length` é o tamanho dele em bytes, `content` é o conteúdo e `maxBytes` é o tamanho máximo aceito.

**Comportamento:**

- As versões com `length` consideram o **tamanho** e a **extensão declarada no nome do arquivo**. Não inspecionam o conteúdo: um `foto.jpg` que é um HTML passa por elas.
- As versões com `Stream` também conferem o **conteúdo** pela assinatura ([`FileSignature`](#3-assinatura-de-arquivos)): o formato real precisa ser um dos da categoria, e a extensão do nome precisa ser uma das desse formato. A imagem precisa ser JPEG, PNG, GIF, BMP ou WebP; o documento, PDF, ZIP (o contêiner do `.DOCX`, do `.XLSX` e do `.PPTX`), Compound File (o do `.DOC`, do `.XLS` e do `.PPT`) ou texto puro (`.TXT`, `.CSV`, `.LOG`); o vídeo, AVI, MP4, MPEG ou ASF (o contêiner do `.WMV`). Um PNG chamado `foto.jpg`, um SVG chamado `foto.png` e um texto que começa como HTML chamado `notas.txt` são recusados. Use estas quando o arquivo vem de quem não é confiável.
- Com `Stream`, o tamanho é o que resta a partir da posição atual, e o fluxo volta para essa posição depois da conferência. O fluxo precisa permitir leitura e busca (senão, `ArgumentException`; um fluxo nulo lança `ArgumentNullException`): copie antes o corpo de uma requisição com o `FileConvert.CopyToMemoryStream`, que também limita o tamanho. A assinatura confirma o formato, e não que o arquivo está íntegro ou é seguro de abrir.
- O `IsCustomFile` com `Stream` confere só os formatos informados: a extensão do nome precisa ser uma das do formato encontrado, e não há lista de categoria. Um `permittedFormats` vazio recusa qualquer arquivo, um nulo lança `ArgumentNullException`, e o `EFileFormat.Unknown` na lista não tem efeito.
- As extensões de imagem são `.JPG`, `.JPEG`, `.PNG`, `.GIF`, `.BMP` e `.WEBP`; as de documento, `.TXT`, `.CSV`, `.LOG`, `.PDF`, `.DOC`, `.DOCX`, `.XLS`, `.XLSX`, `.PPT` e `.PPTX`; as de vídeo, `.AVI`, `.MP4`, `.MPG`, `.MPEG` e `.WMV`.
- O `.SVG` não está na lista de imagens desde a v5: é um XML que pode carregar script. Para aceitá-lo, informe a lista no `IsCustomFile`, com o `.svg` e as demais extensões aceitas.
- O tamanho máximo padrão é 5242880 bytes (5MB), aplicado quando `maxBytes` é zero ou negativo. Um arquivo com `length` zero ou negativo é inválido.
- As extensões personalizadas são comparadas sem diferenciar maiúsculas de minúsculas e podem ser informadas **com ou sem o ponto inicial**: `"pdf"` e `".PDF"` têm o mesmo efeito.
- Se `permittedExtensions` for nulo, vazio ou contiver apenas entradas em branco, todas as extensões de imagem, documento e vídeo são aceitas.

**Métodos com `IFormFile`:**

Os quatro métodos do `FileValid` que recebiam um `IFormFile` **foram removidos na v5**, pelo mesmo motivo dos [métodos do `FileConvert`](#1-conversão-de-arquivos-e-extração-de-extensões). Estavam obsoletos desde a v4.11.0.

| Removido                                | Com `IFormFile` (`Tooark.AspNetCore.Files`) | Sem `IFormFile`                 |
| --------------------------------------- | ------------------------------------------- | ------------------------------- |
| `IsImage(IFormFile?, long)`             | `arquivo.IsImage()`                         | `IsImageFile(nome, tamanho)`    |
| `IsDocument(IFormFile?, long)`          | `arquivo.IsDocument()`                      | `IsDocumentFile(nome, tamanho)` |
| `IsVideo(IFormFile?, long)`             | `arquivo.IsVideo()`                         | `IsVideoFile(nome, tamanho)`    |
| `IsCustom(IFormFile?, long, string[]?)` | `arquivo.IsCustom()`                        | `IsCustomFile(nome, tamanho)`   |

O parâmetro do tamanho máximo, que nos métodos removidos se chamava `fileSize`, chama-se `maxBytes` nos substitutos: quem o informa pelo nome (`fileSize: ...`) precisa trocá-lo na migração.

Para conferir o conteúdo de um `IFormFile`, o `Tooark.AspNetCore.Files` tem o `IsImageContent()`, o `IsDocumentContent()`, o `IsVideoContent()` e o `IsCustomContent(formatos)`, que aplicam as versões com `Stream` ao conteúdo enviado.

[**Exemplo de Uso**](#validação-de-arquivos)

### 3. Assinatura de Arquivos

**Funcionalidade:**
Reconhece o formato real de um arquivo pelos primeiros bytes do conteúdo (a assinatura, ou "magic bytes"), sem
confiar no nome nem no tipo declarado.

**Métodos:**

- `Detect(ReadOnlySpan<byte> header)`: Reconhece o formato pelo início do conteúdo.
- `Detect(Stream stream)` / `DetectAsync(Stream stream, CancellationToken cancellationToken = default)`: Reconhece o formato pelos primeiros bytes de um fluxo, sem consumi-lo.
- `GetMimeType(EFileFormat format)`: O tipo MIME do formato, como `image/jpeg`, para o `Content-Type` de quem serve o arquivo. `null` para `Unknown`.
- `GetExtension(EFileFormat format)`: A extensão usual do formato, em minúsculas e com o ponto inicial, como `.jpg`, para nomear o arquivo guardado pelo formato real. Para `Zip` e `CompoundFile`, que guardam vários tipos de documento, é a do contêiner (`.zip` e `.cfb`). `null` para `Unknown`.
- `MatchesExtension(EFileFormat format, string? fileName)`: Se a extensão do nome é uma das usadas pelo formato, sem diferenciar maiúsculas de minúsculas.

**Comportamento:**

- **Por quê:** a extensão e o `Content-Type` vêm de quem envia o arquivo e podem ser qualquer coisa. Um `foto.jpg` pode ser um SVG com script, um HTML ou um PDF, e um decodificador que adivinha o formato pelo conteúdo (o ImageMagick, o FFmpeg, um navegador sem `X-Content-Type-Options: nosniff`) interpreta o que os bytes são, e não o que o nome diz. Conferir a assinatura antes de decodificar fecha essa porta.
- Só os primeiros 512 bytes (`FileSignature.HeaderLength`) são lidos. As versões com fluxo começam na posição atual e devolvem o fluxo para ela, então quem chamou continua a leitura do mesmo ponto; o fluxo precisa permitir leitura e busca (senão, `ArgumentException`).
- O resultado é um `EFileFormat` (`Tooark.Utils.Enums`), ou `EFileFormat.Unknown` quando nenhuma assinatura confere ou o conteúdo está vazio.
- Os contêineres ISO são separados pelas marcas da caixa `ftyp`: HEIC (HEIF com HEVC, as fotos do iPhone), HEIF genérico, AVIF, MP4, QuickTime e 3GPP. O contêiner RIFF é WebP ou AVI; o cabeçalho EBML é WebM ou Matroska, pelo DocType.
- O HTML é reconhecido pelas mesmas marcas que os navegadores usam (`<!DOCTYPE html`, `<html`, `<script`, `<iframe`, entre outras), e o SVG pelo elemento `<svg` no início, depois de um prólogo XML, de um comentário ou de um doctype, dentro dos primeiros 512 bytes, ou só pelo doctype do SVG; um comentário no início sem `<svg` é HTML, como o navegador o lê. Os dois são conferidos antes do texto puro, também em UTF-16 com a marca de ordem.
- Texto puro é o conteúdo sem o byte nulo e sem caracteres de controle além de tabulação, tabulação vertical, quebras de linha e avanço de página, em qualquer codificação de 8 bits (inclusive o Windows-1252 dos CSVs exportados pelo Excel), ou que começa com a marca de ordem do UTF-16. O caractere de escape (ESC, `0x1B`) é um caractere de controle: um `.log` ou `.txt` com sequências de cor de terminal (ANSI) nos primeiros 512 bytes não é texto puro, sai como `Unknown` e é recusado onde só texto é aceito.
- A assinatura confirma o formato, e não que o arquivo está íntegro ou é seguro: um JPEG truncado continua sendo `Jpeg`, e só o decodificador descobre o defeito.

| Grupo                       | Formatos                                                                 |
| --------------------------- | ------------------------------------------------------------------------ |
| Imagens                     | `Jpeg`, `Png`, `Gif`, `WebP`, `Bmp`, `Tiff`, `Heic`, `Heif`, `Avif`      |
| Documentos e conteúdo ativo | `Pdf`, `PostScript`, `Svg`, `Xml`, `Html`, `Zip`, `CompoundFile`, `Text` |
| Vídeo                       | `Mp4`, `QuickTime`, `ThreeGpp`, `WebM`, `Matroska`, `Avi`, `Mpeg`, `Asf` |

[**Exemplo de Uso**](#assinatura-de-arquivos)

### 4. Geração de Strings

**Funcionalidade:**
Geração de strings segundo critérios específicos e aleatórios.

**Métodos:**

- `Sequential(int number)`: Converte um número inteiro em uma representação equivalente alfabética do número.
- `Password(int len = 12, bool upper = true, bool lower = true, bool number = true, bool special = true, bool similarity = false)`: Gera uma string com critérios específicos.
- `Hexadecimal(int sizeToken = 128)`: Gera uma string hexadecimal aleatória.
- `GuidCode()`: Gera uma string Guid sem hífens, em maiúsculas, com 32 caracteres.

> **Mudou na v5:** o `Token(int length = 256)` da linha 4.x foi removido. Ele gerava só o texto, sem hash nem
> verificação. Use o `SecureToken.Create()` do `Tooark.Securities`, que acompanha `Hash` e `Verify` em tempo
> constante.

**Comportamento:**

- `Sequential` retorna **letras maiúsculas**, e uma string vazia quando o número não é positivo.
- `Password` usa um gerador criptográfico e garante ao menos um caractere de cada tipo ativado. Comprimentos menores que 8 são elevados para 8, e se todos os tipos forem desativados, todos são reativados.
- Com `similarity` em `false` (o padrão), o `Password` deixa de fora os caracteres parecidos entre si (`I`, `O`, `l` e `0`) e usa o conjunto reduzido de especiais `@#$%&*_`. Com `true`, usa os conjuntos completos, com os especiais `@#$%&*!()[]{},.;<>:_-|`.
- `Hexadecimal` retorna **exatamente** o tamanho solicitado, em maiúsculas, inclusive para tamanhos ímpares. Valores menores que 2 são elevados para 2.

[**Exemplo de Uso**](#geração-de-strings)

### 5. Busca de Informações

**Funcionalidade:**
Obtenção de informações localizadas de uma lista de objetos. O tipo da lista precisa ter a propriedade `LanguageCode` e a propriedade buscada.

**Métodos:**

- `Name<T>(IList<T>? list, string? languageCode = null)`: Obtém o nome localizado de uma lista de objetos.
- `Title<T>(IList<T>? list, string? languageCode = null)`: Obtém o título localizado de uma lista de objetos.
- `Description<T>(IList<T>? list, string? languageCode = null)`: Obtém a descrição localizada de uma lista de objetos.
- `Keywords<T>(IList<T>? list, string? languageCode = null)`: Obtém as palavras-chave localizadas de uma lista de objetos.
- `Custom<T>(IList<T>? list, string property, string? languageCode = null)`: Obtém um valor localizado de uma propriedade em uma lista de objetos.

**Comportamento:**

- Quando `languageCode` não é informado, o **idioma atual** é usado.
- A busca tenta o idioma solicitado, depois o idioma padrão da aplicação, e por fim o primeiro item da lista.
- A comparação do `LanguageCode` é exata e diferencia maiúsculas de minúsculas: `pt-br` não encontra um item com `pt-BR`.
- Lista nula ou vazia, e propriedade com valor nulo, resultam em uma string vazia.
- Propriedades que não são `string` são convertidas com `ToString()`.
- Se `LanguageCode` ou a propriedade buscada não existir no tipo, ou se o `property` do `Custom` estiver em branco, é lançada uma `GetInfoException`, com a mensagem `NotFound.Property;{nome}` (`null` como nome quando ele está em branco). O tipo é conferido antes da lista, então isso acontece mesmo com lista nula ou vazia.

[**Exemplo de Uso**](#busca-de-informações)

### 6. Idiomas

**Funcionalidade:**
Gerenciamento de idiomas.

**Membros:**

- `Default`: O código de idioma padrão usado na aplicação. Padrão "en-US".
- `Current`: O código de idioma atual do ambiente de execução.
- `CurrentCulture`: A cultura atual do ambiente de execução.
- `SetCulture(string? culture)`: Define a cultura atual usando o nome da cultura no formato `xx-XX`.
- `SetCulture(CultureInfo? culture)`: Define a cultura atual usando um objeto `CultureInfo`.
- `Instance`: A implementação de `ILanguage` usada, substituível em testes. Rejeita valor nulo com `ArgumentNullException`.

A interface `Tooark.Utils.Interfaces.ILanguage` expõe `DefaultLanguage`, `CurrentLanguage`, `CurrentCultureInfo`, `SetCultureInfo(string?)` e `SetCultureInfo(CultureInfo?)`.

**Comportamento:**

- O idioma atual acompanha a cultura do **fluxo de execução** (`CultureInfo.CurrentCulture`), e não um estado global do processo. Em uma aplicação web, cada requisição enxerga apenas a própria cultura.
- O nome da cultura é aceito sem diferenciar maiúsculas de minúsculas: `"pt-br"` é normalizado para `"pt-BR"`.
- Nome nulo ou em branco, fora do formato `xx-XX` (duas letras, hífen, duas letras) ou que o .NET não reconhece (`CultureNotFoundException`), e um `CultureInfo` nulo, resultam na cultura padrão da aplicação. Se um nome bem formado que não é de uma cultura real, como `jp-JP`, é reconhecido depende dos dados de cultura do runtime: com o ICU, ele é aceito como está.
- `SetCulture` também define `CultureInfo.CurrentUICulture`.
- Sem o ICU, em modo invariante, o das imagens Alpine e chiseled do .NET, só a cultura invariante é aceita por padrão: `SetCulture` aplica essa cultura para qualquer nome, `Current` fica vazio, e as mensagens saem em inglês. O README do [Tooark.Extensions](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Extensions/README.pt-BR.md#️-configuração) diz como ter as traduções nessas imagens.

[**Exemplo de Uso**](#idiomas)

### 7. Normalização

**Funcionalidade:**
Normalização de strings. Remove espaços e pontuação, converte para maiúscula e translitera caracteres especiais.

**Métodos:**

- `Value(string? value)`: Normaliza um valor removendo espaços, convertendo para maiúscula e substituindo caracteres especiais.

**Comportamento:**

- Só ficam as letras ASCII de `A` a `Z` e os dígitos de `0` a `9`. Os acentos são removidos (`á` vira `A`), alguns símbolos e letras são transliterados (`&` → `AND`, `@` → `AT`, `$` → `DOLLAR`, `€` → `EURO`, `£` → `POUND`, `¥` → `YEN`, `©` → `C`, `®` → `R`, `™` → `TM`, `º` → `O`, `ª` → `A`, `ß` → `SS`, `æ` → `AE`, `œ` → `OE`, `ø` → `O`, `đ` e `ð` → `D`, `ł` → `L`, `þ` → `TH`), e qualquer outro caractere é descartado.
- Valor nulo resulta em uma string vazia.

[**Exemplo de Uso**](#normalização)

### 8. Mensagens de Erro

**Funcionalidade:**
Chaves de tradução das mensagens de erro geradas pelo próprio pacote, em `Tooark.Utils.Messages.UtilErrorMessages`.

**Constantes:**

- `FileSizeExceeded`: `"File.SizeExceeded"`. Emitida pelo `FileConvert` quando o conteúdo excede o limite, no formato `File.SizeExceeded;{limite}`.

As traduções acompanham os recursos do [Tooark.Extensions](https://github.com/Tooark/nuget-tooark/tree/main/Tooark.Extensions).

---

## 📝 Exemplos de Uso

### Conversão de Arquivos e Extração de Extensões

```csharp
using Tooark.Utils;
using Tooark.Exceptions;

var base64String = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAABQ...";

// Limite padrão de 5MB
MemoryStream? memoryStream = FileConvert.ToMemoryStream(base64String);

// De um Stream: a cópia começa na posição atual, e quem abriu a origem é quem a descarta
using var relatorio = File.OpenRead("relatorio.pdf");
MemoryStream? fromStream = FileConvert.CopyToMemoryStream(relatorio);

// Limite próprio, em bytes, na versão assíncrona
await using var video = File.OpenRead("video.mp4");
MemoryStream? grande = await FileConvert.CopyToMemoryStreamAsync(video, 20 * 1024 * 1024, cancellationToken);

string? extension = FileConvert.Extension(base64String); // PNG
string? extensionFromName = FileConvert.ExtensionFromFileName("relatorio.pdf"); // PDF

// Acima do limite, o erro é explícito e já carrega o status HTTP 413
try
{
  using var planilha = File.OpenRead("planilha.xlsx");
  FileConvert.CopyToMemoryStream(planilha, 1024);
}
catch (PayloadTooLargeException ex)
{
  // ex.Message         -> "File.SizeExceeded;1024"
  // ex.GetStatusCode() -> HttpStatusCode.RequestEntityTooLarge
}
```

### Validação de Arquivos

```csharp
using Tooark.Utils;
using Tooark.Utils.Enums;

// O nome e o tamanho vêm de onde o arquivo estiver: disco, armazenamento, mensagem
var foto = new FileInfo("foto.png");

bool isImage = FileValid.IsImageFile(foto.Name, foto.Length);
bool isDocument = FileValid.IsDocumentFile("contrato.pdf", 2097152, 10485760); // 2MB, com limite de 10MB
bool isVideo = FileValid.IsVideoFile("aula.mp4", 4194304);

// Com ou sem o ponto inicial, o resultado é o mesmo
bool isCustom = FileValid.IsCustomFile("dados.csv", 1024, permittedExtensions: ["txt", ".csv"]);

// Com o conteúdo: o formato é confirmado pelos bytes, e o nome precisa ter uma das extensões dele
using var stream = File.OpenRead("foto.png");

bool isRealImage = FileValid.IsImageFile("foto.png", stream);
bool isPhoto = FileValid.IsCustomFile("IMG_0001.HEIC", stream, [EFileFormat.Heic, EFileFormat.Avif]);
```

### Assinatura de Arquivos

```csharp
using Tooark.Utils;
using Tooark.Utils.Enums;

// O corpo de uma requisição não tem busca: copie antes, com limite de tamanho (10MB aqui)
using var content = await FileConvert.CopyToMemoryStreamAsync(request.Body, 10485760);

var format = FileSignature.Detect(content!);

if (format is not (EFileFormat.Jpeg or EFileFormat.Png or EFileFormat.WebP))
{
  // Recuse: o conteúdo não é uma das imagens aceitas, diga o nome o que disser
}

// Nomeie e sirva o arquivo pelo formato real, e não pelo nome enviado
var key = $"uploads/{Guid.NewGuid():N}{FileSignature.GetExtension(format)}"; // .jpg, .png ou .webp
var contentType = FileSignature.GetMimeType(format);                        // image/jpeg, image/png ou image/webp
```

### Geração de Strings

```csharp
using Tooark.Utils;

string sequential = GenerateString.Sequential(27); // AA
string password = GenerateString.Password(); // aB3@dE1#fG2$
string onlyLetters = GenerateString.Password(16, number: false, special: false);
string hex = GenerateString.Hexadecimal(); // 1A2B3C4D5E6F...
string guid = GenerateString.GuidCode(); // 1A2B3C4D5E6F7A8B9C0D1E2F3A4B5C6D
```

### Busca de Informações

```csharp
using Tooark.Utils;

// O tipo precisa ter a propriedade LanguageCode
var list = new List<MyObject> { /* ... */ };

string name = GetInfo.Name(list);
string title = GetInfo.Title(list);
string description = GetInfo.Description(list);
string keywords = GetInfo.Keywords(list);

// Idioma explícito e propriedade personalizada
string customValue = GetInfo.Custom(list, "CustomProperty", "pt-BR");
```

### Idiomas

```csharp
using Tooark.Utils;
using System.Globalization;

Language.SetCulture("pt-BR");

string current = Language.Current; // pt-BR
string defaultLanguage = Language.Default; // en-US
CultureInfo currentCulture = Language.CurrentCulture; // pt-BR

// Aceita o nome sem diferenciar maiúsculas de minúsculas
Language.SetCulture("es-es"); // es-ES

// Nome inválido cai na cultura padrão
Language.SetCulture("pt"); // en-US
```

### Normalização

```csharp
using Tooark.Utils;

string normalizedValue = Normalize.Value("Olá Mundo!"); // OLAMUNDO
string withSymbols = Normalize.Value("R&D 100$"); // RANDD100DOLLAR
```

---

## 📋 Dependências

- [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)
- [`Tooark.Validations`](https://www.nuget.org/packages/Tooark.Validations)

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

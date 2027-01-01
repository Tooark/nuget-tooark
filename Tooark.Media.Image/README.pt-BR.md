# Tooark.Media.Image

Biblioteca que transforma uma imagem enviada em variantes redimensionadas com o Magick.NET: HEIC (fotos do iPhone), JPEG, PNG, GIF, WebP e AVIF na entrada; WebP, AVIF, JPEG e PNG na saída, com o formato confirmado pelos bytes, limites de recursos e uma política restritiva do ImageMagick.

Uma imagem entra, as variantes saem: o pacote não depende do
[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md), de fila nem de
banco. Guardar a original, enfileirar o trabalho, marcar o envio como pronto e servir as variantes fica com a
aplicação. O equivalente para vídeo é o
[`Tooark.Media.Video`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Media.Video/README.pt-BR.md).

📖 **Documentação:** [Tooark.Media.Image no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.media.image.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Media.Image/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Serviço](#-serviço)
- [Processamento](#-processamento)
- [Segurança](#-segurança)
- [HEIC](#-heic)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Licenças](#️-licenças)
- [Dependências](#-dependências)
- [Boas Práticas](#-boas-práticas)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📖 Visão Geral

O [ImageMagick](https://imagemagick.org) é a biblioteca de imagens por trás da maior parte do processamento de imagens
em servidores: lê e grava mais de cem formatos, em código nativo. O [Magick.NET](https://github.com/dlemstra/Magick.NET)
é a ponte dele para o .NET, publicada no NuGet com os binários nativos do ImageMagick para Windows, Linux (glibc e musl)
e macOS, então nada é instalado na máquina. O pacote usa a variante **Q8** (8 bits por canal), que basta para a web e
ocupa metade da memória da Q16.

| Peça                  | O que faz                                                                                       |
| --------------------- | ----------------------------------------------------------------------------------------------- |
| `IImageProcessor`     | `ProbeAsync` confere uma imagem pelo cabeçalho; `ProcessAsync` gera as variantes                |
| `ImageVariant`        | Uma variante pedida: nome, formato, largura e altura máximas, encaixe e qualidade               |
| `ImageProcessResult`  | A original (formato real, tamanho de exibição, animada) e as variantes geradas                  |
| `ImageVariantResult`  | Uma variante: conteúdo, formato, tipo MIME, extensão, largura, altura e tamanho                 |
| `ImageInfo`           | O que o `ProbeAsync` encontrou: formato real, tamanho de exibição e se a imagem é animada       |
| `MediaImageOptions`   | Opções da seção `Media:Image`: limites, formatos aceitos, qualidade, metadados, memória e tempo |
| `AddTooarkMediaImage` | Registra o serviço e prepara o ImageMagick: política de segurança e limites de recursos         |

O que acontece com cada imagem:

1. O tamanho é conferido durante a leitura, e o **formato real é reconhecido pelos bytes**
   ([`FileSignature`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Utils/README.pt-BR.md), do
   `Tooark.Utils`), nunca pelo nome nem pelo `Content-Type`.
2. O cabeçalho é lido sem decodificar os pixels: dimensões, número de pixels e quadros são conferidos contra os limites.
3. O primeiro quadro é decodificado com o formato encontrado, girado pela orientação do EXIF, convertido para sRGB e,
   com o `StripMetadata` (o padrão), limpo dos metadados (inclusive o GPS).
4. Cada variante é redimensionada a partir dessa imagem, sem ampliar, e codificada no formato pedido.

O pacote fica fora do agregador `Tooark`: os binários nativos ocupam de 20 a 40 MB por plataforma, e uma aplicação que
não processa imagens não precisa deles.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Media.Image
```

O Magick.NET traz o binário nativo de cada plataforma suportada (`win-x64`, `win-x86`, `win-arm64`, `linux-x64`,
`linux-arm64`, `linux-musl-x64`, `linux-musl-arm64`, `osx-arm64`): o pacote do NuGet tem 98 MB. Uma publicação com
runtime identifier (`dotnet publish -r linux-x64`) fica só com o binário daquela plataforma, cerca de 37 MB; sem ele, a
publicação copia todos, cerca de 240 MB. Nada precisa ser instalado no contêiner, inclusive no Alpine.

Dois requisitos do ambiente:

- **Diretório temporário com escrita.** No startup, o Magick.NET grava os arquivos de configuração do ImageMagick (entre
  eles a política de segurança) numa pasta nova dentro do diretório temporário, apagada quando o processo termina, e o
  HEIC e o AVIF são decodificados por um arquivo temporário. Um sistema de arquivos raiz somente leitura precisa de um
  `/tmp` com escrita (um `emptyDir` no Kubernetes).
- **Registre antes de qualquer outro uso do Magick.NET.** Veja [Segurança](#-segurança).

---

## ⚙️ Configuração

### appsettings.json

Toda opção tem padrão; a seção pode ficar de fora.

```json
{
  "Media": {
    "Image": {
      "MaxInputBytes": 26214400,
      "MaxWidth": 16384,
      "MaxHeight": 16384,
      "MaxPixels": 50000000,
      "DefaultQuality": 80,
      "AllowedFormats": ["Jpeg", "Png", "Gif", "WebP", "Heic", "Avif"],
      "StripMetadata": true,
      "RejectAnimated": false,
      "MemoryLimitMegabytes": 1024,
      "TimeoutSeconds": 60
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Media.Image.Injections;

// Antes de qualquer outra coisa que use o Magick.NET
builder.Services.AddTooarkMediaImage(builder.Configuration);

// Ou sem a configuração, só pelo código
builder.Services.AddTooarkMediaImage(options => options.AllowedFormats = ["Jpeg", "Png", "Heic"]);
```

A seção é lida no registro com a
[configuração estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita): uma
chave desconhecida falha ali. A `Action` é aplicada por cima da seção. Os valores são conferidos no início da
aplicação (`ValidateOnStart`), com as opções finais, que o serviço recebe: um valor fora da faixa impede a aplicação
de subir, com `Options.Media.Image.ValueInvalid;{chave};{mínimo};{máximo}`. Sem host, a falha chega na primeira
injeção do serviço. Para receber a falha logo depois de montar o container, chame
`provider.GetService<IStartupValidator>()?.Validate()`. Só o primeiro registro define as opções do serviço: a segunda
chamada só confere a própria seção. A política de segurança do ImageMagick é aplicada no próprio registro, e os
limites de recursos, no início da aplicação, com as opções finais.

### De onde vêm as opções

As opções se somam a partir de três lugares e são conferidas juntas no início da aplicação. O valor conferido no
início vale até a aplicação reiniciar: uma recarga da configuração depois do início, como a de um `appsettings.json`
editado com a aplicação no ar, não chega às opções, nem pelo `IOptionsMonitor<T>`, nem aos serviços, não é conferida e
não derruba a aplicação.

**1. A seção** (`appsettings.json` ou outra fonte de configuração):

```csharp
builder.Services.AddTooarkMediaImage(builder.Configuration);
```

**2. A `Action` do registro**, que roda depois da leitura da seção:

```csharp
builder.Services.AddTooarkMediaImage(builder.Configuration, options => options.DefaultQuality = 80);
```

**3. Um `services.Configure` ou `PostConfigure` à parte**, como o de um módulo da aplicação:

```csharp
using Tooark.Media.Image.Options;

builder.Services.AddTooarkMediaImage(builder.Configuration);

builder.Services.PostConfigure<MediaImageOptions>(options => options.MaxPixels = 40_000_000);
```

Um `services.Configure` registrado antes do `AddTooarkMediaImage` roda antes da leitura da seção: uma chave que também
está na seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima dela.

### Opções — `Media:Image`

| Opção                  | Padrão                                       | O que faz                                                                                               |
| ---------------------- | -------------------------------------------- | ------------------------------------------------------------------------------------------------------- |
| `MaxInputBytes`        | `26214400` (25 MiB)                          | Maior imagem enviada, de 1 byte a 1 GiB, conferida durante a leitura                                    |
| `MaxWidth`             | `16384`                                      | Maior largura, de 1 a 65535 pixels, conferida no cabeçalho                                              |
| `MaxHeight`            | `16384`                                      | Maior altura, de 1 a 65535 pixels, conferida no cabeçalho                                               |
| `MaxPixels`            | `50000000` (50 MP)                           | Maior largura × altura, de 1 a 1000000000, conferida no cabeçalho                                       |
| `DefaultQuality`       | `80`                                         | Qualidade das variantes que não informam a própria, de 1 a 100                                          |
| `AllowedFormats`       | `Jpeg`, `Png`, `Gif`, `WebP`, `Heic`, `Avif` | Formatos de entrada aceitos, pelo conteúdo, entre `Jpeg`, `Png`, `Gif`, `WebP`, `Heic`, `Heif` e `Avif` |
| `StripMetadata`        | `true`                                       | Remove das variantes o EXIF (GPS, aparelho, data), o XMP, o IPTC, os comentários e os perfis            |
| `RejectAnimated`       | `false`                                      | Recusa GIF e WebP animados, em vez de usar o primeiro quadro                                            |
| `MemoryLimitMegabytes` | `1024` (1 GiB)                               | Memória de pixels do ImageMagick no processo inteiro, de 64 a 65536 MiB                                 |
| `TimeoutSeconds`       | `60`                                         | Maior tempo de processamento de uma imagem, da decodificação à última variante, de 1 a 3600 segundos    |

O que cada opção muda na prática:

- **`MaxInputBytes`:** a imagem é lida para a memória antes de qualquer decodificação, e uma maior é recusada no meio
  da leitura com `File.SizeExceeded;{limite}` (413), sem ocupar mais memória. 25 MiB cobrem com folga as fotos de
  celular (um HEIC de 48 MP tem cerca de 5 MB) e os JPEGs de câmera.
- **`MaxWidth`, `MaxHeight` e `MaxPixels`:** conferidos no cabeçalho, antes de os pixels ocuparem memória, e de novo
  depois da decodificação: um arquivo pequeno que declara dimensões enormes (a "bomba de descompressão") é recusado com
  `Media.Image.DimensionsExceeded` ou `Media.Image.PixelsExceeded` (422). Cada pixel ocupa 4 bytes depois de
  decodificado, então 50 MP são cerca de 200 MB de pixels por imagem em processamento; cabe uma foto de 48 MP do
  iPhone. Para panoramas maiores, aumente o `MaxPixels` e o `MemoryLimitMegabytes` juntos. Num WebP animado, que o
  decodificador lê inteiro, o limite vale para os pixels de todos os quadros somados.
- **`DefaultQuality`:** vale para WebP, AVIF e JPEG. Com 80, a diferença para a original não aparece na tela, e o
  arquivo fica bem menor que com 90 ou mais. O PNG é sem perda e não usa a qualidade.
- **`AllowedFormats`:** o formato é o real, reconhecido pelos bytes: um SVG chamado `foto.png` é recusado com
  `Media.Image.FormatNotAllowed;Svg` (415). A lista informada substitui a padrão: com `["Jpeg", "Png"]`, HEIC e WebP
  passam a ser recusados. Os nomes não diferenciam maiúsculas. O `Heif` genérico fica fora do padrão porque os celulares
  gravam HEIC; inclua-o para aceitar HEIF de outras origens. Um nome fora da lista suportada falha no startup com
  `Options.Media.Image.FormatNotSupported`, e a lista vazia, com `Options.Media.Image.FormatsRequired`. BMP e TIFF não
  são suportados de propósito: nenhum dos dois é formato da web, e cada formato aceito é mais código nativo ao alcance
  de quem envia o arquivo.
- **`StripMetadata`:** ligado, nada se perde na exibição, porque a orientação já foi aplicada aos pixels e a cor já foi
  convertida para sRGB antes de os metadados saírem; some o GPS que as fotos de celular gravam. Desligado, os metadados
  da original seguem para as variantes, inclusive o GPS, com a orientação do EXIF trocada para a normal (os pixels já
  estão girados). Dos textos de um PNG, seguem no máximo os seis primeiros. O `MaxInputBytes` deixa de limitar o
  tamanho das variantes: um perfil que chega comprimido num PNG de 20 KB pode sair inteiro em cada uma, com 3 MB.
  Desligue só quando a aplicação precisa desses dados e não publica as variantes.
- **`RejectAnimated`:** desligado, as variantes de uma imagem animada saem do primeiro quadro, como imagem parada, e o
  `SourceAnimated` avisa a aplicação. Ligado, a imagem animada é recusada com `Media.Image.AnimatedNotAllowed` (422),
  pelo cabeçalho; os quadros de um WebP são contados no arquivo, antes de o ImageMagick lê-lo. Do GIF, os quadros
  seguintes nunca são decodificados; o decodificador do WebP lê todos, e por isso o `MaxPixels` de um WebP animado vale
  para os quadros somados.
- **`MemoryLimitMegabytes`:** passado o limite, o processamento falha com `Media.Image.ResourceLimitExceeded` (503), em
  vez de crescer até a memória da máquina acabar. O limite é dividido entre as imagens processadas ao mesmo tempo, e a
  mesma imagem pode passar numa nova tentativa. O pacote também proíbe o ImageMagick de passar os pixels para o disco,
  o que transformaria o excesso numa lentidão difícil de enxergar. Cada imagem de 50 MP ocupa cerca de 200 MB de pixels
  enquanto é processada (uma foto de 48 MP com três variantes passou com o padrão): dimensione o limite para as imagens
  processadas ao mesmo tempo. **O limite conta só os pixels.** A memória de trabalho do decodificador fica fora dele e
  depende do formato: com uma imagem de 49 MP, o processo chegou a cerca de 240 MB em PNG, 420 MB em WebP, 520 MB em
  JPEG progressivo e 800 MB em AVIF. Reserve no contêiner a memória do pior formato aceito, vezes as imagens
  processadas ao mesmo tempo: três AVIF juntos passam de 2 GB com o limite padrão. Sem `Avif`, `Heic` e `Heif` no
  `AllowedFormats`, conte 550 MB por imagem desse tamanho.
- **`TimeoutSeconds`:** passado o tempo, o ImageMagick interrompe e o processamento falha com
  `Media.Image.ResourceLimitExceeded` (503). O tempo é conferido enquanto o decodificador entrega os pixels. A leitura
  das varreduras de um JPEG progressivo vem antes e não é interrompida, e por isso elas têm um limite próprio (veja
  [Processamento](#-processamento)). Um minuto sobra para uma foto de 50 MP com várias variantes, inclusive AVIF. O
  tempo esgotado não separa a máquina ocupada de uma imagem feita para travar: limite as novas tentativas.

Os limites de recursos do ImageMagick são do processo, como a política de segurança: com mais de um registro, cada
limite fica com o maior valor informado, para que um registro com limites menores não derrube outro.

---

## 🧰 Serviço

```csharp
public interface IImageProcessor
{
  Task<ImageInfo> ProbeAsync(Stream content, CancellationToken cancellationToken = default);

  Task<ImageProcessResult> ProcessAsync(
    Stream content,
    IReadOnlyList<ImageVariant> variants,
    CancellationToken cancellationToken = default);
}
```

- **`ProbeAsync`** aplica as mesmas conferências do `ProcessAsync` (tamanho, formato, dimensões, quadros) lendo só o
  cabeçalho, e devolve o formato real, o tamanho de exibição (depois da orientação) e se a imagem é animada. É barato o
  bastante para recusar um envio na requisição, antes de enfileirar o processamento.
- **`ProcessAsync`** decodifica a imagem uma vez e gera as variantes na ordem do pedido. O conteúdo é lido a partir da
  posição atual e não é fechado. O trabalho ocupa CPU e memória da instância: numa API, rode num worker. O resultado
  descreve a original em `Source`, um `ImageInfo` como o que o `ProbeAsync` devolve (os mesmos valores de
  `SourceFormat`, `SourceWidth`, `SourceHeight` e `SourceAnimated`).

### Variantes — `ImageVariant`

| Propriedade | Padrão      | O que faz                                                                                                  |
| ----------- | ----------- | ---------------------------------------------------------------------------------------------------------- |
| `Name`      | obrigatório | Até 64 letras, dígitos, `.`, `-` ou `_`, começando por letra ou dígito, único no pedido                    |
| `Format`    | `WebP`      | `WebP`, `Avif`, `Jpeg` ou `Png`                                                                            |
| `MaxWidth`  | nenhum      | Largura máxima, de 1 a 16384                                                                               |
| `MaxHeight` | nenhum      | Altura máxima, de 1 a 16384                                                                                |
| `Fit`       | `Inside`    | `Inside`: a imagem inteira dentro da caixa. `Cover`: a caixa coberta, o excesso cortado a partir do centro |
| `Quality`   | das opções  | De 1 a 100, para WebP, AVIF e JPEG; o PNG é sem perda e não a usa                                          |

Um pedido aceita até 16 variantes. Os limites são constantes públicas de `ImageVariant`, para a aplicação que confere a
própria lista de variantes com eles: `MaximumCount` (16 variantes), `MaximumNameLength` (64 caracteres) e `MaximumSize`
(16384 pixels).

Nenhum dos encaixes amplia a imagem, e os dois mantêm a proporção:

- **`Inside`:** uma foto de 4000×3000 numa caixa de 800×800 sai com 800×600. Qualquer um dos limites pode ficar sem
  valor, e sem nenhum dos dois a imagem sai no tamanho original (útil para normalizar a original em WebP). Uma imagem
  menor que a caixa sai no tamanho original.
- **`Cover`:** precisa dos dois limites. Uma foto de 4000×3000 numa caixa de 400×400 sai com 400×400, sem as laterais.
  Quando cobrir a caixa exigiria ampliar, a imagem é só cortada na proporção da caixa, no tamanho original: uma foto de
  300×200 numa caixa de 400×400 sai com 200×200.

| Formato | Quando usar                                                                                             |
| ------- | ------------------------------------------------------------------------------------------------------- |
| `WebP`  | O padrão: bem menor que o JPEG, com transparência, rápido de codificar, lido por todos os navegadores   |
| `Avif`  | Menor ainda, mas a codificação é várias vezes mais lenta que a do WebP: prefira para variantes pequenas |
| `Jpeg`  | JPEG progressivo, para a maior compatibilidade (e-mail, sistemas antigos); a transparência vira branco  |
| `Png`   | Sem perda, para os pixels exatos; o arquivo fica bem maior                                              |

Um pedido sem variante, com mais de 16, com nome inválido ou repetido (sem diferenciar maiúsculas), tamanho fora da
faixa, `Cover` sem os dois limites ou qualidade fora da faixa é recusado com `BadRequestException` antes de a imagem ser
lida.

---

## 🔄 Processamento

- **Orientação:** a câmera do celular guarda a foto como o sensor viu e grava a rotação no EXIF. Os pixels são girados
  e a orientação passa a ser a normal, então as variantes aparecem de pé em qualquer visualizador. O HEIC guarda a
  rotação numa caixa própria (`irot`), que o decodificador aplica. `SourceWidth` e `SourceHeight` são o tamanho de
  exibição.
- **Cor:** uma foto em Display P3 (iPhone) ou em Adobe RGB mostrada como sRGB sai com as cores lavadas, e uma imagem em
  CMYK sai com as cores erradas. Quando a imagem traz um perfil de cor, ela é convertida para sRGB com ele; uma imagem em
  CMYK sem perfil é convertida a partir do perfil US Web Coated (SWOP). Só depois o perfil sai: os navegadores tratam
  uma imagem sem perfil como sRGB.
- **Metadados:** com `StripMetadata`, saem o EXIF, o XMP, o IPTC, os comentários e os perfis. As variantes em PNG
  também saem sem as datas de criação e de alteração que o ImageMagick grava em texto, com o `StripMetadata` ligado ou
  desligado. De um PNG, são lidos no máximo os seis primeiros textos; os demais são ignorados, sem descomprimir. O
  perfil de cor e o bloco do EXIF são sempre lidos.
- **Animação:** um GIF ou WebP animado dá o primeiro quadro; sequências HEIF e animações AVIF dão a imagem principal.
  O GIF é lido só até o primeiro quadro; o WebP animado é decodificado inteiro pelo decodificador dele, até 999 quadros,
  com o `MaxPixels` valendo para todos. O WebP com 1000 quadros ou mais é recusado com `Media.Image.Invalid` (422) antes
  da leitura, também no `ProbeAsync`.
- **JPEG progressivo:** guarda a imagem em várias varreduras, e o decodificador lê todas antes do primeiro pixel. Os
  codificadores comuns gravam até 18. O JPEG com mais de 64 é recusado com `Media.Image.Invalid` (422) antes da leitura,
  também no `ProbeAsync`. Na codificação aritmética, mais lenta, cada varredura conta por três. O mesmo vale para o que
  declara, somadas as varreduras, mais reinícios do que blocos de 8x8 pixels (ou do que 262.144, numa imagem pequena).
- **Redimensionamento:** o tamanho de saída é calculado pelo pacote e passado ao ImageMagick como dimensões exatas, com
  o filtro Lanczos.
- **Cancelamento:** conferido entre as etapas e também dentro da decodificação, do redimensionamento e da codificação,
  pelo retorno de progresso do ImageMagick. As varreduras de um JPEG progressivo são lidas antes do primeiro retorno.

---

## 🔒 Segurança

O ImageMagick e os codecs dele decodificam conteúdo não confiável em código nativo, e as correções de segurança deles
chegam em cada versão do Magick.NET: mantenha este pacote atualizado. Ele usa o Magick.NET 15.1.2. O pacote não torna o
ImageMagick seguro; ele estreita o que um atacante consegue alcançar:

| Medida                             | Efeito                                                                                                                             |
| ---------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------- |
| Formato confirmado pelos bytes     | Um SVG, HTML, PDF, PostScript ou script MVG chamado `foto.jpg` nunca chega a um decodificador                                      |
| Lista de formatos de entrada       | Só JPEG, PNG, GIF, WebP, HEIC, HEIF e AVIF, estreitada pelo `AllowedFormats`                                                       |
| Formato explícito na decodificação | O ImageMagick decodifica com o formato encontrado e nunca adivinha outro: um "JPEG" que não é JPEG falha                           |
| Política restritiva do ImageMagick | Todo codificador recusado, menos esses (leitura) e os de saída (escrita); sem programas externos, `@arquivo`, pipe, `fd:` ou `../` |
| Limites conferidos no cabeçalho    | Bytes, largura, altura, pixels e quadros recusados antes de os pixels ocuparem memória, e conferidos de novo depois                |
| Limites de recursos do ImageMagick | Largura, altura, área, memória, maior bloco, tempo por imagem, tamanho de perfil e quadros; nada de cache em disco                 |
| Erros sem a mensagem nativa        | Exceções do Tooark com chave de recurso; a do Magick.NET, que pode citar caminhos temporários, fica no `InnerException`            |

A política segue as do próprio ImageMagick, `policy-secure.xml` e `policy-websafe.xml`, invertidas numa lista de
permissão (a última regra que casa vale):

```xml
<policymap>
  <policy domain="delegate" rights="none" pattern="*" />
  <policy domain="filter" rights="none" pattern="*" />
  <policy domain="path" rights="none" pattern="@*" />
  <policy domain="path" rights="none" pattern="|*" />
  <policy domain="path" rights="none" pattern="-" />
  <policy domain="path" rights="none" pattern="[Ff][Dd]:*" />
  <policy domain="path" rights="none" pattern="*../*" />
  <policy domain="module" rights="none" pattern="{MSL,MVG,SVG,MSVG,RSVG,PS,PS2,PS3,EPS,EPI,EPT,PDF,PDFA,EPDF,AI,XPS,PCL,TEXT,TXT,URL,HTTP,HTTPS,FTP,VIDEO,EPHEMERAL,SHOW,WIN,X,LABEL,CAPTION,PANGO}" />
  <policy domain="coder" rights="none" pattern="*" />
  <policy domain="coder" rights="read" pattern="{JPEG,PNG,GIF,WEBP,HEIC,HEIF,AVIF}" />
  <policy domain="coder" rights="read|write" pattern="{JPEG,PNG,WEBP,AVIF,HEIC}" />
  <policy domain="resource" name="map" value="0" />
  <policy domain="system" name="max-profile-count" value="16" />
  <policy domain="system" name="filename:literal" value="true" />
</policymap>
```

O `HEIC` está na linha da escrita por ser o módulo que grava o AVIF: a partir da 7.1.2-38, o ImageMagick confere o
formato e o módulo. Gravar HEIC continua impossível, porque o binário não tem o codificador.

**A política é do processo.** O ImageMagick a lê uma vez, na primeira operação, e não a relê. O Magick.NET 15 não tem
chamada que troque a política depois disso: o `MagickNET.Initialize` com os arquivos de configuração só os grava numa
pasta e aponta o ImageMagick para ela. Por isso o `AddTooarkMediaImage` grava a política numa pasta nova e depois a
confere com uma operação proibida (a leitura do pseudoformato `xc:`). Se o Magick.NET já tiver sido usado no processo, a
política carregada é a padrão, e o registro falha com `Media.Image.PolicyNotApplied`, em vez de seguir sem ela.
Consequências:

- Registre o pacote antes de qualquer outro uso do Magick.NET no processo.
- A política vale também para qualquer outro código da aplicação que use o Magick.NET: esse código não lê PDF nem SVG, e
  não grava GIF nem TIFF. Uma aplicação que precisa desses formatos com o Magick.NET roda esse trabalho em outro
  processo.

O que continua dependendo da aplicação:

- **Mantenha o Magick.NET atualizado.** O repositório agrupa as atualizações dele no Dependabot para que entrem assim
  que saem; uma aplicação também pode fixar um `Magick.NET-Q8-AnyCPU` mais novo no próprio projeto, para receber as
  correções nativas sem esperar uma versão do Tooark.
- **Isole o worker.** Processe as imagens num worker com limite de memória próprio, sem credenciais de que ele não
  precisa e, de preferência, sem acesso à rede além do storage. Uma falha num decodificador alcança só esse worker.
- **Sirva com os cabeçalhos certos.** Sirva as variantes com o `Content-Type` do resultado e
  `X-Content-Type-Options: nosniff`, de outro domínio que não o da aplicação quando as imagens vêm de usuários.

---

## 📱 HEIC

O HEIC é o formato de foto do iPhone (desde o iOS 11) e de muitos Android: uma imagem comprimida com HEVC (H.265)
dentro de um contêiner HEIF, com cerca de metade do tamanho do JPEG equivalente. Os navegadores, fora o Safari, não o
mostram, então as variantes saem em WebP, AVIF ou JPEG.

O Magick.NET lê o HEIC com a [libheif](https://github.com/strukturag/libheif) e o decodificador de HEVC
[libde265](https://github.com/strukturag/libde265), os dois dentro do binário nativo; ele não grava HEIC, porque não tem
codificador de HEVC. Só a imagem principal do contêiner é lida: miniaturas, mapas de profundidade e fotos em sequência
são ignorados. A rotação da caixa `irot` é aplicada pelo decodificador, e o GPS do EXIF sai com o `StripMetadata`.

**Patentes do HEVC.** O HEVC é coberto por patentes licenciadas por consórcios (Access Advance, Via LA) e por titulares
individuais. Se decodificar HEVC em software exige licença de patente depende da jurisdição e de como o software é
distribuído e usado; a licença de código aberto da libde265 cobre o direito autoral, e não patentes. É uma decisão da
aplicação, que nem este pacote nem o Magick.NET resolvem. Se isso preocupa, tire o `Heic` do `AllowedFormats` e peça
JPEG: o formato de câmera "Mais Compatível" do iPhone (Ajustes → Câmera → Formatos) grava JPEG em vez de HEIC. O AVIF
usa o AV1, que a Alliance for Open Media publica sem royalties.

---

## 📝 Exemplos de Uso

### Conferindo o envio na requisição

```csharp
app.MapPost("/fotos", async (IFormFile arquivo, IImageProcessor imagens, IStorageService storage, IFilaDeTrabalho fila, CancellationToken ct) =>
{
  await using var conteudo = arquivo.OpenReadStream();

  // Formato real, tamanho, dimensões: recusados aqui, antes de qualquer coisa ser guardada
  var info = await imagens.ProbeAsync(conteudo, ct);

  var id = Guid.NewGuid();
  conteudo.Position = 0;
  await storage.UploadAsync($"envios/{id}/original", conteudo, FileSignature.GetMimeType(info.Format), cancellationToken: ct);
  await fila.EnfileirarAsync(new ProcessarFoto(id), ct);

  return Results.Accepted($"/fotos/{id}");
});
```

### Worker que gera as variantes

```csharp
public sealed class FotoWorker(IFilaDeTrabalho fila, IStorageService storage, IImageProcessor imagens, IFotoRepositorio fotos)
  : BackgroundService
{
  private static readonly ImageVariant[] Variantes =
  [
    new() { Name = "thumb", MaxWidth = 320, MaxHeight = 320, Fit = EImageFit.Cover },
    new() { Name = "media", MaxWidth = 1024 },
    new() { Name = "grande", MaxWidth = 2048, Quality = 85 },
    new() { Name = "grande-jpeg", MaxWidth = 2048, Format = EImageFormat.Jpeg },
  ];

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    await foreach (var trabalho in fila.LerTodosAsync(stoppingToken))
    {
      try
      {
        await using var original = await storage.DownloadAsync($"envios/{trabalho.Id}/original", cancellationToken: stoppingToken);
        var resultado = await imagens.ProcessAsync(original, Variantes, stoppingToken);

        foreach (var variante in resultado.Variants)
        {
          await using var conteudo = variante.OpenRead();
          await storage.UploadAsync($"fotos/{trabalho.Id}/{variante.Name}{variante.Extension}", conteudo, variante.MimeType, cancellationToken: stoppingToken);
        }

        await fotos.MarcarProntaAsync(trabalho.Id, resultado.SourceWidth, resultado.SourceHeight, stoppingToken);
      }
      catch (TooarkException excecao) when ((int)excecao.GetStatusCode() < 500)
      {
        // O problema é a própria imagem (formato, limites, conteúdo danificado): tentar de novo não adianta
        await fotos.MarcarRecusadaAsync(trabalho.Id, excecao.Message, stoppingToken);
      }
      catch (TooarkException) when (trabalho.Tentativa < 3)
      {
        // Limite de memória ou de tempo (503) ou falha da máquina: volta para a fila, um número limitado de vezes
        await fila.ReenfileirarAsync(trabalho with { Tentativa = trabalho.Tentativa + 1 }, TimeSpan.FromMinutes(1), stoppingToken);
      }
      catch (TooarkException excecao)
      {
        // Falhou em todas as tentativas: trate como recusada
        await fotos.MarcarRecusadaAsync(trabalho.Id, excecao.Message, stoppingToken);
      }
    }
  }
}
```

`IFilaDeTrabalho`, `ProcessarFoto` e `IFotoRepositorio` são da aplicação; o `IStorageService` vem do
[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md).

---

## ⚖️ Licenças

- O **Magick.NET** é licenciado sob a [Licença Apache 2.0](https://github.com/dlemstra/Magick.NET/blob/main/License.txt).
- O **ImageMagick** é licenciado sob a [Licença do ImageMagick](https://imagemagick.org/license/), no estilo da
  Apache 2.0, que pede atribuição e uma cópia da licença nas redistribuições.
- O **binário nativo** do Magick.NET liga o ImageMagick às bibliotecas de cada formato, sob as licenças delas. A maioria
  é permissiva (libjpeg-turbo, libpng, libwebp, libaom, zlib, libtiff, OpenJPEG, libjxl); algumas são **GNU LGPL**, entre
  elas a libheif e a libde265 (HEIC), a librsvg, a cairo, a pango, a glib, a gdk-pixbuf, a fribidi, a liblqr e a libraw.
  O arquivo `Notice.txt` dentro do pacote `Magick.NET-Q8-AnyCPU` lista cada biblioteca, a versão e o texto da licença.

Uma aplicação que redistribui o binário do Magick.NET (numa imagem de contêiner, num instalador) redistribui também essas
bibliotecas: mantenha o `Notice.txt` junto e confira as obrigações de cada licença com o seu jurídico. Esta seção
descreve as licenças; não é aconselhamento jurídico. O Tooark em si é BSD-3-Clause.

---

## 📋 Dependências

- [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) 5.x
- [`Tooark.Utils`](https://www.nuget.org/packages/Tooark.Utils) 5.x (reconhecimento do formato pelos bytes)
- [`Magick.NET-Q8-AnyCPU`](https://www.nuget.org/packages/Magick.NET-Q8-AnyCPU) 15.1.2, com o `Magick.NET.Core`
- [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)

---

## 🎯 Boas Práticas

- Processe num worker, e não na requisição; use o `ProbeAsync` na requisição para recusar cedo.
- Guarde e sirva as variantes com a extensão e o `Content-Type` do resultado, nunca com o nome que o usuário enviou.
- Mantenha o `StripMetadata` ligado para tudo o que é público: o GPS de uma foto de celular mostra onde o usuário estava.
- Aumente o `MaxPixels` e o `MemoryLimitMegabytes` juntos, e dimensione a memória do worker para as imagens processadas
  ao mesmo tempo.
- Mantenha o Magick.NET atualizado, e registre o pacote antes de qualquer outro uso do Magick.NET.

---

## ⚠️ Códigos de Erro e Soluções

| Chave                                           | Exceção (status)                      | Causa e solução                                                                                                                                                                      |
| ----------------------------------------------- | ------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `File.SizeExceeded;{limite}`                    | `PayloadTooLargeException` (413)      | A imagem é maior que o `MaxInputBytes`.                                                                                                                                              |
| `Media.Image.Empty`                             | `BadRequestException` (400)           | O conteúdo está vazio.                                                                                                                                                               |
| `Media.Image.FormatNotAllowed;{formato}`        | `UnsupportedMediaTypeException` (415) | O formato real não está no `AllowedFormats`; `Unknown` quando nenhuma assinatura confere.                                                                                            |
| `Media.Image.DimensionsExceeded`                | `UnprocessableEntityException` (422)  | Largura ou altura acima do `MaxWidth` ou do `MaxHeight`; a mensagem traz o tamanho e os limites.                                                                                     |
| `Media.Image.PixelsExceeded`                    | `UnprocessableEntityException` (422)  | Largura × altura acima do `MaxPixels`.                                                                                                                                               |
| `Media.Image.AnimatedNotAllowed`                | `UnprocessableEntityException` (422)  | GIF ou WebP animado com o `RejectAnimated` ligado.                                                                                                                                   |
| `Media.Image.Invalid`                           | `UnprocessableEntityException` (422)  | O conteúdo está danificado ou não corresponde ao formato (a exceção do Magick.NET fica no `InnerException`), ou é um WebP com 1000 quadros ou mais ou um JPEG com varreduras demais. |
| `Media.Image.ResourceLimitExceeded`             | `ServiceUnavailableException` (503)   | O ImageMagick chegou ao limite de memória ou de tempo: tente de novo um número limitado de vezes, aumente o limite ou processe menos imagens ao mesmo tempo.                         |
| `Media.Image.ProcessingFailed`                  | `InternalServerErrorException` (500)  | Uma variante não pôde ser gerada (redimensionamento, corte ou codificação); veja o `InnerException`.                                                                                 |
| `Media.Image.Variant*`, `Media.Image.Variants*` | `BadRequestException` (400)           | Variante inválida (nome, nome repetido, formato, encaixe, tamanho, `Cover` sem os dois limites, qualidade), nenhuma ou mais de 16.                                                   |
| `Media.Image.PolicyNotApplied`                  | `InternalServerErrorException` (500)  | O Magick.NET foi usado antes do `AddTooarkMediaImage`: registre o pacote antes.                                                                                                      |
| `Media.Image.InitializationFailed`              | `InternalServerErrorException` (500)  | A biblioteca nativa não carregou (plataforma não suportada) ou o diretório temporário não permite escrita.                                                                           |
| `Options.Media.Image.ValueInvalid`              | `InternalServerErrorException` (500)  | Uma opção está fora da faixa; a mensagem traz a chave e a faixa.                                                                                                                     |
| `Options.Media.Image.FormatNotSupported`        | `InternalServerErrorException` (500)  | O `AllowedFormats` tem um nome fora de `Jpeg`, `Png`, `Gif`, `WebP`, `Heic`, `Heif` e `Avif`.                                                                                        |
| `Options.Media.Image.FormatsRequired`           | `InternalServerErrorException` (500)  | O `AllowedFormats` está vazio.                                                                                                                                                       |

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

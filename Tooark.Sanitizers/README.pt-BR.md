# Tooark.Sanitizers

Biblioteca com três sanitizadores para conteúdo que vem de fora da aplicação: **HTML** com lista de permissão,
**URL** com lista de esquemas e o conteúdo do editor
[**`@tooark/wysiwyg`**](https://www.npmjs.com/package/@tooark/wysiwyg) (o JSON do Tiptap), com as mesmas regras que o
componente aplica no navegador.

O HTML não é sanitizado por código próprio: o serviço embrulha o
[HtmlSanitizer](https://github.com/mganss/HtmlSanitizer), padrão de fato em .NET, porque encodings, tags aninhadas e
atributos de evento dão uma superfície de bypass grande demais. As regras de URL e do JSON do wysiwyg são próprias,
pequenas e testadas contra os bypasses conhecidos.

📖 **Documentação:** [Tooark.Sanitizers no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.sanitizers.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Sanitizers/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Sanitizadores](#-sanitizadores)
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

| Serviço                    | Entrada                                   | Saída                                                   | Uso típico                                             |
| -------------------------- | ----------------------------------------- | ------------------------------------------------------- | ------------------------------------------------------ |
| `IHtmlSanitizerService`    | HTML                                      | HTML só com o permitido; vazio para entrada em branco   | HTML de fonte externa: importação, e-mail, legado      |
| `IUrlSanitizerService`     | URL                                       | URL limpa, ou vazio quando recusada; `IsSafe`           | Link informado pelo usuário: site, perfil, rede social |
| `IWysiwygSanitizerService` | Documento do Tiptap (`JsonNode` ou texto) | Documento novo, sanitizado; nulo quando não é documento | Conteúdo do `@tooark/wysiwyg` antes de gravar          |

- **Padrão seguro**: a seção de configuração é opcional, e sem ela os três sanitizadores funcionam.
- **Guardas que a configuração não desliga**: `javascript:`, `vbscript:` e `data:` nunca são liberados; no HTML,
  também não `<script>`, `<object>`, `<embed>` e atributos de evento (`onclick`...).
- **Modo seguro, opcional na 4.x**: com o `SafeMode` ligado, `<iframe>`, `srcdoc` e as tags de formulário, que trazem
  outro site, um documento à parte ou um formulário que envia dados para fora, não podem ser listados, e as de
  formulário saem da lista padrão. Na v5 ele vem ligado.
- **Falha no startup**: uma configuração que tenta liberar algo desses é recusada no registro, e não na primeira
  requisição.
- **Sem estado por chamada**: os serviços são singletons e seguros para uso concorrente.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Sanitizers
```

O pacote roda no runtime base do .NET, sem o ASP.NET Core. Ele também vem no agregador `Tooark`, cujo
`AddTooarkService` já registra os sanitizadores.

---

## ⚙️ Configuração

### appsettings.json

Tudo é opcional. O exemplo restringe o HTML a um conjunto de formatação, aceita links relativos e desliga vídeos no
conteúdo do editor:

```json
{
  "Sanitizers": {
    "Html": {
      "AllowedTags": ["p", "br", "strong", "em", "u", "a", "ul", "ol", "li"],
      "AllowedAttributes": ["href", "title"],
      "AllowedSchemes": ["https", "mailto"]
    },
    "Url": {
      "AllowedSchemes": ["https"],
      "AllowRelative": true
    },
    "Wysiwyg": {
      "AllowVideos": false
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Sanitizers.Injections;

// Lê a seção Sanitizers
builder.Services.AddTooarkSanitizers(builder.Configuration);

// Ou sem ler a configuração, só com ajustes no código
builder.Services.AddTooarkSanitizers(options => options.Url.AllowRelative = true);
```

Com configuração e ajuste no código, o ajuste vale por cima da seção. Chamar o registro mais de uma vez não duplica
os serviços.

### Opções de HTML — `Sanitizers:Html`

Cada lista informada com pelo menos um item é **tudo o que passa** naquele grupo; ausente ou vazia, vale o padrão da
tabela. A lista do `appsettings.json` é a lista inteira: não se soma ao padrão. Os itens são usados sem os espaços
nas pontas, e os em branco são descartados. O que não é aceito na sanitização é removido do resultado, sem exceção.

Uma lista só com itens em branco fica vazia depois do descarte: em `AllowedTags`, `AllowedAttributes` e
`AllowedCssProperties`, nada passa naquele grupo; em `AllowedClasses`, vale o padrão e o `class` sai. Em
`AllowedSchemes`, um item em branco impede a aplicação de subir.

Na 4.x, `[]` vale o padrão, venha do código ou do `appsettings.json`. Na v5, uma lista vazia passa a esvaziar o grupo
(nada passa), e um item em branco passa a impedir a aplicação de subir.

| Propriedade            | Tipo      | Padrão                 | Para que serve                                                                       |
| ---------------------- | --------- | ---------------------- | ------------------------------------------------------------------------------------ |
| `AllowedTags`          | string[]? | lista do HtmlSanitizer | Tags que passam; as demais saem com o conteúdo                                       |
| `AllowedAttributes`    | string[]? | lista do HtmlSanitizer | Atributos que passam; os demais saem da tag, e a tag fica                            |
| `AllowedSchemes`       | string[]? | `http`, `https`        | Esquemas aceitos nas URLs dos atributos de URL (`href`, `src`...)                    |
| `AllowedCssProperties` | string[]? | lista do HtmlSanitizer | Propriedades CSS aceitas no atributo `style`                                         |
| `AllowedClasses`       | string[]? | `null`                 | Classes aceitas no `class`, ou `["*"]` para qualquer; sem a lista, o `class` sai     |
| `KeepChildNodes`       | bool      | `false`                | Mantém o conteúdo de uma tag removida, e não só a tag                                |
| `SafeMode`             | bool      | `false`                | Recusa `iframe`, `srcdoc` e formulários: trazem outro site ou enviam dados para fora |

- **`AllowedTags`**: sem a opção, passam as tags de texto, títulos, listas, tabelas e imagens, e também as de
  formulário: `form`, `input`, `button`, `select` e `textarea` (com o `SafeMode` ligado, elas saem). `script`,
  `iframe`, `style` e `svg` saem. Para aceitar só formatação, informe a lista: com `["p", "br", "strong", "em", "a"]`,
  um `<form>` enviado pelo usuário sai do resultado. `iframe` e as tags de formulário podem ser listadas com o
  `SafeMode` desligado, o padrão da 4.x; com o `SafeMode` ligado, impedem a aplicação de subir. `script`, `object`,
  `embed`, `applet`, `base`, `meta`, `link`, `frame` e `frameset` não podem ser liberadas, com ou sem o `SafeMode`, e
  impedem a aplicação de subir.
- **`AllowedAttributes`**: sem a opção, passam `href`, `src`, `alt`, `title`, `style` e `target`, entre outros;
  `class`, `id`, `contenteditable` e os `data-*` saem. Numa lista própria, inclua `href` e `src` para manter links e
  imagens, e `style` para `AllowedCssProperties` ter efeito: com `["href"]`, o `title` e o `style` saem das tags. O
  `name` sai sempre de `embed`, `form`, `iframe`, `img` e `object`, mesmo liberado, porque o navegador expõe esses
  nomes como propriedades de `document` e `window`, e um `<img name="getElementById">` substituiria a função da página
  (DOM clobbering). `srcdoc` pode ser listado com o `SafeMode` desligado, o padrão da 4.x; com o `SafeMode` ligado,
  impede a aplicação de subir.
  Atributos de evento (`on*`) impedem a aplicação de subir, com ou sem o `SafeMode`.
- **`AllowedSchemes`**: vale para `href`, `src`, `action`, `formaction`, `poster`, `cite` e os demais atributos de
  URL. Uma URL com outro esquema perde o atributo, e a tag fica: com `["https", "mailto"]`,
  `<a href="http://exemplo.com">` vira `<a>`. A lista informada substitui `http` e `https`. Uma URL **sem esquema**
  não é conferida e passa como está: `/a.png`, `uploads/b.png` e também `//outro-site.com/c.png`, que o navegador
  busca em outro host. O esquema é aceito com ou sem os dois-pontos e sem diferenciar maiúsculas. `javascript`,
  `vbscript` e `data` impedem a aplicação de subir.
- **`AllowedCssProperties`**: uma declaração com propriedade fora da lista sai do `style`, e as demais ficam: com
  `["color"]`, `style="color: red; font-weight: bold"` fica só com a cor. Valores com `expression()` ou com `url()`
  de um esquema fora de `AllowedSchemes` também saem. Só tem efeito com `style` em `AllowedAttributes`, o que já vale
  sem aquela opção. Para conteúdo de usuários, informe uma lista própria (veja
  [Boas Práticas](#-boas-práticas), item 7).
- **`AllowedClasses`**: informar as classes libera o atributo `class` só com elas, diferenciando maiúsculas de
  minúsculas: com `["destaque"]`, `class="destaque outra"` vira `class="destaque"`, e uma tag sem nenhuma classe da
  lista perde o atributo. Com `["*"]`, o `class` passa com qualquer classe, sem conferência: o conteúdo pode usar
  qualquer classe do CSS da página, inclusive as que escondem, sobrepõem ou imitam elementos dela. O `*` só é o
  curinga sozinho; junto de outras classes, vale como o nome de uma classe, como antes da 4.12.0 (na prática, nenhuma
  classe real se chama `*`), e as demais classes valem normalmente: `["*", "destaque"]` deixa passar só `destaque`.
  Na v5, o `*` junto de outras classes impede a aplicação de subir. Uma lista vazia ou só com itens em branco vale o
  padrão: o `class` sai. Com `class` em `AllowedAttributes` e sem esta lista, toda classe passa, como com `["*"]`.
- **`KeepChildNodes`**: com `false`, `<p>a<custom><b>negrito</b></custom>c</p>` vira `<p>ac</p>`; com `true`, só a
  tag sai, e o conteúdo fica e passa pelas mesmas regras: `<p>a<b>negrito</b>c</p>`. O texto de um `<script>`
  removido também fica, como texto visível e escapado, sem executar: `a<script>alert(1)</script>b` vira `aalert(1)b`.
- **`SafeMode`**: com `false`, o padrão da 4.x, `iframe` e `srcdoc` podem ser listados, como antes da opção existir, e
  só passam se listados. Com `true`, `iframe`, `form`, `input`, `button`, `select`, `textarea`, `option` ou `optgroup`
  em `AllowedTags`, ou `srcdoc` em `AllowedAttributes`, impede a aplicação de subir: o item nunca é descartado em
  silêncio. Sem essas listas, as tags de formulário saem da lista padrão: um `<form>` enviado pelo usuário sai do
  resultado com o conteúdo, ou só a tag com `KeepChildNodes`. Ligue para adiantar a regra da v5, onde o modo seguro
  vem ligado. As tags bloqueadas e os atributos de evento são recusados nos dois casos.

  > **Riscos do `iframe`.** Um `<iframe src="https://...">` no HTML enviado por um usuário abre outro site dentro da
  > sua página, com o endereço e a aparência dela:
  >
  > - **phishing**: uma tela de login falsa, servida pelo site do atacante, aparece dentro de uma página confiável e
  >   recebe o que o usuário digitar;
  > - **clickjacking**: um quadro transparente ou disfarçado sobre um botão da página captura o clique do usuário
  >   para o outro site;
  > - **conteúdo externo**: o site do quadro muda o que mostra a qualquer momento, sem passar de novo pelo
  >   sanitizador, e recebe o IP e o navegador de cada visitante;
  > - **documento à parte**: o `srcdoc` desenha um documento inteiro dentro do quadro, com a origem da página e fora
  >   do layout e do CSS dela, o que facilita forjar uma tela completa. O conteúdo do `srcdoc` passa pelas mesmas
  >   regras do sanitizador.
  >
  > Do `src`, só o esquema é conferido, por `AllowedSchemes`; o host não é. Libere o `iframe` só para conteúdo de
  > autores confiáveis e limite os hosts aceitos com a diretiva `frame-src` da Content-Security-Policy da página que
  > exibe o conteúdo.

  > **Riscos dos formulários.** Um `<form action="https://...">` com um campo de senha e um botão imita a tela de
  > login da página e envia o que o usuário digitar para o site do atacante: do `action`, só o esquema é conferido.
  > Com o `SafeMode` desligado, o padrão da 4.x, os formulários passam pela lista padrão; para conteúdo de usuários,
  > ligue o `SafeMode` ou informe uma lista sem eles, e limite os destinos com a diretiva `form-action` da
  > Content-Security-Policy.


### Opções de URL — `Sanitizers:Url`

Valem só para o `IUrlSanitizerService`: os atributos de URL do HTML seguem `Sanitizers:Html:AllowedSchemes`, e as
URLs do conteúdo do wysiwyg seguem a regra fixa do componente.

| Propriedade        | Tipo      | Padrão          | Para que serve                                               |
| ------------------ | --------- | --------------- | ------------------------------------------------------------ |
| `AllowedSchemes`   | string[]? | `http`, `https` | Esquemas aceitos em URL absoluta, como `mailto` e `tel`      |
| `AllowRelative`    | bool      | `false`         | Aceita URL relativa com prefixo `/`, `#`, `?`, `./` ou `../` |
| `AllowCredentials` | bool      | `false`         | Aceita usuário e senha na URL (`https://usuario:senha@host`) |

- **`AllowedSchemes`**: uma URL absoluta com outro esquema é recusada (`Sanitize` devolve texto vazio e `IsSafe`,
  `false`); com o padrão, `mailto:` e `tel:` são recusados. A lista informada substitui `http` e `https`: com
  `["https", "mailto"]`, `http://exemplo.com` passa a ser recusada. `javascript`, `vbscript` e `data` impedem a
  aplicação de subir.
- **`AllowRelative`**: com `true`, a URL relativa passa como está. Um caminho sem prefixo (`uploads/x.png`)
  continua recusado. Uma URL que começa com `//` ou `/\` (`//outro-site.com/x`) também conta como relativa e passa,
  embora o navegador a leve a outro host: não use a opção para garantir que um link fica no próprio site.
- **`AllowCredentials`**: com `false`, uma URL com qualquer coisa antes do `@` do host é recusada, inclusive
  `https://banco.com@golpe.com`, que leva a `golpe.com` enquanto exibe outro nome. No `mailto:`, o que vem antes do
  `@` é o endereço, e a URL passa. Com `true`, a URL passa como está, com as credenciais.

### Opções do wysiwyg — `Sanitizers:Wysiwyg`

| Propriedade   | Tipo | Padrão | Para que serve                       |
| ------------- | ---- | ------ | ------------------------------------ |
| `AllowImages` | bool | `true` | Mantém os nós de imagem do documento |
| `AllowVideos` | bool | `true` | Mantém os nós de vídeo do documento  |

- **`AllowImages`** e **`AllowVideos`**: com `true`, a mídia fica quando o `src` é aceito pela regra do componente,
  e sai inteira quando não é; um `poster` com URL recusada sai sozinho. Com `false`, toda imagem (ou todo vídeo) sai
  do documento, mesmo com URL aceita, e o resto do conteúdo fica. Desligue quando a toolbar do editor não tem o grupo
  `media`: sem isso, um JSON montado fora do editor ainda pode trazer uma imagem apontando para um servidor de
  rastreamento.

As demais regras do wysiwyg são as do componente e não são configuráveis: o conteúdo aceito no servidor precisa
ser o mesmo que o editor e o viewer aceitam.

---

## 🧹 Sanitizadores

### HTML — `IHtmlSanitizerService`

`Sanitize(html)` devolve o fragmento só com as tags, os atributos, os esquemas e o CSS permitidos. Entrada nula ou
em branco vira texto vazio. Scripts, atributos de evento, `javascript:` em qualquer grafia (maiúsculas, entidades,
tabulação no meio) e `expression()` no CSS não sobrevivem.

O trabalho que uma entrada pode dar tem limite, para que um HTML pequeno, montado para isso, não ocupe a memória nem a
pilha do processo. O limite vale para a memória da análise, a pilha e o tamanho da árvore gerada; o da memória e o da
árvore crescem com o tamanho da entrada, e o HTML comum fica longe deles. O HTML que passa do limite é sanitizado de
novo:

1. sem as tags de formatação (`b`, `i`, `em`, `font` e semelhantes);
2. se ainda não couber, também sem folhas de estilo, links, blocos pré-formatados e `iframe`;
3. se ainda não couber, o resultado é texto vazio.

Nos dois primeiros casos o texto fica. Nenhuma exceção é lançada e nada avisa a aplicação: quando uma entrada que não
está em branco voltar vazia, trate-a como conteúdo recusado. Algumas repetições longas, que nada acrescentam ao
HTML, saem mais curtas, também dentro de texto e de valor de atributo.

O CSS tem limite próprio, porque custa muito mais para ler do que o HTML. O `style` que se repete demais sai do
elemento, e a folha de estilo no mesmo caso sai vazia; as tags, o texto e os outros estilos ficam. Quando o CSS do
documento inteiro passa do limite, os estilos dali em diante também saem. O HTML comum fica abaixo dele.

### URL — `IUrlSanitizerService`

`Sanitize(url)` devolve a URL limpa quando ela é aceita, ou texto vazio quando não é; `IsSafe(url)` responde o mesmo
como booleano. As regras são as do `isSafeUrl` do `@tooark/wysiwyg`, para que uma URL tenha o mesmo destino no
navegador e no servidor:

1. caracteres de controle e espaços saem de **toda** a URL, porque o navegador os ignora e `java\tscript:` vira
   `javascript:`;
2. relativa é a que começa com `/`, `#`, `?`, `./` ou `../`, e só passa com `AllowRelative`;
3. absoluta precisa de um esquema da lista;
4. usuário e senha na URL são recusados, salvo com `AllowCredentials`, também numa URL relativa ao esquema
   (`//banco.com@golpe.com`, em qualquer grafia que o navegador lê como `//`, como `/\` ou `///`). No `mailto`, o que
   vem antes do `@` é o endereço, e não credencial.

A URL devolvida é a limpa, **sem normalização**: o que o navegador vai interpretar é exatamente o que foi validado.

### Conteúdo do `@tooark/wysiwyg` — `IWysiwygSanitizerService`

O componente nunca trabalha com HTML: o conteúdo é o JSON do Tiptap, e ele o sanitiza no navegador com
`sanitizeWysiwygContent`. Só que o JSON que chega à API pode não ter passado pelo editor: uma requisição montada à
mão manda o que quiser. O serviço aplica as mesmas regras no servidor e **reconstrói** o documento só com o que a
lista de permissão conhece. Chaves e atributos desconhecidos não são copiados.

Nós e marcas aceitos, os do schema do `@tooark/wysiwyg` 1.4:

| Nó                                                                           | Atributos                                              |
| ---------------------------------------------------------------------------- | ------------------------------------------------------ |
| `doc`, `blockquote`, `bulletList`, `listItem`, `hardBreak`, `horizontalRule` | —                                                      |
| `paragraph`                                                                  | `textAlign`                                            |
| `heading`                                                                    | `level` (1 a 4), `textAlign`                           |
| `text`                                                                       | o texto, não vazio, e as marcas                        |
| `orderedList`                                                                | `start` (inteiro), `type` (`1`, `a`, `A`, `i`, `I`)    |
| `codeBlock`                                                                  | `language`                                             |
| `image`                                                                      | `src` (obrigatório), `alt`, `title`, `width`, `height` |
| `video`                                                                      | `src` (obrigatório), `poster`, `title`                 |

| Marca                                           | Atributos                                      |
| ----------------------------------------------- | ---------------------------------------------- |
| `bold`, `italic`, `underline`, `strike`, `code` | —                                              |
| `link`                                          | `href` (obrigatório), `target`, `rel`, `title` |
| `textStyle`                                     | `color`, `backgroundColor`                     |
| `highlight`                                     | `color`                                        |

As regras:

- **nó ou marca fora do schema** cai; o nó cai com os filhos;
- **URLs** (`href`, `src`, `poster`) seguem a regra de URL acima com `http`, `https`, `mailto`, `tel` e relativas
  com prefixo, como no componente. O link recusado sai da marca e o texto fica; a imagem ou o vídeo recusado sai do
  documento; o `poster` recusado sai sozinho;
- **cores** só em hex, nome CSS ou `rgb()`/`hsl()` sem `;`. As demais (`oklch()`, `var()`) caem, como no componente;
- **`textAlign`** só em `left`, `center`, `right` e `justify`; o **`level`** do título vira inteiro entre 1 e 4, e 1
  quando não é inteiro;
- **nó de texto vazio** cai, porque o ProseMirror o recusa e o documento inteiro deixaria de abrir;
- **documento que perde todos os blocos** vira o documento vazio do componente (um parágrafo);
- **aninhamento** além de 64 níveis é cortado.

`Sanitize(JsonNode)` devolve um `JsonObject` novo; `Sanitize(string)` devolve o JSON em texto, com os acentos
legíveis e `<`, `>`, `&` e aspas escapados, para continuar seguro se for embutido numa página. Entrada nula, JSON
inválido ou raiz que não é `doc` devolvem nulo.

> **Versão do componente.** O schema acompanha o `@tooark/wysiwyg` 1.4. Um nó ou atributo novo no componente
> precisa de uma versão nova deste pacote; até lá, o servidor o remove.

---

## 📝 Exemplos de Uso

### Gravando o conteúdo do editor

O `<ark-wysiwyg-editor>` emite o JSON no evento `ark-wysiwyg-change`. A API sanitiza antes de gravar, e o mesmo JSON
volta para o `<ark-wysiwyg-viewer>`:

```csharp
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Tooark.Sanitizers.Interfaces;

public sealed record SalvarArtigoDto(string Titulo, JsonObject Conteudo);

[ApiController]
[Route("artigos")]
public sealed class ArtigoController(IWysiwygSanitizerService wysiwyg) : ControllerBase
{
  [HttpPost]
  public IActionResult Salvar([FromBody] SalvarArtigoDto dto)
  {
    // Nulo quando o JSON não é um documento do editor
    var conteudo = wysiwyg.Sanitize(dto.Conteudo);

    if (conteudo is null)
    {
      return BadRequest();
    }

    // Grave conteudo.ToJsonString(): é o que o viewer recebe de volta
    return Ok();
  }
}
```

### Link informado pelo usuário

```csharp
using Tooark.Sanitizers.Interfaces;

public sealed class PerfilService(IUrlSanitizerService urls)
{
  // Texto vazio quando o link é recusado
  public string SiteDoPerfil(string? site) => urls.Sanitize(site);
}
```

```csharp
urls.Sanitize("https://tooark.com");        // "https://tooark.com"
urls.Sanitize(" java\tscript:alert(1)");    // ""
urls.Sanitize("data:text/html,<script>");   // ""
urls.IsSafe("https://banco.com@golpe.com"); // false
```

### HTML de uma fonte externa

```csharp
using Tooark.Sanitizers.Interfaces;

public sealed class ImportacaoService(IHtmlSanitizerService html)
{
  public string Limpar(string conteudoImportado) => html.Sanitize(conteudoImportado);
}
```

```csharp
html.Sanitize("<p onclick=\"alert(1)\">Olá <script>alert(1)</script></p>"); // "<p>Olá </p>"
html.Sanitize("<a href=\"javascript:alert(1)\">link</a>");                  // "<a>link</a>"
```

### Sem injeção de dependência

Os serviços têm construtor público, para uso em ferramentas e testes:

```csharp
using Microsoft.Extensions.Options;
using Tooark.Sanitizers;
using Tooark.Sanitizers.Options;

var opcoes = Options.Create(new SanitizerOptions());
var wysiwyg = new WysiwygSanitizerService(opcoes);
```

---

## 📋 Dependências

| Pacote                                                                                                                                          | Versão   | Descrição                                 |
| ----------------------------------------------------------------------------------------------------------------------------------------------- | -------- | ----------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                                         | 4.x      | Exceções (`InternalServerErrorException`) |
| [`HtmlSanitizer`](https://www.nuget.org/packages/HtmlSanitizer)                                                                                 | 11.x     | Sanitização de HTML, sobre o AngleSharp   |
| [`AngleSharp`](https://www.nuget.org/packages/AngleSharp)                                                                                       | 1.x      | Análise do HTML, com o limite de trabalho |
| [`AngleSharp.Css`](https://www.nuget.org/packages/AngleSharp.Css)                                                                               | 1.x      | Análise do CSS, com o limite de trabalho  |
| [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)   | 8.x/10.x | Leitura das opções da configuração        |
| [`Microsoft.Extensions.DependencyInjection.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions) | 8.x/10.x | Registro no container                     |

---

## 🎯 Boas Práticas

1. **Sanitize na entrada e continue codificando na saída** — sanitizar antes de gravar não dispensa o encoding do
   contexto na exibição (Razor, `textContent`, atributos entre aspas).
2. **Sanitize o JSON do editor no servidor** — o componente sanitiza no navegador, mas a API recebe o que qualquer
   cliente mandar.
3. **Liste só o que o conteúdo precisa** — reduza a lista de tags do HTML em vez de ampliá-la.
4. **Desligue a mídia que a aplicação não usa** — sem o grupo `media` no editor, `AllowImages` e `AllowVideos` em
   `false` evitam uma imagem apontando para um servidor de rastreamento.
5. **Não use o sanitizador de URL para validar redirecionamento** — com `AllowRelative`, `//outro.com` passa como
   relativa, como no componente, e leva a outro host. Para um `returnUrl`, use o `Url.IsLocalUrl` do ASP.NET Core.
6. **Ligue o `SafeMode` para conteúdo de usuários** — é o padrão da v5; deixe desligado só para conteúdo de autores
   confiáveis que precisa de quadros ou formulários, e limite os destinos com o `frame-src` e o `form-action` da CSP.
7. **Limite o CSS do conteúdo de usuários** — a lista padrão aceita `position`, `z-index` e `opacity`: um elemento do
   HTML sanitizado pode cobrir a página, até invisível, e receber os cliques. A correção da lista padrão vem na 5.2.0,
   prevista para 03/01/2027. Até lá, libere só a formatação que você usa:

   ```json
   {
     "Sanitizers": {
       "Html": {
         "AllowedCssProperties": ["color", "background-color", "font-weight", "font-style", "text-align"]
       }
     }
   }
   ```

8. **Limite o tamanho da entrada** — o limite de trabalho é proporcional à entrada, e um HTML grande continua custando
   na proporção do tamanho dele.

---

## ⚠️ Códigos de Erro e Soluções

Os erros são de configuração: `InternalServerErrorException` lançada **no registro** (`AddTooarkSanitizers`) ou
na criação do serviço sem injeção de dependência. A sanitização em si não lança: o que não é aceito é removido.

| Mensagem                                                      | Descrição                                                              | Solução                                                                     |
| ------------------------------------------------------------- | ---------------------------------------------------------------------- | --------------------------------------------------------------------------- |
| `Options.Sanitizers.SchemeNotAllowed;{esquema}`               | `javascript`, `vbscript` ou `data` na lista de esquemas                | Remova o esquema; ele executa código ou embute conteúdo                     |
| `Options.Sanitizers.SchemeInvalid;{esquema}`                  | Esquema com sintaxe inválida, ou em branco                             | Use letras, dígitos, `+`, `-` ou `.`, começando por letra                   |
| `Options.Sanitizers.Html.TagNotAllowed;{tag}`                 | Tag bloqueada em `AllowedTags`                                         | Remova a tag; ela executa código ou carrega conteúdo externo                |
| `Options.Sanitizers.Html.AttributeNotAllowed;{nome}`          | Atributo de evento (`on*`) em `AllowedAttributes`                      | Remova o atributo; ele executa código em qualquer tag                       |
| `Options.Sanitizers.Html.TagRequiresSafeModeOff;{tag}`        | `iframe` ou tag de formulário em `AllowedTags` com o `SafeMode` ligado | Remova a tag, ou ponha `SafeMode` em `false` depois de pesar os riscos      |
| `Options.Sanitizers.Html.AttributeRequiresSafeModeOff;{nome}` | `srcdoc` em `AllowedAttributes` com o `SafeMode` ligado                | Remova o atributo, ou ponha `SafeMode` em `false` depois de pesar os riscos |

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

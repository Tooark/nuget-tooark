# Tooark.Media.Video

Biblioteca que transforma um vídeo enviado em versões para streaming chamando o ffmpeg e o ffprobe que a aplicação instala: análise com listas de contêineres e de codecs aceitos e limites, HLS com segmentos CMAF e MP4 por resolução em H.264 e AAC (HDR com os tons convertidos para SDR, e uma série HDR em HEVC opcional), e um pôster em WebP.

Um vídeo entra, uma pasta com as versões sai: o pacote não depende do
[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md), de fila nem de
banco. Guardar o original, enfileirar o trabalho, enviar a pasta, marcar o envio como pronto e servir o player fica com a
aplicação. O equivalente para imagem é o
[`Tooark.Media.Image`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Media.Image/README.pt-BR.md).

📖 **Documentação:** [Tooark.Media.Video no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.media.video.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Media.Video/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Visão Geral](#-visão-geral)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [Serviço](#-serviço)
- [Saída](#-saída)
- [HDR](#-hdr)
- [Segurança](#-segurança)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Servindo o HLS](#-servindo-o-hls)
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

O [FFmpeg](https://ffmpeg.org) é o conjunto de ferramentas de código aberto por trás da maior parte do processamento de
vídeo: o `ffprobe` lê o que um arquivo contém (contêiner, fluxos, duração, rotação), e o `ffmpeg` decodifica,
redimensiona e codifica. O pacote chama os dois como processos separados, **sem biblioteca intermediária**, e não os
distribui: a aplicação instala o FFmpeg na máquina ou na imagem do contêiner.

O que sai é o que um navegador e um celular reproduzem:

- **H.264 e AAC:** os codecs de vídeo e de áudio que todo navegador e aparelho decodifica em hardware. Um vídeo gravado
  em HDR (PQ ou HLG, como gravam o iPhone e a maioria dos Android recentes) tem os tons convertidos para SDR, para as
  cores não saírem lavadas.
- **Série HDR, opcional:** com o `HdrOutput`, um vídeo em HDR sai também em HEVC (H.265) de 10 bits com o PQ ou o HLG
  dele, no mesmo HLS, e o player escolhe a série que consegue tocar (veja [HDR](#-hdr)).
- **MP4 por resolução:** um arquivo por versão, com o índice no início, para download ou para uma tag `<video>` simples.
- **HLS com segmentos CMAF:** uma playlist principal que lista as versões e, por versão, uma playlist e segmentos fMP4
  curtos. O player escolhe a versão pela banda disponível e troca no meio do vídeo. O Safari reproduz HLS direto; os
  navegadores sem HLS nativo usam um player em JavaScript, como o hls.js.
- **Um pôster:** o quadro mostrado antes de o vídeo começar, em WebP ou JPEG.

| Peça                  | O que faz                                                                                                                |
| --------------------- | ------------------------------------------------------------------------------------------------------------------------ |
| `IVideoProcessor`     | `EnsureAvailableAsync` confere o FFmpeg; `ProbeAsync` analisa um vídeo; `ProcessAsync` gera as versões                   |
| `VideoProcessRequest` | Resoluções, saídas (HLS, MP4) e pôster de um processamento                                                               |
| `VideoInfo`           | O que a análise encontrou: contêiner, duração, tamanho de exibição, rotação, codecs, faixa dinâmica, quadros por segundo |
| `VideoProcessResult`  | As versões, a playlist principal do HLS, o pôster e cada arquivo gravado, com o tipo do conteúdo                         |
| `VideoProgress`       | Etapa e percentual, informados enquanto o ffmpeg codifica                                                                |
| `MediaVideoOptions`   | Opções da seção `Media:Video`: binários, limites, contêineres, codecs, codificação, HDR, conferência no startup          |
| `AddTooarkMediaVideo` | Registra o serviço                                                                                                       |

O processamento ocupa a CPU: numa medição num Intel i7, 30 segundos de 1080p em 1080p, 720p e 360p levaram cerca de 36
segundos. Rode num worker, nunca na requisição.

O pacote fica fora do agregador `Tooark`, como o `Tooark.Media.Image`: uma aplicação que não processa vídeos não precisa
dele.

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Media.Video
```

O FFmpeg é instalado à parte, com o `ffmpeg` e o `ffprobe` no `PATH` ou nos caminhos das opções. A versão precisa:

- dos codificadores `libx264` e `aac`;
- dos filtros `zscale` e `tonemap`, que convertem um vídeo em HDR para SDR (o `zscale` vem da biblioteca zimg);
- do codificador `libx265`, só com o `HdrOutput`;
- do codificador `libwebp`, só para o pôster em WebP.

Os pacotes do FFmpeg do Debian, do Ubuntu e do Alpine têm todos, e a versão da gyan.dev no Windows também; no macOS, o
`ffmpeg` comum do Homebrew não tem o zimg nem o WebP (veja abaixo). O pacote foi testado com o FFmpeg 9.0.2 e 8.0.1; o
repositório só roda os testes com o FFmpeg na versão 6.1 ou mais nova. Para conferir uma versão:
`ffmpeg -hide_banner -filters | grep -E "zscale|tonemap"` e `ffmpeg -hide_banner -encoders | grep -E "libx264|libx265|libwebp"`.

### Contêiner (Debian ou Ubuntu)

```dockerfile
FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update \
 && apt-get install -y --no-install-recommends ffmpeg \
 && rm -rf /var/lib/apt/lists/*
```

### Contêiner (Alpine)

```dockerfile
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine
RUN apk add --no-cache ffmpeg
```

### Windows

```powershell
winget install Gyan.FFmpeg
```

O instalador põe o `ffmpeg.exe` e o `ffprobe.exe` no `PATH` das sessões novas; reinicie o terminal ou o serviço. Sem o
`PATH`, informe o `FFmpegPath` e o `FFprobePath` com os caminhos completos.

### macOS

```bash
brew install ffmpeg-full
```

A fórmula `ffmpeg` comum não tem o zimg (o filtro `zscale`) nem o WebP; a `ffmpeg-full` tem os dois, e o `libx265`. Ela
fica fora do `PATH` (keg-only): informe `FFmpegPath` e `FFprobePath` com `$(brew --prefix ffmpeg-full)/bin/ffmpeg` e
`.../ffprobe`, ou ponha essa pasta no `PATH`.

Com o `CheckOnStartup` ligado (o padrão), a falta de um binário, de um codificador ou de um filtro impede a aplicação de
subir, com `Media.Video.BinaryNotFound`, `Media.Video.EncoderNotAvailable` ou `Media.Video.FilterNotAvailable`. Com ele
desligado, ou numa aplicação sem o host genérico, a conferência roda no primeiro uso.

---

## ⚙️ Configuração

### appsettings.json

Toda opção tem padrão; a seção pode ficar de fora.

```json
{
  "Media": {
    "Video": {
      "FFmpegPath": null,
      "FFprobePath": null,
      "MaxInputBytes": 4294967296,
      "MaxDurationSeconds": 1800,
      "MaxWidth": 4096,
      "MaxHeight": 4096,
      "AllowedContainers": ["mp4", "mov", "webm", "mkv"],
      "AllowedVideoCodecs": [
        "h264",
        "hevc",
        "vp8",
        "vp9",
        "av1",
        "mpeg4",
        "prores"
      ],
      "AllowedAudioCodecs": [
        "aac",
        "mp3",
        "opus",
        "vorbis",
        "flac",
        "alac",
        "ac3",
        "eac3",
        "pcm"
      ],
      "TimeoutSeconds": 7200,
      "ProbeTimeoutSeconds": 30,
      "Threads": 0,
      "SegmentDurationSeconds": 6,
      "Preset": "veryfast",
      "Crf": 23,
      "MaxFrameRate": 60,
      "HdrOutput": false,
      "HdrSdrFallback": true,
      "HdrCrf": 28,
      "CheckOnStartup": true
    }
  }
}
```

### Program.cs

```csharp
using Tooark.Media.Video.Injections;

builder.Services.AddTooarkMediaVideo(builder.Configuration);

// Ou sem a configuração, só pelo código
builder.Services.AddTooarkMediaVideo(options => options.MaxDurationSeconds = 600);
```

A seção é lida no registro com a
[configuração estrita](https://github.com/Tooark/nuget-tooark/blob/main/README.pt-BR.md#️-configuração-estrita): uma
chave desconhecida falha ali. A `Action` é aplicada por cima da seção. Os valores são conferidos no início da
aplicação (`ValidateOnStart`), com as opções finais, sem executar o FFmpeg: um valor fora da faixa impede a aplicação
de subir, com `Options.Media.Video.ValueInvalid;{chave};{mínimo};{máximo}`. Sem host, a falha chega na primeira
injeção do serviço. Para receber a falha logo depois de montar o container, chame
`provider.GetService<IStartupValidator>()?.Validate()`. Só o primeiro registro define as opções do serviço: a segunda
chamada só confere a própria seção. O `CheckOnStartup` também vem das opções finais.

Os limites das faixas são constantes públicas de `MediaVideoOptions`, para a aplicação que confere as próprias
configurações com eles: `MaximumInputBytes`, `MaximumDurationSeconds`, `MaximumDimension`, `MaximumTimeoutSeconds`,
`MaximumProbeTimeoutSeconds`, `MaximumThreads`, `MaximumSegmentDurationSeconds`, `MinimumCrf`, `MaximumCrf` e
`MaximumFrameRate`.

### De onde vêm as opções

As opções se somam a partir de três lugares e são conferidas juntas no início da aplicação. O valor conferido no
início vale até a aplicação reiniciar: uma recarga da configuração depois do início, como a de um `appsettings.json`
editado com a aplicação no ar, não chega às opções, nem pelo `IOptionsMonitor<T>`, nem aos serviços, não é conferida e
não derruba a aplicação.

**1. A seção** (`appsettings.json` ou outra fonte de configuração):

```csharp
builder.Services.AddTooarkMediaVideo(builder.Configuration);
```

**2. A `Action` do registro**, que roda depois da leitura da seção:

```csharp
builder.Services.AddTooarkMediaVideo(builder.Configuration, options => options.MaxDurationSeconds = 600);
```

**3. Um `services.Configure` ou `PostConfigure` à parte**, como o de um módulo da aplicação:

```csharp
using Tooark.Media.Video.Options;

builder.Services.AddTooarkMediaVideo(builder.Configuration);

builder.Services.PostConfigure<MediaVideoOptions>(options => options.CheckOnStartup = false);
```

Um `services.Configure` registrado antes do `AddTooarkMediaVideo` roda antes da leitura da seção: uma chave que também
está na seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima dela.

### Opções — `Media:Video`

| Opção                    | Padrão                        | O que faz                                                                         |
| ------------------------ | ----------------------------- | --------------------------------------------------------------------------------- |
| `FFmpegPath`             | nenhum: o `ffmpeg` do `PATH`  | Caminho completo do executável do ffmpeg                                          |
| `FFprobePath`            | nenhum: o `ffprobe` do `PATH` | Caminho completo do executável do ffprobe                                         |
| `MaxInputBytes`          | `4294967296` (4 GiB)          | Maior vídeo, de 1 byte a 1 TiB, conferido pelo tamanho do arquivo                 |
| `MaxDurationSeconds`     | `1800` (30 minutos)           | Maior duração, de 1 a 86400 segundos, conferida na análise                        |
| `MaxWidth`               | `4096`                        | Maior largura de exibição, de 1 a 16384 pixels, conferida na análise              |
| `MaxHeight`              | `4096`                        | Maior altura de exibição, de 1 a 16384 pixels, conferida na análise               |
| `AllowedContainers`      | `mp4`, `mov`, `webm`, `mkv`   | Contêineres aceitos, pelo conteúdo                                                |
| `AllowedVideoCodecs`     | os sete suportados            | Codecs de vídeo aceitos, e os únicos decodificadores de vídeo que abrem o arquivo |
| `AllowedAudioCodecs`     | os nove suportados            | Codecs de áudio aceitos, e os únicos decodificadores de áudio que abrem o arquivo |
| `TimeoutSeconds`         | `7200` (duas horas)           | Maior tempo de cada execução do ffmpeg, de 1 a 172800 segundos                    |
| `ProbeTimeoutSeconds`    | `30`                          | Maior tempo da análise, de 1 a 3600 segundos                                      |
| `Threads`                | `0` (o ffmpeg decide)         | Threads do ffmpeg, de 0 a 64                                                      |
| `SegmentDurationSeconds` | `6`                           | Duração dos segmentos do HLS e intervalo dos quadros-chave, de 1 a 30 segundos    |
| `Preset`                 | `veryfast`                    | Preset do libx264 (e do libx265 na série HDR), de `ultrafast` a `veryslow`        |
| `Crf`                    | `23`                          | Qualidade constante do libx264, de 16 a 35                                        |
| `MaxFrameRate`           | `60`                          | Maior número de quadros por segundo das versões, de 1 a 240                       |
| `HdrOutput`              | `false`                       | Entrega também um vídeo em HDR numa série em HEVC de 10 bits                      |
| `HdrSdrFallback`         | `true`                        | Mantém a série SDR junto da HDR                                                   |
| `HdrCrf`                 | `28`                          | Qualidade constante do libx265 na série HDR, de 16 a 35                           |
| `CheckOnStartup`         | `true`                        | Confere o FFmpeg quando o host sobe                                               |

O que cada opção muda na prática:

- **`FFmpegPath` e `FFprobePath`:** sem elas, valem o primeiro `ffmpeg` e o primeiro `ffprobe` do `PATH`, resolvidos para
  o caminho completo uma vez. Um caminho relativo falha no startup com `Options.Media.Video.PathInvalid`; um caminho que
  não existe falha com `Media.Video.BinaryNotFound` quando o host sobe (`CheckOnStartup`), ou no primeiro uso.
- **`MaxInputBytes`:** conferido pelo tamanho do arquivo, antes de qualquer processo, com `File.SizeExceeded;{limite}`
  (413). 4 GiB cobrem uns 25 minutos de 4K a 30 quadros gravados em HEVC por um iPhone (cerca de 170 MB por minuto, pela
  Apple), e bem mais em 1080p.
- **`MaxDurationSeconds`:** conferida na duração que o contêiner declara, antes da codificação, que é a etapa cara
  (`Media.Video.DurationExceeded`, 422). A duração declarada vem do arquivo e pode mentir: a saída também é cortada nela,
  e sem duração declarada (WebM gravado pelo navegador), neste limite.
- **`MaxWidth` e `MaxHeight`:** conferidas no tamanho de exibição, depois da rotação e da proporção do pixel (um
  vídeo 1440×1080 com pixel 4:3 conta, e sai, como 1920×1080). 4096 cabe o 4K de celular (3840×2160 deitado ou 2160×3840
  em pé) e o 4K de cinema (`Media.Video.DimensionsExceeded`, 422).
- **`AllowedContainers`:** o contêiner é o real, reconhecido pelos bytes: um AVI ou uma playlist HLS chamada `video.mp4`
  é recusado com `Media.Video.FormatNotAllowed` (415) antes de o FFmpeg ser chamado. A lista informada substitui a padrão;
  os nomes não diferenciam maiúsculas. Um nome fora dos quatro falha no startup com
  `Options.Media.Video.ContainerNotSupported`, e a lista vazia, com `Options.Media.Video.ContainersRequired`.
- **`AllowedVideoCodecs` e `AllowedAudioCodecs`:** dentro de um contêiner aceito, o vídeo ainda pode estar em qualquer
  codec que o FFmpeg conheça, e cada decodificador é mais código nativo lendo um arquivo de fora. Só os decodificadores
  destes codecs abrem o arquivo, inclusive na análise (`-codec_whitelist`): um vídeo ou áudio em outro codec é recusado
  com `Media.Video.CodecNotAllowed;{codec}` (415) antes da codificação. A análise abre **todos os fluxos** do arquivo, e
  não só o vídeo e o áudio que viram versões: uma legenda, uma capa embutida ou um segundo áudio em codec fora das
  listas também recusa o arquivo, com o nome do decodificador (`srt`, `mov_text`, `png`). Uma trilha de dados sem
  decodificador, como o timecode das câmeras, não conta. Vídeo suportado: `h264`, `hevc`, `vp8`, `vp9`, `av1`, `mpeg4`
  e `prores`; áudio: `aac`, `mp3`, `opus`, `vorbis`, `flac`, `alac`, `ac3`, `eac3` e `pcm` (sem compressão, inteiro ou
  ponto flutuante). A lista informada substitui a padrão; os nomes não diferenciam maiúsculas. Um nome fora dos
  suportados falha no startup com `Options.Media.Video.CodecNotSupported`, e a lista vazia, com
  `Options.Media.Video.CodecsRequired`. O vídeo sem áudio passa com qualquer lista; o áudio aceito vira AAC.
- **`TimeoutSeconds`:** passado o tempo, o processo do ffmpeg é encerrado com os filhos e o processamento falha com
  `Media.Video.Timeout` (504), apagando o que foi gravado. Um processo filho que fique com a saída aberta não segura o
  trabalho além do limite. Vale para cada execução: com a série HDR, a codificação SDR e
  a HDR têm o limite cada uma. Duas horas cobrem com folga 30 minutos de vídeo em 1080p no H.264; a série HDR e um
  original em 4K levam bem mais (na medição da seção [HDR](#-hdr), 30 minutos de 4K levariam cerca de 96 minutos na
  execução HDR, com 12 threads). Meça na máquina do worker e aumente junto com o `MaxDurationSeconds`.
- **`ProbeTimeoutSeconds`:** a análise lê só o começo do arquivo e leva menos de um segundo; um arquivo feito para travar
  o ffprobe não segura o worker além deste tempo. Passado o tempo, a análise falha com o mesmo
  `Media.Video.Timeout` (504).
- **O tempo esgotado não diz se a causa passa.** Uma máquina ocupada ou um disco lento passam; um vídeo longo demais
  para o limite, ou um arquivo feito para ser lento de decodificar, esgota o tempo toda vez. Por isso o tempo esgotado
  é um `GatewayTimeoutException` (504), que um worker pode tentar de novo, e não uma recusa do arquivo: tente algumas
  vezes, com uma pausa, e depois trate o arquivo como recusado. Se vídeos válidos esgotam o tempo, aumente o limite ou
  a CPU do worker.
- **`Threads`:** com vários vídeos processados ao mesmo tempo na mesma máquina, um número menor por vídeo evita que eles
  disputem os núcleos. Vale para a decodificação e para cada versão.
- **`SegmentDurationSeconds`:** é também o intervalo dos quadros-chave de todas as versões, alinhados para o player
  trocar de versão no limite de um segmento. 6 segundos é a recomendação da Apple: segmentos menores começam e trocam mais
  rápido, com mais arquivos e mais requisições.
- **`Preset`:** troca tempo de CPU por tamanho de arquivo: com a mesma qualidade, um preset mais lento gera um arquivo
  menor. O `veryfast` é bem mais rápido que o `medium`, com arquivos um pouco maiores, o que cabe num worker que processa
  os envios dos usuários. O nome não diferencia maiúsculas (`VeryFast` vale `veryfast`), e um nome fora da lista falha
  no startup com `Options.Media.Video.PresetNotSupported`.
- **`Crf`:** menor é melhor e maior; cada 6 pontos dobram ou dividem o tamanho, aproximadamente. Com 23, a perda não
  aparece no celular. A taxa de bits também tem um teto por resolução, para o HLS nunca passar da banda que a playlist
  declara.
- **`MaxFrameRate`:** um vídeo com mais quadros, como a câmera lenta de 240 fps do celular, sai com 60: acima disso o
  arquivo cresce e muitos aparelhos não reproduzem o H.264. Um vídeo com menos quadros mantém os dele.
- **`HdrOutput`:** desligado, um vídeo em HDR sai só em SDR, em H.264, com os tons convertidos: toca em qualquer tela.
  Ligado, sai também numa série HDR (`1080p-hdr`, `720p-hdr`, ...) em HEVC Main 10, codificada numa execução própria do
  ffmpeg que leva cerca de duas vezes a da SDR, e o FFmpeg precisa do `libx265`. Um vídeo em SDR sai só em SDR, porque
  não tem HDR para entregar. Detalhes em [HDR](#-hdr).
- **`HdrSdrFallback`:** ligado, o vídeo em HDR sai nas duas séries, e o player que não toca HEVC em HDR (um navegador
  num computador sem decodificação de HEVC por hardware, por exemplo) fica com a SDR. Desligado, sai só a série HDR, e
  esse player fica sem vídeo. Sem o `HdrOutput`, não tem efeito.
- **`HdrCrf`:** como no `Crf`, menor é melhor e maior. O HEVC chega à mesma qualidade com menos bits, e 28 no libx265
  fica perto de 23 no libx264. A série HDR usa o mesmo `Preset` e o mesmo teto de taxa de bits por resolução.
- **`CheckOnStartup`:** o registro adiciona um serviço hospedado (`IHostedService`) que, com a opção ligada nas opções
  finais, chama o `EnsureAvailableAsync` quando o host sobe: sem o FFmpeg completo (binários, codificadores, filtros
  e, com o `HdrOutput`, o `libx265`), a aplicação não sobe. Toda aplicação que registra o pacote precisa desse FFmpeg,
  inclusive uma API que só chama o `ProbeAsync`. Desligue numa aplicação que registra o pacote mas não processa vídeo,
  na seção, na `Action` ou num `Configure` à parte; a conferência passa a rodar no primeiro uso.

---

## 🧰 Serviço

```csharp
public interface IVideoProcessor
{
  Task EnsureAvailableAsync(CancellationToken cancellationToken = default);

  Task<VideoInfo> ProbeAsync(string inputPath, CancellationToken cancellationToken = default);

  Task<VideoProcessResult> ProcessAsync(
    string inputPath,
    string outputDirectory,
    VideoProcessRequest? request = null,
    IProgress<VideoProgress>? progress = null,
    CancellationToken cancellationToken = default);
}
```

- **`EnsureAvailableAsync`** resolve o `ffmpeg` e o `ffprobe`, executa os dois uma vez e confere os codificadores
  `libx264` e `aac`, os filtros `zscale` e `tonemap` e, com o `HdrOutput`, o codificador `libx265`. Com o
  `CheckOnStartup`, roda quando o host sobe; senão, no primeiro uso. Chame numa verificação de saúde, se quiser. Só o
  sucesso fica guardado: um FFmpeg instalado depois de uma falha é encontrado na chamada seguinte. O `libwebp`, do pôster
  em WebP, é conferido pelo `ProcessAsync`, só quando esse pôster é pedido.
- **`ProbeAsync`** confere o caminho, o tamanho, o contêiner pelos bytes e, depois do ffprobe, os codecs, o fluxo de
  vídeo, as dimensões e a duração, e informa a faixa dinâmica (`Sdr`, `Pq` ou `Hlg`). Leva menos de um segundo.
- **`ProcessAsync`** recebe caminhos de arquivos locais (baixe o envio para um arquivo temporário antes) e grava numa
  pasta de saída **vazia ou nova**. Os dois caminhos são conferidos antes de o vídeo ser aberto e de o ffmpeg rodar, e
  uma pasta de saída errada falha na hora; a pasta só é criada depois da análise, e um vídeo recusado não deixa pasta
  nenhuma. Numa falha, num tempo esgotado ou no cancelamento, o ffmpeg é encerrado com os filhos e tudo o que foi gravado
  na pasta é apagado: nunca sobra uma versão pela metade que pareça completa.

### Pedido — `VideoProcessRequest`

| Propriedade      | Padrão                      | O que faz                                                         |
| ---------------- | --------------------------- | ----------------------------------------------------------------- |
| `Resolutions`    | `1080`, `720`, `480`, `360` | Versões pelo lado menor do quadro, de 144 a 4320, até 8           |
| `Hls`            | `true`                      | Grava o HLS: `hls/master.m3u8` e uma pasta por versão             |
| `Mp4`            | `true`                      | Guarda um MP4 por versão, como `720p.mp4`                         |
| `Poster`         | `WebP`                      | `WebP`, `Jpeg` ou `None`                                          |
| `PosterPosition` | 10% da duração              | Momento do quadro do pôster; depois do fim, o último meio segundo |

- **A resolução é o lado menor:** 720 gera 1280×720 de um vídeo 16:9 deitado e 720×1280 do mesmo vídeo em pé. O outro
  lado segue a proporção, arredondado para par (o H.264 4:2:0 exige dimensões pares).
- **Nunca amplia:** uma resolução acima da do original sai; se todas estiverem acima, sai uma versão no tamanho do
  original. Um vídeo de 320×240 com o pedido padrão dá só o `240p`.
- **Rotação:** o celular grava deitado e guarda a rotação; o ffmpeg a aplica na codificação, então as versões saem de pé,
  sem metadado de rotação.
- **Sem metadados:** os metadados globais e os capítulos saem (`-map_metadata -1`), o que tira a localização que os
  celulares gravam no vídeo, como o `Tooark.Media.Image` faz com o GPS das fotos.
- **Uma decodificação por série:** as versões de uma série saem de um processo do ffmpeg, que decodifica o original uma
  vez (a série HDR tem um processo próprio); o HLS é montado em seguida por cópia dos MP4, em segundos. Com
  `Mp4 = false`, os MP4 ficam numa pasta de trabalho (`.tooark-work`, dentro da pasta de saída), apagada depois do
  empacotamento. Se a pasta não puder ser apagada (um arquivo em uso por um antivírus, por exemplo), o resultado é
  entregue mesmo assim e a pasta fica: ignore-a ao publicar a saída.
- **Teto da taxa de bits:** CRF com um teto de cerca de 0,1 bit por pixel por quadro a 30 fps (6,2 Mbit/s em 1080p, 2,8
  em 720p, 1,2 em 480p e 0,7 em 360p), que acompanha os quadros por segundo de 0,5 vez (15 fps ou menos) a 1,5 vez
  (45 fps ou mais). AAC estéreo a 128 kbit/s.
- **Momento do pôster:** sem duração declarada (WebM gravado pelo navegador), o padrão é o início do vídeo, e um
  momento depois do fim real também volta para o início, em vez de um pôster vazio.

### Progresso

O `IProgress<VideoProgress>` recebe a etapa (`Encoding`, `Packaging`, `Poster`, `Completed`) e, durante a codificação, o
percentual da duração e a posição. Sem duração declarada, o percentual fica nulo. Com as duas séries (`HdrOutput` e
`HdrSdrFallback`), cada execução ocupa metade do percentual: a SDR vai de 0 a 50, e a HDR, de 50 a 100. Dentro de uma
execução, o percentual nunca volta. O progresso é informativo: uma exceção lançada pelo `Report` é ignorada e não interrompe o processamento.

---

## 📁 Saída

```text
<saída>/
├── 1080p.mp4                  (Mp4 = true)
├── 720p.mp4
├── poster.webp                (Poster = WebP)
└── hls/                       (Hls = true)
    ├── master.m3u8            playlist principal: uma entrada por versão, com banda, resolução, codecs e VIDEO-RANGE
    ├── 1080p/
    │   ├── index.m3u8         playlist da versão (VOD)
    │   ├── init_0.mp4         segmento de inicialização (CMAF)
    │   ├── segment_00000.m4s
    │   └── segment_00001.m4s
    └── 720p/
        └── ...
```

O segmento de inicialização é numerado pela posição da versão, a partir da maior (`init_0.mp4`, `init_1.mp4`, ...), a
série SDR primeiro e depois a HDR; com uma versão só, ele é `init.mp4`. Com a série HDR, as versões `1080p-hdr.mp4`,
`hls/1080p-hdr/` e assim por diante ficam ao lado das SDR (sozinhas, com o `HdrSdrFallback` desligado).

O `VideoProcessResult.Renditions` lista a série SDR primeiro e depois a HDR; cada versão tem `DynamicRange` (`Sdr`, `Pq`
ou `Hlg`) e `VideoCodec` (`h264` ou `hevc`).

O `VideoProcessResult.Files` lista cada arquivo com o caminho relativo à pasta (com `/`), o tipo do conteúdo e o tamanho,
pronto para enviar a pasta inteira com um prefixo. O `MimeType` traz o mesmo valor do `ContentType`, com o nome usado
pelas variantes do `Tooark.Media.Image`:

| Extensão | Tipo do conteúdo                |
| -------- | ------------------------------- |
| `.m3u8`  | `application/vnd.apple.mpegurl` |
| `.m4s`   | `video/iso.segment`             |
| `.mp4`   | `video/mp4`                     |
| `.webp`  | `image/webp`                    |
| `.jpg`   | `image/jpeg`                    |

As playlists citam os segmentos por caminhos relativos, então a pasta funciona em qualquer prefixo ou domínio.

---

## 🌈 HDR

A maioria dos celulares recentes grava em HDR por padrão: o iPhone em HLG (com Dolby Vision por cima), muitos Android em
HLG ou PQ (HDR10). O `VideoInfo.DynamicRange` diz qual, pela transferência que o vídeo declara.

- **Sempre: tons convertidos para SDR.** O H.264 de 8 bits mostraria o sinal PQ ou HLG como se fosse BT.709, com as
  cores lavadas. O filtro `zscale` leva o vídeo para luz linear com a transferência, as primárias, a matriz e a faixa do
  original, troca as primárias para BT.709, o `tonemap` comprime os realces com a curva Hable, e o vídeo volta para
  BT.709 em 8 bits, marcado como BT.709. Antes, o vídeo é reduzido para a maior versão, e um original 4K não passa pela
  etapa em ponto flutuante em 4K: numa medição numa máquina de 12 threads, 10 segundos de 4K em HLG para quatro versões
  levaram 16 segundos com a conversão e 12 sem ela. O pôster é convertido do mesmo jeito.
- **Com o `HdrOutput`: uma série HDR.** O vídeo em HDR sai também em HEVC Main 10 (`libx265`), com a tag `hvc1` que o
  Safari e os aparelhos da Apple exigem, a transferência PQ ou HLG e as cores BT.2020 do original, o tier principal, e os
  quadros-chave nos mesmos instantes da série SDR, para as duas terem segmentos que começam juntos. Nos testes com o FFmpeg
  9.0.2, os metadados do HDR10 do original (a tela de masterização e o nível de luz do conteúdo) foram junto para a
  série HDR; o Dolby Vision não: sai o HDR de base dele. Na mesma medição, a série HDR levou cerca de duas vezes a SDR; as duas séries no mesmo processo do
  ffmpeg levaram mais que a soma, e por isso cada uma tem a sua execução.
- **A playlist principal diz ao player qual série ele consegue tocar.** O FFmpeg não escreve o `CODECS` do HEVC nem o
  `VIDEO-RANGE`; o pacote acrescenta `VIDEO-RANGE=SDR`, `PQ` ou `HLG` a cada versão e o `CODECS` das versões em HEVC,
  lido do próprio MP4 (`hvc1.2.4.L123.90,mp4a.40.2`). Um player que não decodifica HEVC pula essas versões; os aparelhos
  da Apple com tela HDR escolhem a série HDR.
- **Onde o HDR toca:** no Safari do macOS e do iOS, nos aplicativos Android e iOS com HEVC, e no Chrome e no Edge em
  computadores com decodificação de HEVC por hardware. Um player sem HEVC toca a série SDR, com o `HdrSdrFallback` (o
  padrão).

---

## 🔒 Segurança

O FFmpeg decodifica conteúdo não confiável em código nativo e tem um histórico longo de vulnerabilidades nos demuxers e
nos decodificadores. A documentação dele também descreve recursos que leem outros arquivos ou a rede a partir de um
arquivo de mídia (playlists HLS, listas de concatenação, sequências de imagens, protocolos de rede). O pacote estreita o
que um envio forjado consegue alcançar:

| Medida                                       | Efeito                                                                                                                                                    |
| -------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Contêiner confirmado pelos bytes             | Só MP4, MOV, WebM e MKV chegam ao FFmpeg; uma playlist, uma lista de concatenação, um AVI ou uma imagem chamados `video.mp4` são recusados antes          |
| Demuxer forçado                              | `-f mov` ou `-f matroska` com `-format_whitelist`: o ffmpeg nunca sonda o formato nem abre outro demuxer                                                  |
| Só os decodificadores dos codecs aceitos     | `-codec_whitelist` em toda entrada: nenhum outro decodificador abre o arquivo, nem na análise; um fluxo em outro codec recusa o arquivo (415)             |
| Só o protocolo de arquivo                    | `-protocol_whitelist file` e a entrada como `file:<caminho completo>`: sem rede e sem outro protocolo, nem a partir do arquivo                            |
| Sem shell                                    | `ProcessStartInfo.ArgumentList`, um argumento por item, `UseShellExecute = false`                                                                         |
| Nenhum texto do usuário nos argumentos       | A entrada é um caminho completo conferido; as saídas são nomes fixos relativos à pasta de trabalho do processo, então um `%` na pasta nunca vira marcador |
| Limites antes da codificação                 | Bytes, duração, dimensões de exibição e `-t` com a duração declarada nas saídas                                                                           |
| Tempo esgotado e cancelamento param o ffmpeg | `Process.Kill(entireProcessTree: true)`, e a pasta de saída é limpa                                                                                       |
| Sem entrada padrão nem relatório             | Entrada fechada (`-nostdin`), `FFREPORT` tirado do ambiente                                                                                               |
| Erros sem a saída nativa                     | Exceções do Tooark com chave de recurso; o fim da saída de erro (8 KB, sem caracteres de controle) fica no `InnerException`                               |
| Metadados removidos                          | `-map_metadata -1 -map_chapters -1`: sem localização, aparelho nem capítulos nas versões                                                                  |

O que continua dependendo da aplicação:

- **Mantenha o FFmpeg atualizado.** As correções vêm com as versões do FFmpeg e com os pacotes da distribuição; refaça a
  imagem com frequência.
- **Isole o worker.** Rode com um usuário que não é root, com limites de CPU e de memória (cgroups, limites do
  Kubernetes), sem credenciais de que ele não precisa e, de preferência, sem acesso à rede além do storage. Uma falha num
  decodificador alcança só esse worker.
- **Use caminhos temporários que você cria.** Baixe o envio para um nome de arquivo gerado pela aplicação; nunca use como
  caminho o nome enviado pelo usuário.

---

## 📝 Exemplos de Uso

### Worker que processa um envio

```csharp
public sealed class VideoWorker(IFilaDeTrabalho fila, IStorageService storage, IVideoProcessor videos, IVideoRepositorio repositorio)
  : BackgroundService
{
  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    // O FFmpeg já foi conferido quando o host subiu (CheckOnStartup)
    await foreach (var trabalho in fila.LerTodosAsync(stoppingToken))
    {
      var pasta = Path.Combine(Path.GetTempPath(), $"video-{trabalho.Id:N}");
      var entrada = Path.Combine(pasta, "original");
      var saida = Path.Combine(pasta, "saida");
      Directory.CreateDirectory(pasta);

      try
      {
        await using (var original = await storage.DownloadAsync($"envios/{trabalho.Id}/original", cancellationToken: stoppingToken))
        await using (var arquivo = File.Create(entrada))
        {
          await original.CopyToAsync(arquivo, stoppingToken);
        }

        var progresso = new Progress<VideoProgress>(p => repositorio.InformarProgresso(trabalho.Id, p.Percent));
        var resultado = await videos.ProcessAsync(entrada, saida, progress: progresso, cancellationToken: stoppingToken);

        foreach (var item in resultado.Files)
        {
          await using var conteudo = File.OpenRead(Path.Combine(saida, item.Path));
          await storage.UploadAsync($"videos/{trabalho.Id}/{item.Path}", conteudo, item.ContentType, cancellationToken: stoppingToken);
        }

        await repositorio.MarcarProntoAsync(trabalho.Id, resultado.HlsMasterPlaylist!, resultado.Poster?.Path, resultado.Source.Duration, stoppingToken);
      }
      catch (TooarkException excecao) when ((int)excecao.GetStatusCode() < 500)
      {
        // O problema é o próprio vídeo (formato, limites, danificado): tentar de novo não adianta
        await repositorio.MarcarRecusadoAsync(trabalho.Id, excecao.Message, stoppingToken);
      }
      catch (TooarkException) when (trabalho.Tentativa < 3)
      {
        // Tempo esgotado (504) ou falha da máquina: volta para a fila, um número limitado de vezes
        await fila.ReenfileirarAsync(trabalho with { Tentativa = trabalho.Tentativa + 1 }, TimeSpan.FromMinutes(5), stoppingToken);
      }
      catch (TooarkException excecao)
      {
        // Falhou em todas as tentativas: trate como recusado
        await repositorio.MarcarRecusadoAsync(trabalho.Id, excecao.Message, stoppingToken);
      }
      finally
      {
        Directory.Delete(pasta, recursive: true);
      }
    }
  }
}
```

`IFilaDeTrabalho` e `IVideoRepositorio` são da aplicação; o `IStorageService` vem do
[`Tooark.Storage`](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Storage/README.pt-BR.md), cujo upload direto
deixa o navegador enviar vídeos grandes direto para o bucket.

### Conferindo o envio antes de enfileirar

```csharp
var info = await videos.ProbeAsync(caminho, cancellationToken);

// info.Duration, info.Width, info.Height, info.VideoCodec, info.DynamicRange: recusado aqui quando passa dos limites ou
// está num codec fora das listas
```

---

## 📺 Servindo o HLS

### Players

- O **Safari** (macOS e iOS) reproduz HLS direto: `<video src=".../hls/master.m3u8">`.
- Os **navegadores sem HLS nativo** precisam de um player em JavaScript sobre o Media Source Extensions:
  [hls.js](https://github.com/video-dev/hls.js), [Video.js](https://videojs.com) (que o usa) ou
  [Shaka Player](https://github.com/shaka-project/shaka-player).
- Os **aplicativos Android e iOS** reproduzem HLS direto (ExoPlayer/Media3 e AVPlayer).
- O **MP4** funciona em qualquer lugar com um `<video src>` simples, como alternativa ou para download; o storage precisa
  responder às requisições com `Range`, o que o S3 e o Google Cloud Storage fazem.

```html
<video
  id="player"
  controls
  poster="https://cdn.exemplo.com/videos/123/poster.webp"
></video>
<script src="https://cdn.jsdelivr.net/npm/hls.js@1"></script>
<script>
  const video = document.getElementById("player");
  const origem = "https://cdn.exemplo.com/videos/123/hls/master.m3u8";
  if (video.canPlayType("application/vnd.apple.mpegurl")) {
    video.src = origem;
  } else if (Hls.isSupported()) {
    const hls = new Hls();
    hls.loadSource(origem);
    hls.attachMedia(video);
  }
</script>
```

### CORS

Um player em JavaScript baixa as playlists e os segmentos com `fetch`/XHR, então o bucket ou a CDN precisa responder o
CORS para a origem da página: `GET` e `HEAD`, o cabeçalho `Range` permitido e o `Content-Length`/`Content-Range` expostos.
A reprodução nativa do Safari não precisa de CORS. Envie cada arquivo com o tipo do conteúdo do
`VideoProcessResult.Files`: uma playlist servida como `application/octet-stream` é recusada por alguns players.

### Cache

A saída é VOD: as playlists e os segmentos nunca mudam depois do processamento. Guarde em cache por muito tempo na CDN
(`Cache-Control: public, max-age=31536000, immutable`); para trocar um vídeo, processe num prefixo novo.

### Vídeos privados

Uma URL assinada por arquivo não basta: a playlist principal cita as playlists das versões, e estas os segmentos, por
caminhos **relativos**, que o player resolve sem a assinatura. As saídas de costume:

- **Cookies assinados:** a CDN aceita um cookie assinado pela aplicação que cobre o prefixo inteiro (`videos/123/*`). O
  Amazon CloudFront tem cookies assinados; o Google Cloud CDN também. A página e a CDN precisam do mesmo domínio pai para
  o cookie ser enviado.
- **Reescrita das playlists:** a aplicação serve as playlists, depois de conferir o acesso, trocando cada URI por uma URL
  assinada de vida curta do storage; os segmentos vão direto do bucket. As playlists são arquivos de texto pequenos.
- **Proxy:** a aplicação repassa tudo depois de conferir o acesso. Simples, mas todo o tráfego passa por ela.

---

## ⚖️ Licenças

- **O FFmpeg não é distribuído por este pacote.** Quem o instala (a máquina, a imagem do contêiner) o recebe sob a
  licença dele. O FFmpeg é LGPL 2.1 ou posterior, mas as versões com componentes GPL, como o `libx264`, de que o pacote
  precisa, são **GPL** como um todo; as do Debian, do Ubuntu, do Alpine e do gyan.dev são desse tipo.
- O pacote executa o FFmpeg como um programa separado, pela linha de comando, e não se liga a ele. Distribuir uma imagem
  com o FFmpeg é distribuir o FFmpeg: mantenha a licença dele e a oferta do código-fonte que a GPL pede, o que os pacotes
  da distribuição já cobrem.
- **O H.264, o HEVC e o AAC são cobertos por patentes** licenciadas por consórcios; o HEVC, usado só pela série HDR, tem
  mais de um consórcio. Se uma licença é necessária depende do uso e da jurisdição; confira com o seu jurídico.
- O `libx265`, exigido só com o `HdrOutput`, é GPL como o `libx264`.

Esta seção descreve as licenças; não é aconselhamento jurídico. O Tooark em si é BSD-3-Clause.

---

## 📋 Dependências

- [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) 5.x
- [`Tooark.Utils`](https://www.nuget.org/packages/Tooark.Utils) 5.x (reconhecimento do contêiner pelos bytes)
- [`Microsoft.Extensions.Hosting.Abstractions`](https://www.nuget.org/packages/Microsoft.Extensions.Hosting.Abstractions) (a conferência no startup)
- [`Microsoft.Extensions.Options.ConfigurationExtensions`](https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions)
- FFmpeg (`ffmpeg` e `ffprobe`), instalado pela aplicação, com `libx264`, `aac`, `zscale` e `tonemap`; com o
  `HdrOutput`, `libx265`; para o pôster em WebP, `libwebp`

---

## 🎯 Boas Práticas

- Processe num worker; use o `ProbeAsync` antes de enfileirar, e mantenha o `CheckOnStartup` ligado onde os vídeos são
  processados.
- Dê a cada trabalho a sua própria pasta temporária, e apague-a no fim, com sucesso ou não.
- Envie os arquivos com o tipo do conteúdo do resultado, e guarde em cache por muito tempo na CDN.
- Dimensione o `TimeoutSeconds` e a CPU do worker para o vídeo mais longo aceito, e use o `Threads` quando uma máquina
  roda vários trabalhos. Com o `HdrOutput`, conte também a execução da série HDR.
- Tente de novo, um número limitado de vezes, o trabalho que falha com um 5xx (inclusive o `Media.Video.Timeout`), e
  recuse o arquivo num 4xx.
- Mantenha o FFmpeg atualizado e o worker isolado.

---

## ⚠️ Códigos de Erro e Soluções

| Chave                                           | Exceção (status)                      | Causa e solução                                                                                                                                        |
| ----------------------------------------------- | ------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `File.SizeExceeded;{limite}`                    | `PayloadTooLargeException` (413)      | O vídeo é maior que o `MaxInputBytes`.                                                                                                                 |
| `Media.Video.Empty`                             | `BadRequestException` (400)           | O arquivo está vazio.                                                                                                                                  |
| `Media.Video.FormatNotAllowed;{formato}`        | `UnsupportedMediaTypeException` (415) | O formato real não é um contêiner aceito.                                                                                                              |
| `Media.Video.CodecNotAllowed;{codec}`           | `UnsupportedMediaTypeException` (415) | Um fluxo do arquivo (vídeo, áudio, legenda, capa) está num codec fora das listas; a mensagem traz o codec ou o decodificador.                          |
| `Media.Video.Invalid`                           | `UnprocessableEntityException` (422)  | O ffprobe não conseguiu ler o arquivo; o fim da saída de erro fica no `InnerException`.                                                                |
| `Media.Video.NoVideoStream`                     | `UnprocessableEntityException` (422)  | O arquivo não tem fluxo de vídeo (um áudio, por exemplo).                                                                                              |
| `Media.Video.DimensionsExceeded`                | `UnprocessableEntityException` (422)  | Largura ou altura de exibição acima do `MaxWidth` ou do `MaxHeight`.                                                                                   |
| `Media.Video.DurationExceeded`                  | `UnprocessableEntityException` (422)  | Duração declarada acima do `MaxDurationSeconds`.                                                                                                       |
| `Media.Video.Timeout;{segundos}`                | `GatewayTimeoutException` (504)       | O ffmpeg ou o ffprobe passou do limite e foi encerrado; a saída foi apagada.                                                                           |
| `Media.Video.ProcessingFailed`                  | `InternalServerErrorException` (500)  | O ffmpeg falhou (codificação, HLS ou pôster, disco cheio, por exemplo), ou a playlist principal não pôde ser completada; veja o `InnerException`.      |
| `Media.Video.BinaryNotFound;{binário}`          | `InternalServerErrorException` (500)  | O ffmpeg ou o ffprobe não foi encontrado ou não executa: instale o FFmpeg ou informe os caminhos.                                                      |
| `Media.Video.EncoderNotAvailable;{codificador}` | `InternalServerErrorException` (500)  | O FFmpeg instalado não tem o `libx264`, o `aac`, o `libx265` (com o `HdrOutput`) ou o `libwebp`: instale uma versão completa, ou use o pôster em JPEG. |
| `Media.Video.FilterNotAvailable;{filtro}`       | `InternalServerErrorException` (500)  | O FFmpeg instalado não tem o `zscale` ou o `tonemap`: instale uma versão com o zimg.                                                                   |
| `Media.Video.InputNotFound`                     | `InternalServerErrorException` (500)  | O caminho da entrada não existe.                                                                                                                       |
| `Media.Video.PathInvalid`                       | `InternalServerErrorException` (500)  | Um caminho é relativo, tem caracteres de controle, ou o caminho da saída é um arquivo.                                                                 |
| `Media.Video.OutputDirectoryNotEmpty`           | `InternalServerErrorException` (500)  | A pasta de saída já tem conteúdo: use uma pasta nova ou vazia.                                                                                         |
| `Media.Video.OutputRequired`                    | `BadRequestException` (400)           | O pedido desligou o HLS e o MP4.                                                                                                                       |
| `Media.Video.Resolution*`                       | `BadRequestException` (400)           | Nenhuma resolução, mais de 8, ou uma fora de 144 a 4320.                                                                                               |
| `Media.Video.PosterInvalid`                     | `BadRequestException` (400)           | Formato do pôster não suportado ou momento negativo.                                                                                                   |
| `Options.Media.Video.ValueInvalid`              | `InternalServerErrorException` (500)  | Uma opção está fora da faixa; a mensagem traz a chave e a faixa.                                                                                       |
| `Options.Media.Video.PathInvalid`               | `InternalServerErrorException` (500)  | O `FFmpegPath` ou o `FFprobePath` não é um caminho completo.                                                                                           |
| `Options.Media.Video.ContainerNotSupported`     | `InternalServerErrorException` (500)  | O `AllowedContainers` tem um nome fora de `mp4`, `mov`, `webm` e `mkv`.                                                                                |
| `Options.Media.Video.ContainersRequired`        | `InternalServerErrorException` (500)  | O `AllowedContainers` está vazio.                                                                                                                      |
| `Options.Media.Video.CodecNotSupported`         | `InternalServerErrorException` (500)  | O `AllowedVideoCodecs` ou o `AllowedAudioCodecs` tem um nome fora dos suportados.                                                                      |
| `Options.Media.Video.CodecsRequired`            | `InternalServerErrorException` (500)  | O `AllowedVideoCodecs` ou o `AllowedAudioCodecs` está vazio; a mensagem traz a opção.                                                                  |
| `Options.Media.Video.PresetNotSupported`        | `InternalServerErrorException` (500)  | O `Preset` não é um dos presets do libx264 e do libx265.                                                                                               |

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

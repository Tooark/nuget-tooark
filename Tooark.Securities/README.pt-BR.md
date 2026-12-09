# Tooark.Securities

Biblioteca de segurança para aplicações .NET, fornecendo **criptografia AES** (chave única ou várias chaves com rotação), emissão, validação e **autenticação Bearer** de **JWT** com suporte a múltiplos algoritmos, **hash de senha** (PBKDF2), **tokens seguros**, segundo fator **TOTP** com códigos de recuperação, além da configuração do **Data Protection** do ASP.NET Core.

📖 **Documentação:** [Tooark.Securities no site](https://tooark.com/nuget-tooark/pt-BR/packages/tooark.securities.html) · [Todos os pacotes](https://tooark.com/nuget-tooark/pt-BR/) · [Referência da API](https://tooark.com/nuget-tooark/pt-BR/api/index.html)

🌍 **Idiomas:** [🇺🇸 English](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Securities/README.md) · 🇧🇷 **Português (este arquivo)**

---

## 📑 Conteúdo

- [Conteúdo do Pacote](#-conteúdo-do-pacote)
- [Instalação](#-instalação)
- [Configuração](#️-configuração)
- [JWT - Algoritmos Suportados](#-jwt---algoritmos-suportados)
- [JWT - Autenticação Bearer](#-jwt---autenticação-bearer)
- [Criptografia - Algoritmos Suportados](#-criptografia---algoritmos-suportados)
- [Criptografia - Várias Chaves e Rotação](#-criptografia---várias-chaves-e-rotação)
- [Data Protection - Key Ring](#-data-protection---key-ring)
- [Hash de Senha](#-hash-de-senha)
- [Tokens Seguros, TOTP e Códigos de Recuperação](#-tokens-seguros-totp-e-códigos-de-recuperação)
- [Exemplos de Uso](#-exemplos-de-uso)
- [Gerando Chaves](#-gerando-chaves)
- [Dependências](#-dependências)
- [Boas Práticas](#-boas-práticas)
- [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções)
- [Contribuindo](#-contribuindo)
- [Ajuda & Segurança](#-ajuda--segurança)
- [Apoie](#-apoie)
- [Licença](#-licença)

---

## 📦 Conteúdo do Pacote

### Serviços

| Classe                                                                 | Descrição                                                                                   |
| ---------------------------------------------------------------------- | ------------------------------------------------------------------------------------------- |
| [`JwtTokenService`](#jwt---criação-e-validação-de-token)               | Serviço para criação e validação de tokens JWT                                              |
| [`CryptographyService`](#criptografia---encrypt-e-decrypt)             | Serviço de criptografia/descriptografia AES-256 com chave única                             |
| [`KeyedCryptographyService`](#-criptografia---várias-chaves-e-rotação) | AES-256 com várias chaves identificadas e rotação; atende também ao contrato de chave única |
| [`PasswordHashService`](#-hash-de-senha)                               | Hash de senha com PBKDF2-HMAC-SHA256 no formato PHC                                         |

### Interfaces

| Interface                   | Descrição                                                                    |
| --------------------------- | ---------------------------------------------------------------------------- |
| `IJwtTokenService`          | Contrato para manipulação de tokens JWT                                      |
| `ICryptographyService`      | Contrato para criptografia/descriptografia AES                               |
| `IKeyedCryptographyService` | `ICryptographyService` mais identificação de chave, rotação e recriptografia |
| `IPasswordHashService`      | Contrato para gerar e conferir hashes de senha                               |

| Membro                                           | Descrição                                                                         |
| ------------------------------------------------ | --------------------------------------------------------------------------------- |
| `IJwtTokenService.Create`                        | Cria o token. Síncrono: o handler não expõe criação assíncrona                    |
| `IJwtTokenService.ValidateAsync`                 | Valida o token. Caminho direto ao handler, que é assíncrono                       |
| `IJwtTokenService.Validate`                      | Valida o token. Encapsulamento síncrono de `ValidateAsync`                        |
| `ICryptographyService.Encrypt`                   | Criptografa. Síncrono: AES em memória, sem operação de I/O                        |
| `ICryptographyService.Decrypt`                   | Descriptografa. Síncrono, pelo mesmo motivo                                       |
| `IKeyedCryptographyService.CurrentKeyId`         | Identificador da chave que cifra os valores novos                                 |
| `IKeyedCryptographyService.KeyIds`               | Identificadores de todas as chaves configuradas                                   |
| `IKeyedCryptographyService.Encrypt(text, keyId)` | Cifra com uma chave específica                                                    |
| `IKeyedCryptographyService.KeyIdOf`              | Lê o identificador da chave de um valor; `null` para um valor legado, sem prefixo |
| `IKeyedCryptographyService.IsCurrent`            | Se o valor foi cifrado com a chave corrente                                       |
| `IKeyedCryptographyService.ReEncrypt`            | Decifra com a chave que gravou o valor e cifra com a corrente                     |
| `IPasswordHashService.Hash`                      | Gera o hash de uma senha com salt aleatório                                       |
| `IPasswordHashService.Verify`                    | Confere a senha contra o hash guardado, em tempo constante; nunca lança           |
| `IPasswordHashService.NeedsRehash`               | Se o hash usa parâmetros diferentes das opções atuais                             |

### Classes estáticas

| Classe             | Descrição                                                                                                          |
| ------------------ | ------------------------------------------------------------------------------------------------------------------ |
| `SecureToken`      | Tokens aleatórios (redefinição de senha, confirmação de e-mail, chave de API): `Create`, `Hash` e `Verify`         |
| `Totp`             | Senha de uso único por tempo (RFC 6238): segredo, URI `otpauth://`, `Compute` e `Verify` com proteção contra reuso |
| `RecoveryCodes`    | Códigos de recuperação do segundo fator: `Generate` e `Normalize`, guardados como hashes do `SecureToken`          |
| `TooarkClaimNames` | Nomes das claims que o serviço de token emite e lê (`id`, `login`, `security`, `sub`, `preferred_username`)        |

### DTOs

| Classe         | Descrição                                         |
| -------------- | ------------------------------------------------- |
| `JwtTokenDto`  | Dados para criação de token (id, login, security) |
| `UserTokenDto` | Resultado da validação do token, com as claims    |

### Options

| Classe                | Descrição                                                                                    |
| --------------------- | -------------------------------------------------------------------------------------------- |
| `JwtOptions`          | Configurações do JWT (algoritmo, chaves, issuer(s), audience(s), expiração, nomes de claims) |
| `CryptographyOptions` | Configurações de criptografia (algoritmo, chave em Base64, chaves identificadas)             |
| `PasswordHashOptions` | Configurações do hash de senha (iterações, tamanho do sal, tamanho do hash)                  |
| `KeyRingOptions`      | Key ring do Data Protection (aplicação, armazenamento, certificado, rotação)                 |

### Extensions

| Classe                | Descrição                                                                                       |
| --------------------- | ----------------------------------------------------------------------------------------------- |
| `RoleClaimsExtension` | Extensão que converte `JwtTokenDto` em claims, com os nomes legados, os nomes padrão ou os dois |

---

## 🔧 Instalação

```bash
dotnet add package Tooark.Securities
```

> ⚠️ **Exige o runtime do ASP.NET Core.** O pacote declara o framework compartilhado `Microsoft.AspNetCore.App`,
> que já chegava pelo `Microsoft.AspNetCore.Authentication.JwtBearer`: um worker ou uma aplicação de console que o
> instala precisa do runtime do ASP.NET Core na máquina ou na imagem (`mcr.microsoft.com/dotnet/aspnet`, e não
> `mcr.microsoft.com/dotnet/runtime`), mesmo quando usa só a criptografia, o hash de senha ou a configuração do Data
> Protection.

---

## ⚙️ Configuração

### appsettings.json

Para configurar os serviços de segurança, adicione as seções `Jwt`, `Cryptography`, `PasswordHash` e `DataProtection` no seu arquivo `appsettings.json`. Só as seções dos serviços usados são necessárias, e a `PasswordHash` é opcional mesmo assim (padrões seguros):

Configuração exemplo para token JWT com algoritmos simétricos (utiliza _Secret_ para assinatura e validação):

```json
{
  "Jwt": {
    "Algorithm": "HS256",
    "Secret": "sua-chave-secreta-com-pelo-menos-32-caracteres",
    "Issuer": "sua-aplicacao",
    "Audience": "seus-clientes",
    "ExpirationTime": 60
  }
}
```

Configuração exemplo para token JWT com algoritmos assimétricos (_PrivateKey_ obrigatória para assinatura, _PublicKey_ obrigatória para validação):

```json
{
  "Jwt": {
    "Algorithm": "RS256",
    "PrivateKey": "sua-chave-privada-em-base64",
    "PublicKey": "sua-chave-publica-em-base64",
    "Issuer": "sua-aplicacao",
    "Audience": "seus-clientes",
    "ExpirationTime": 60
  }
}
```

Configuração exemplo para criptografia AES, com a chave AES de 32 bytes em Base64 (gere com
`openssl rand -base64 32`; a chave é usada diretamente, sem derivação):

```json
{
  "Cryptography": {
    "Algorithm": "GCM",
    "SecretBase64": "chave-de-32-bytes-em-base64"
  }
}
```

Ou com várias chaves identificadas, para rotacionar a chave sem recifrar tudo de uma vez (veja
[Criptografia - Várias Chaves e Rotação](#-criptografia---várias-chaves-e-rotação)). O `SecretBase64` fica só
enquanto existirem valores gravados antes da adoção das chaves:

```json
{
  "Cryptography": {
    "Algorithm": "GCM",
    "CurrentKeyId": "k2",
    "Keys": {
      "k1": "chave-antiga-de-32-bytes-em-base64",
      "k2": "chave-nova-de-32-bytes-em-base64"
    },
    "SecretBase64": "chave-legada-de-32-bytes-em-base64"
  }
}
```

Configuração exemplo para o hash de senha (todas as chaves são opcionais — estes são os padrões):

```json
{
  "PasswordHash": {
    "Iterations": 600000,
    "SaltSize": 16,
    "HashSize": 32
  }
}
```

Cada tabela traz o padrão do Tooark e para que serve a opção; logo abaixo, o efeito na prática das opções que
pedem mais explicação.

#### Propriedades de `JwtOptions`

| Propriedade          | Tipo      | Padrão  | Para que serve                                                                  |
| -------------------- | --------- | ------- | ------------------------------------------------------------------------------- |
| `Algorithm`          | string    | `ES256` | Algoritmo de assinatura: HMAC (`HS*`), RSA (`RS*`, `PS*`) ou ECDSA (`ES*`)      |
| `Secret`             | string?   | `null`  | Chave dos algoritmos HMAC, com ao menos 32, 48 ou 64 bytes em UTF-8             |
| `PrivateKey`         | string?   | `null`  | Chave privada PKCS#8 que assina os tokens (RSA e ECDSA)                         |
| `PublicKey`          | string?   | `null`  | Chave pública SPKI que confere a assinatura (RSA e ECDSA)                       |
| `Issuer`             | string?   | `null`  | Emissor gravado no `iss` dos tokens e aceito na validação                       |
| `Issuers`            | string[]? | `null`  | Outros emissores aceitos na validação; não vão para o token                     |
| `Audience`           | string?   | `null`  | Destinatário gravado no `aud` dos tokens e exigido na validação                 |
| `Audiences`          | string[]? | `null`  | Outros destinatários aceitos na validação; não vão para o token                 |
| `ExpirationTime`     | int       | `5`     | Validade dos tokens emitidos, em **minutos**                                    |
| `EmitLegacyClaims`   | bool      | `false` | Emite as claims `id` e `login` (nomes do Tooark na linha 4.x)                   |
| `EmitStandardClaims` | bool      | `true`  | Emite as claims `sub` e `preferred_username` (nomes do JWT e do OpenID Connect) |

- **Quando as chaves são conferidas**: o `AddTooarkJwtToken` confere as chaves e as opções de emissão no início da
  aplicação (`ValidateOnStart`), com as opções finais: a seção, as ações e qualquer `services.Configure<JwtOptions>`
  ou `PostConfigure` da aplicação. Com a configuração estrita ligada ou desligada, o host não sobe com uma chave
  ausente ou inválida (desde a 5.1.0; na 5.0.0, só na criação do `JwtTokenService`, na primeira vez em que ele era
  injetado). Sem host, como numa aplicação de console que monta o `ServiceProvider` por conta própria, a falha chega
  na primeira injeção do serviço. Para receber a falha logo depois de montar o container, chame
  `provider.GetService<IStartupValidator>()?.Validate()`. O `AddTooarkJwtBearer` confere a chave de validação da mesma
  forma, no início da aplicação, com as opções finais (na 5.0.0, no registro, só com a seção). Criar o
  `JwtTokenService` direto confere de novo. As mensagens estão em
  [Códigos de Erro e Soluções](#️-códigos-de-erro-e-soluções).
- **`Algorithm`**: sem diferenciar maiúsculas de minúsculas e sem os espaços das pontas (`" rs256 "` vale `RS256`).
  A validação aceita só o algoritmo e a chave configurados: trocar qualquer um invalida os tokens já emitidos.
  Ausente da configuração, vale `ES256`; um valor fora da lista, ou em branco (vazio ou só com espaços), lança
  `Options.Jwt.AlgorithmNotSupported;{valor}` no registro, com o `AddTooarkJwtToken` ou com o `AddTooarkJwtBearer`.
- **`Secret`**: usado pelos bytes em UTF-8, sem decodificar Base64; um caractere fora do ASCII ocupa mais de um
  byte. A mesma chave assina e confere: quem valida também consegue emitir. Use um texto aleatório, como a saída de
  `openssl rand -base64 64`.
- **`PrivateKey`** e **`PublicKey`**: aceitam o Base64 puro ou o PEM com as linhas `-----BEGIN PRIVATE KEY-----`
  (PKCS#8) e `-----BEGIN PUBLIC KEY-----` (SPKI); as quebras de linha são removidas. Outros formatos PEM (`BEGIN RSA
PRIVATE KEY`, `BEGIN EC PRIVATE KEY`, `BEGIN ENCRYPTED PRIVATE KEY`, `BEGIN RSA PUBLIC KEY`) não são aceitos e
  falham com `Options.Jwt.PrivateKey.InvalidFormat` ou `Options.Jwt.PublicKey.InvalidFormat`: converta com `openssl
pkcs8 -topk8 -nocrypt` (veja [Gerando Chaves](#-gerando-chaves)). RSA pede ao menos 2048 bits; ECDSA, a curva do
  algoritmo: P-256 no `ES256`, P-384 no `ES384` e P-521 no `ES512` (outra curva, inclusive uma maior, falha com
  `InvalidCurve;{curva};{algoritmo};{exigida}`, que informa a curva da chave, o algoritmo e a curva exigida). Só
  com a `PublicKey`, o serviço valida e não emite; só com a `PrivateKey`, emite e não valida. O Tooark não confere
  se as duas formam um par: um par trocado só aparece na validação, como assinatura inválida.
- **`Issuer`/`Issuers`** e **`Audience`/`Audiences`**: informar qualquer um dos dois liga a conferência do campo,
  e o token precisa trazer um valor igual a um dos configurados; um token sem o campo é recusado. Sem nenhum dos
  dois, o campo não é conferido: um token assinado com a chave configurada passa com qualquer emissor ou
  destinatário. Só `Issuer` e `Audience` vão para os tokens emitidos. O parâmetro `audience` do `Create` substitui
  o `Audience` no token; o de `Validate` e `ValidateAsync` substitui `Audience` e `Audiences` naquela chamada. O
  `AddTooarkJwtBearer` usa sempre os valores das opções.
- **`ExpirationTime`**: o `exp` é a emissão mais o valor. A validação não dá tolerância de relógio, no serviço e no
  `AddTooarkJwtBearer`: o token é recusado a partir do instante do `exp`, e uma diferença de relógio entre quem
  emite e quem valida encurta ou alonga a validade na mesma medida. Mudar o valor vale para os tokens emitidos
  depois. Precisa ser maior que zero, porque com zero ou negativo todo token emitido já nasceria expirado: com uma
  chave que assina (`Secret` ou `PrivateKey`), o `AddTooarkJwtToken` (e a criação do `JwtTokenService`) lança
  `Options.Jwt.ExpirationTimeInvalid;{valor}`. O serviço que só valida (só `PublicKey`) e o `AddTooarkJwtBearer`
  não emitem tokens e não conferem o valor.
- **`EmitLegacyClaims`** e **`EmitStandardClaims`**: valem só para a emissão; o `UserTokenDto` lê os dois
  conjuntos, e a validação não confere esses nomes. Veja [Nomes das claims](#nomes-das-claims).

> ⚠️ **Mudou na v5:** os padrões das claims se inverteram — `EmitStandardClaims` agora é `true` e
> `EmitLegacyClaims` é `false`. Um token emitido sem sinalizadores explícitos carrega `sub` e `preferred_username`,
> e não `id` e `login`. Para manter os tokens da 4.x, defina `EmitLegacyClaims = true`. Ao menos um precisa estar
> ligado: com os dois desligados, o `AddTooarkJwtToken` (e a criação do `JwtTokenService`) falha com
> `Options.Jwt.ClaimsNotConfigured`.
>
> ⚠️ **Mudou na v5:** a chave ECDSA precisa estar na curva exata do algoritmo. Na linha 4.x uma curva maior que a do
> algoritmo era aceita (um `ES256` com chave P-384); agora ela falha ao carregar as chaves, com
> `Options.Jwt.PrivateKey.InvalidCurve` ou `Options.Jwt.PublicKey.InvalidCurve`. Use o algoritmo da curva da chave
> (`ES384`, `ES512`) ou gere a chave na curva do algoritmo (veja [Gerando Chaves](#-gerando-chaves)).

Exemplo de um serviço que só valida, com múltiplos emissores e destinatários:

```json
{
  "Jwt": {
    "Algorithm": "ES256",
    "PublicKey": "sua-chave-publica-em-base64",
    "Issuers": ["api-legada", "api-nova"],
    "Audiences": ["app-web", "app-mobile"]
  }
}
```

#### Propriedades de `CryptographyOptions`

| Propriedade    | Tipo                         | Padrão | Para que serve                                                      |
| -------------- | ---------------------------- | ------ | ------------------------------------------------------------------- |
| `Algorithm`    | string                       | `GCM`  | Modo do AES-256: `GCM`, `CBC` ou `CBCUnsafe` (só decifra)           |
| `SecretBase64` | string?                      | `null` | Chave AES de 32 bytes, em Base64, do serviço de chave única         |
| `CurrentKeyId` | string?                      | `null` | Identificador da chave de `Keys` que cifra os valores novos         |
| `Keys`         | `Dictionary<string, string>` | vazio  | Chaves AES de 32 bytes em Base64, por identificador, para a rotação |

- **`Algorithm`**: `GCM` autentica cada valor, e um valor alterado no banco não abre
  (`Cryptography.InvalidCipherText`); `CBC` usa IV aleatório e não detecta alteração; `CBCUnsafe` (IV zerado) só lê
  dados legados, e o `Encrypt` lança `Options.Cryptography.AlgorithmDecryptOnly;CBCUnsafe`. O `Decrypt` usa só o
  modo configurado: trocar o modo torna ilegíveis os valores gravados com o anterior. Com `Keys`, vale para todas
  as chaves, inclusive a legada. Sem diferenciar maiúsculas de minúsculas; ausente ou vazio vale `GCM`. A leitura
  devolve o nome canônico, que pode ser atribuído de volta: `GCM` (também quando nunca foi atribuído), `CBC` ou
  `CBCUnsafe`.
- **`SecretBase64`**: obrigatória sem `Keys`, com exatamente 32 bytes, usados como chave sem derivação. Gere com
  `Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))` ou `openssl rand -base64 32`. É conferida no início
  da aplicação (`ValidateOnStart`), com as opções finais, e por isso pode vir também de um
  `services.Configure<CryptographyOptions>` ou `PostConfigure` da aplicação. O host não sobe sem ela ou com uma
  inválida (desde a 5.1.0; na 5.0.0 ela só era conferida quando o serviço era criado, na primeira vez em que o
  `ICryptographyService` era injetado); sem host, a falha chega na primeira injeção do serviço. Trocar a chave torna
  ilegível o que foi cifrado com a anterior; para trocar sem perder os valores, use `Keys`. Com `Keys`, vira a
  **chave legada**: só abre os valores gravados sem o prefixo `tk1.`, pode ser removida quando não restar nenhum e,
  quando informada, também é conferida no início da aplicação.
- **`Keys`** e **`CurrentKeyId`**: com `Keys` preenchido na seção ou na ação do `AddTooarkCryptography`, onde o modo é
  decidido, o registro passa a ser o do `KeyedCryptographyService`, que atende também quem injeta o
  `ICryptographyService`. Os valores novos saem como `tk1.<id>.<payload>`, com a chave de `CurrentKeyId`, e cada valor
  abre com a chave do próprio prefixo: rotacionar é adicionar a chave nova e apontar o `CurrentKeyId` para ela. O
  `CurrentKeyId` precisa existir em `Keys` com a mesma grafia (maiúsculas e minúsculas contam); cada identificador usa
  só letras, dígitos, hífen e sublinhado (nunca ponto), e cada chave tem exatamente 32 bytes em Base64. Tudo isso é
  conferido no início da aplicação, com as opções finais, e o host não sobe com um erro. Remover uma chave torna
  ilegíveis os valores cifrados com ela (`Cryptography.KeyNotFound;{id}`). `Keys` preenchido só num
  `services.Configure` ou `PostConfigure` à parte deixaria o serviço de chave única, sem rotação: desde a 5.1.0 a
  aplicação não sobe, com `Options.Cryptography.RegistrationOnly;Keys` (na 5.0.0, as chaves eram ignoradas sem aviso).

> ⚠️ **Mudou na v5:** o `Secret` em texto da linha 4.x foi removido. A chave que ele derivava é o SHA-256 do
> texto: informe esse valor em `SecretBase64` e tudo o que foi cifrado na 4.x continua abrindo, sem recifrar
> nada, inclusive os valores legados lidos com `CBCUnsafe`:
> `Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))`. Um `"Secret"` esquecido na seção
> `Cryptography` impede a aplicação de subir com a configuração estrita, que vem ligada
> (`Options.Configuration.UnknownKey;Cryptography;Secret`); com ela desligada, é ignorado. Sem `SecretBase64` nem
> `Keys`, o serviço falha com `Options.Cryptography.SecretNotConfigured`.
>
> ⚠️ **Mudou na v5:** um `Algorithm` desconhecido (erro de digitação, como `GMC`) falha no startup com
> `Options.Cryptography.AlgorithmNotSupported`. Na linha 4.x ele caía em `GCM` em silêncio. Ausente ou vazio
> continua valendo `GCM`.

#### Propriedades de `PasswordHashOptions`

| Propriedade  | Tipo | Padrão   | Para que serve                                                |
| ------------ | ---- | -------- | ------------------------------------------------------------- |
| `Iterations` | int  | `600000` | Repetições do PBKDF2-HMAC-SHA256 em cada hash; mínimo 100.000 |
| `SaltSize`   | int  | `16`     | Tamanho, em bytes, do salt aleatório de cada senha; mínimo 16 |
| `HashSize`   | int  | `32`     | Tamanho, em bytes, do hash guardado; mínimo 32                |

- A seção é opcional e é lida no registro (`AddTooarkPasswordHash` ou `AddTooarkSecurities`), onde uma chave
  desconhecida falha. Os mínimos são conferidos no início da aplicação, com as opções finais: a seção, a ação e um
  `services.Configure<PasswordHashOptions>` ou `PostConfigure` à parte. Abaixo de um deles, a aplicação não sobe, e
  uma configuração fraca nunca é substituída em silêncio; sem host, a falha chega na primeira injeção do
  `IPasswordHashService`.
- **`Iterations`**: o custo de cada hash cresce na mesma proporção para o login e para cada tentativa de quem obteve
  os hashes. Meça o login no hardware de produção antes de aumentar (veja [Ajuste](#ajuste)).
- **Mudar qualquer um dos três** não invalida senha nenhuma: cada hash guarda os parâmetros com que foi gerado, e o
  `Verify` usa esses. As opções valem para os hashes novos, e o [`NeedsRehash`](#-hash-de-senha) devolve `true`
  para os hashes gravados com parâmetros diferentes, para mais ou para menos. A aplicação regrava o hash no login
  seguinte; o Tooark não regrava nada sozinho.
- **`HashSize`** maior deixa o texto guardado mais longo: dimensione a coluna.

Configuração exemplo para o Data Protection (todas as chaves são opcionais — veja
[Data Protection - Key Ring](#-data-protection---key-ring)):

```json
{
  "DataProtection": {
    "ApplicationName": "minha-aplicacao",
    "RequirePersistentKeyStorage": true,
    "KeysPath": "/var/dataprotection/keys",
    "CertificatePath": "/var/dataprotection/certificado.pfx",
    "CertificatePassword": "senha-do-certificado"
  }
}
```

#### Propriedades de `KeyRingOptions`

| Propriedade                     | Tipo                                                 | Padrão  | Para que serve                                                                             |
| ------------------------------- | ---------------------------------------------------- | ------- | ------------------------------------------------------------------------------------------ |
| `ApplicationName`               | string?                                              | `null`  | Nome que decide quais instâncias abrem os payloads umas das outras                         |
| `KeysPath`                      | string?                                              | `null`  | Diretório em que as chaves são gravadas e lidas                                            |
| `KeyLifetimeDays`               | int?                                                 | `null`  | Validade de cada chave criada, em **dias**; mínimo 7                                       |
| `DisableAutomaticKeyGeneration` | bool                                                 | `false` | Só lê as chaves, sem criar novas (outra aplicação gira o key ring)                         |
| `RequirePersistentKeyStorage`   | bool?                                                | `null`  | Com `true`, a aplicação não sobe sem armazenamento de chaves; sem valor, liga em contêiner |
| `CertificatePath`               | string?                                              | `null`  | Certificado RSA `.pfx`, com chave privada, que cifra as chaves gravadas                    |
| `CertificatePassword`           | string?                                              | `null`  | Senha do arquivo de `CertificatePath`                                                      |
| `CertificateThumbprint`         | string?                                              | `null`  | Certificado do repositório `My`, no lugar de `CertificatePath`                             |
| `ReadKeys`                      | `Func<IServiceProvider, Task<IEnumerable<string>>>?` | `null`  | Lê o XML de todas as chaves do armazenamento próprio. Só em código                         |
| `WriteKey`                      | `Func<IServiceProvider, string, string, Task>?`      | `null`  | Grava uma chave nova (nome e XML) no armazenamento próprio. Só em código                   |
| `ConfigureDataProtection`       | `Action<IDataProtectionBuilder>?`                    | `null`  | Callback com o builder nativo, executado por último. Só em código                          |

- Nenhuma opção é obrigatória: o que não é informado, o Tooark não altera. A validação barra no registro, e a
  aplicação não sobe com: vida útil abaixo de 7 dias, `CertificatePath` junto com `CertificateThumbprint`,
  `CertificatePassword` sem `CertificatePath`, certificado ausente, ilegível, sem chave privada ou sem chave RSA,
  thumbprint não encontrado, só um dos callbacks `ReadKeys` e `WriteKey`, e os callbacks junto com `KeysPath`.
- **`ApplicationName`**: instâncias com o mesmo nome e o mesmo armazenamento abrem os payloads umas das outras;
  aplicações com nomes diferentes não, mesmo compartilhando o armazenamento. Informe o mesmo valor em todas as
  instâncias. O nome entra na proteção de cada payload: trocá-lo torna ilegível o que foi protegido antes, com
  usuários deslogados e formulários antiforgery recusados.
- **`KeysPath`**: todas as instâncias que apontam para o mesmo diretório compartilham o key ring; em contêiner, use
  um volume persistente e compartilhado. Sem certificado nem outra proteção em `ConfigureDataProtection`, as chaves
  ficam gravadas sem criptografia. Um armazenamento configurado em `ConfigureDataProtection` roda depois e o
  substitui.
- **`KeyLifetimeDays`**: perto do fim da validade da chave corrente, uma chave nova é criada e passa a proteger os
  payloads novos; as vencidas continuam abrindo o que protegeram. Um valor menor troca a chave com mais frequência
  e acumula mais chaves no armazenamento. Vale para as chaves criadas depois da mudança.
- **`DisableAutomaticKeyGeneration`**: a aplicação passa a depender de outra que crie as chaves. Sem uma chave
  ativa no armazenamento, proteger um payload pode falhar, e com as chaves vencidas os payloads novos podem sair
  protegidos por uma chave expirada.
- **`RequirePersistentKeyStorage`**: confere que existe um armazenamento (`KeysPath`, os callbacks, um
  `PersistKeysTo*` em `ConfigureDataProtection` ou um encadeado ao `services.AddDataProtection()`), não que ele
  sobrevive à instância. Sem valor, liga em contêiner (`DOTNET_RUNNING_IN_CONTAINER` igual a `true` ou `1`, ou
  `KUBERNETES_SERVICE_HOST` presente) e fica desligada fora dele: veja
  [Clusters, contêineres e autoscale](#clusters-contêineres-e-autoscale).
- **`CertificatePath`** e **`CertificateThumbprint`**: cada chave nova é gravada cifrada com o certificado, e quem
  lê o armazenamento sem ele não consegue usar as chaves. Todas as instâncias precisam do mesmo certificado; ao
  trocá-lo, as chaves cifradas com o anterior só abrem enquanto ele continuar disponível para a leitura
  (`UnprotectKeysWithAnyCertificate` em `ConfigureDataProtection`). O thumbprint é procurado no repositório `My` do
  usuário atual e depois no da máquina (em Linux, só no do usuário), e só um certificado válido, dentro da validade
  e com cadeia confiável, é encontrado.

### Program.cs

```csharp
using Tooark.Securities.Injections;

var builder = WebApplication.CreateBuilder(args);

// Adiciona os serviços de segurança
builder.Services.AddTooarkSecurities(builder.Configuration);

var app = builder.Build();
```

Ou, para adicionar apenas o serviço de token JWT:

```csharp
using Tooark.Securities.Injections;

var builder = WebApplication.CreateBuilder(args);

// Adiciona os serviços de segurança
builder.Services.AddTooarkJwtToken(builder.Configuration);

var app = builder.Build();
```

Ou, para adicionar apenas o serviço de criptografia:

```csharp
using Tooark.Securities.Injections;

var builder = WebApplication.CreateBuilder(args);

// Adiciona os serviços de segurança
builder.Services.AddTooarkCryptography(builder.Configuration);

var app = builder.Build();
```

### De onde vêm as chaves

As chaves do JWT e da criptografia podem vir de três lugares, que se somam: a seção, a ação do registro e um
`services.Configure` ou `PostConfigure` à parte. As chaves são conferidas no início da aplicação (`ValidateOnStart`),
com as opções finais, as que os serviços recebem, e o host não sobe com uma chave ausente ou inválida. Sem host, como
numa aplicação de console que monta o `ServiceProvider` por conta própria, a conferência roda na primeira injeção do
serviço.

**1. A seção** (`appsettings.json`, variáveis de ambiente como `Jwt__Secret`, ou um cofre carregado na configuração
pelo `Tooark.Secrets`):

```csharp
builder.Services.AddTooarkSecurities(builder.Configuration);
```

**2. A ação do registro** (desde a 5.1.0), que roda depois da leitura da seção:

```csharp
using Tooark.Securities.Injections;
using Tooark.Securities.Options;

builder.Services.AddTooarkJwtToken(builder.Configuration,
    jwt => jwt.Secret = Environment.GetEnvironmentVariable("JWT_SECRET"));
builder.Services.AddTooarkJwtBearer(builder.Configuration);   // valida com o mesmo segredo
builder.Services.AddTooarkCryptography(builder.Configuration,
    crypto => crypto.SecretBase64 = Environment.GetEnvironmentVariable("AES_KEY"));
```

**3. Um `services.Configure` ou `PostConfigure` à parte**. É o caminho para informar uma chave por código com o
`AddTooarkSecurities` ou o `AddTooarkService`, que não recebem ação:

```csharp
using Tooark.Securities.Injections;
using Tooark.Securities.Options;

builder.Services.AddTooarkSecurities(builder.Configuration);
builder.Services.AddTooarkJwtBearer(builder.Configuration);

// secretStore: o cliente da aplicação para o cofre de segredos
builder.Services.PostConfigure<JwtOptions>(jwt => jwt.Secret = secretStore.Get("jwt-secret"));
builder.Services.PostConfigure<CryptographyOptions>(crypto => crypto.SecretBase64 = secretStore.Get("aes-key"));
```

Um `services.Configure` registrado antes do registro roda antes da leitura da seção: uma chave que também está na
seção fica com o valor da seção. Um `Configure` registrado depois e o `PostConfigure` valem por cima dela.

**A exceção: `Keys`.** As chaves identificadas decidem qual serviço de criptografia é registrado (chave única ou
`KeyedCryptographyService`), e isso é decidido no registro, pela seção e pela ação. Com `Keys` só num `Configure` à
parte, ou numa fonte de configuração adicionada depois do registro, o serviço de chave única ficaria sem a rotação que
a aplicação espera: a aplicação não sobe, com `Options.Cryptography.RegistrationOnly;Keys`. Com `Keys` na seção ou na
ação, um `Configure` à parte ainda pode informar o `CurrentKeyId`:

```csharp
// ✅ Keys na ação (ou na seção)
builder.Services.AddTooarkCryptography(builder.Configuration, crypto =>
{
    crypto.Keys["2026-01"] = secretStore.Get("aes-2026-01");
    crypto.CurrentKeyId = "2026-01";
});

// ❌ Keys só num Configure à parte: a aplicação não sobe
builder.Services.AddTooarkCryptography(builder.Configuration);
builder.Services.PostConfigure<CryptographyOptions>(crypto =>
    crypto.Keys["2026-01"] = secretStore.Get("aes-2026-01"));
```

- **O serviço e o esquema leem as mesmas opções**: o `AddTooarkJwtToken` e o `AddTooarkJwtBearer` usam as
  `JwtOptions` finais, então a ação passada a um deles, ou um `Configure` à parte, chega aos dois, e o esquema aceita
  os tokens que o serviço emite. Na 5.0.0 o esquema lia só a seção.
- **A seção é lida uma vez**: com o `AddTooarkSecurities`, o `AddTooarkJwtToken` e o `AddTooarkJwtBearer` na mesma
  aplicação, as opções registradas leem a seção `Jwt` uma única vez, e as ações de cada chamada rodam depois, na
  ordem das chamadas. Na 5.0.0 cada método lia a seção de novo, e `Issuers` e `Audiences` saíam repetidos (o binder
  acrescenta itens em arrays).
- **A ação deve atribuir, e não acrescentar**: ela roda uma vez por chamada nas mesmas opções registradas, então um
  código que acrescenta itens a `Issuers` ou `Audiences` a partir do valor atual os repete quando a ação é passada a
  dois métodos.
- **A recarga da configuração não chega às opções nem aos serviços**: as `JwtOptions` e as `CryptographyOptions` ficam
  com o valor conferido no início até a aplicação reiniciar. Uma recarga depois do início, como a de um
  `appsettings.json` com `reloadOnChange` ou a de um cofre lido de tempos em tempos, não chega ao `IOptions<T>`, ao
  `IOptionsMonitor<T>`, ao `JwtTokenService`, ao esquema `Bearer` nem ao serviço de criptografia: uma chave
  rotacionada só vale depois do reinício. A recarga não é conferida, e uma chave inválida, ou uma chave desconhecida
  na seção, que chega por ela não derruba a aplicação que está no ar; ela falha no próximo início. Na 5.0.0 o
  `IOptionsMonitor<JwtOptions>` acompanhava a recarga, sem chegar aos serviços.

Ou, para adicionar apenas o Data Protection:

```csharp
using Tooark.Securities.Injections;

var builder = WebApplication.CreateBuilder(args);

// Adiciona o Data Protection com o key ring da seção DataProtection
builder.Services.AddTooarkDataProtection(builder.Configuration);

var app = builder.Build();
```

Ou, para adicionar apenas o serviço de hash de senha (`AddTooarkSecurities` já o registra, com ou sem a seção
`PasswordHash`):

```csharp
using Tooark.Securities.Injections;

var builder = WebApplication.CreateBuilder(args);

// Adiciona o serviço de hash de senha; a configuração e o callback são opcionais
builder.Services.AddTooarkPasswordHash(builder.Configuration, options => options.Iterations = 800_000);

var app = builder.Build();
```

Para autenticar as requisições de uma API com os tokens que o próprio serviço emite, registre o esquema `Bearer`
a partir da mesma seção `Jwt` (veja [JWT - Autenticação Bearer](#-jwt---autenticação-bearer)):

```csharp
using Tooark.Securities.Injections;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddTooarkJwtToken(builder.Configuration);   // emite os tokens
builder.Services.AddTooarkJwtBearer(builder.Configuration);  // valida-os em cada requisição
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
```

> `SecureToken`, `Totp` e `RecoveryCodes` são classes estáticas: nada a registrar.

Os registros não substituem um serviço que a aplicação registrou antes (`IJwtTokenService`, `ICryptographyService`,
`IKeyedCryptographyService`, `IPasswordHashService`), e chamar um método mais de uma vez, como `AddTooarkSecurities`
seguido de `AddTooarkJwtToken`, não repete os serviços. Uma chamada seguinte de `AddTooarkCryptography` que troca
entre a chave única e `Keys` substitui só os serviços que o próprio pacote registrou.

---

## 🔐 JWT - Algoritmos Suportados

### Algoritmos Simétricos (HMAC)

| Algoritmo | Descrição   | Requisitos         |
| --------- | ----------- | ------------------ |
| `HS256`   | HMAC-SHA256 | Secret (≥32 bytes) |
| `HS384`   | HMAC-SHA384 | Secret (≥48 bytes) |
| `HS512`   | HMAC-SHA512 | Secret (≥64 bytes) |

> Os mínimos seguem a RFC 7518 (chave HMAC com ao menos o tamanho da saída do hash) e são validados ao carregar as
> chaves (`Options.Jwt.SecretTooShort`): no início da aplicação, com o `AddTooarkJwtToken` e com o
> `AddTooarkJwtBearer`. O tamanho é medido em **bytes** (UTF-8): caracteres não-ASCII ocupam mais de um byte.

### Algoritmos Assimétricos (RSA)

| Algoritmo | Descrição      | Requisitos                        |
| --------- | -------------- | --------------------------------- |
| `RS256`   | RSA-SHA256     | PrivateKey/PublicKey (≥2048 bits) |
| `RS384`   | RSA-SHA384     | PrivateKey/PublicKey (≥2048 bits) |
| `RS512`   | RSA-SHA512     | PrivateKey/PublicKey (≥2048 bits) |
| `PS256`   | RSA-PSS-SHA256 | PrivateKey/PublicKey (≥2048 bits) |
| `PS384`   | RSA-PSS-SHA384 | PrivateKey/PublicKey (≥2048 bits) |
| `PS512`   | RSA-PSS-SHA512 | PrivateKey/PublicKey (≥2048 bits) |

### Algoritmos Assimétricos (ECDsa)

| Algoritmo | Descrição    | Curva Requerida   |
| --------- | ------------ | ----------------- |
| `ES256`   | ECDSA-SHA256 | P-256 (secp256r1) |
| `ES384`   | ECDSA-SHA384 | P-384 (secp384r1) |
| `ES512`   | ECDSA-SHA512 | P-521 (secp521r1) |

> O algoritmo padrão é `ES256` quando `Algorithm` não é informado. Valores desconhecidos lançam exceção
> (`Options.Jwt.AlgorithmNotSupported`) — em configuração de segurança, um algoritmo inválido nunca é
> substituído silenciosamente por outro. Internamente, criação e validação usam o `JsonWebTokenHandler`
> (handler atual da Microsoft.IdentityModel); o `UserTokenDto` aceita tanto `JsonWebToken` quanto o
> legado `JwtSecurityToken`.

---

## 🪪 JWT - Autenticação Bearer

O `AddTooarkJwtBearer` registra o esquema de autenticação `Bearer` do ASP.NET Core para os tokens que o
`JwtTokenService` emite. Ele lê a mesma seção `Jwt` e monta os `TokenValidationParameters` do handler com as
mesmas regras do `Validate`: mesmo algoritmo e chave (segredo HMAC ou chave pública), emissor(es),
destinatário(s), expiração e assinatura obrigatórias, tolerância de relógio zero. Um token aceito por um é
aceito pelo outro, e ninguém repete chave, emissor e destinatário em um `AddJwtBearer` escrito à mão.

```csharp
builder.Services.AddTooarkJwtToken(builder.Configuration);
builder.Services.AddTooarkJwtBearer(builder.Configuration, bearer =>
{
    // Opcional: as opções nativas, aplicadas por último
    bearer.Challenge = "Bearer realm=\"orders-api\"";
});
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/me", (ClaimsPrincipal user) => new
{
    Id = user.FindFirstValue(TooarkClaimNames.Subject),
    Login = user.FindFirstValue(TooarkClaimNames.PreferredUsername)
}).RequireAuthorization();
```

O que o registro define:

- **Esquema `Bearer`** (`JwtBearerDefaults.AuthenticationScheme`) como esquema padrão de autenticação, a menos
  que a aplicação já tenha definido um — o primeiro esquema registrado vence, como no `Tooark.Securities.OpenId`.
- **`MapInboundClaims = false`**: as claims chegam ao `ClaimsPrincipal` com os nomes gravados no token (`id`,
  `sub`, `login`), e não com os URIs do `ClaimTypes`. Leia-as pelas constantes de `TooarkClaimNames`.
- **Fail fast**: a chave é conferida no início da aplicação (`ValidateOnStart`), com as opções finais do JWT: a seção,
  as ações e um `services.Configure<JwtOptions>` ou `PostConfigure` à parte da aplicação. Sem chave de validação
  (algoritmo assimétrico só com `PrivateKey`) o startup falha com `Options.Jwt.KeyNotConfigured;PublicKey`.
- O callback `configure` recebe as `JwtBearerOptions` nativas e roda por último, então qualquer coisa pode ser
  ajustada, inclusive os padrões Tooark.
- A sobrecarga `AddTooarkJwtBearer(configuration, configureJwt, configureBearer)` (desde a 5.1.0) também ajusta as
  `JwtOptions` depois da leitura da seção. A ação vai para as opções registradas, que o `JwtTokenService` também lê,
  então não precisa ser repetida no `AddTooarkJwtToken`. As duas ações são obrigatórias nessa sobrecarga (passe `null`
  na que não usar), para uma lambda nunca ficar ambígua entre as duas sobrecargas.

A aplicação ainda precisa de `app.UseAuthentication()` e `app.UseAuthorization()`. Um servidor de recursos que só
valida tokens (sem emitir) configura a seção `Jwt` só com a `PublicKey` e chama `AddTooarkJwtBearer` sozinho.

### Nomes das claims

O `JwtTokenService` grava os dados do usuário como claims. Existem dois conjuntos de nomes, escolhidos nas
`JwtOptions`:

| Dado       | Nome legado (`EmitLegacyClaims`) | Nome padrão (`EmitStandardClaims`)  | Padrão              |
| ---------- | -------------------------------- | ----------------------------------- | ------------------- |
| `Id`       | `id`                             | `sub`                               | RFC 7519            |
| `Login`    | `login`                          | `preferred_username`                | OpenID Connect Core |
| `Security` | `security`                       | `security` (sem equivalente padrão) | —                   |

- Desde a **v5**, o padrão emite só os nomes padrão (`EmitStandardClaims = true`,
  `EmitLegacyClaims = false`). A linha 4.x emitia só os nomes legados; um consumidor que ainda lê `id` ou `login`
  precisa de `EmitLegacyClaims = true` até migrar para `sub`/`preferred_username`.
- Com os **dois sinalizadores ligados**, o token carrega os dois conjuntos: o caminho de migração. Os
  consumidores novos leem `sub` enquanto os antigos ainda leem `id`.
- O `UserTokenDto` lê `id` e cai para `sub`, `login` e cai para `preferred_username`, então um token emitido em
  qualquer modo é lido.
- As constantes ficam em `TooarkClaimNames`; o `RoleClaimsExtension.GetClaims` tem sobrecargas que recebem os
  sinalizadores ou as `JwtOptions`. A sobrecarga sem parâmetros da linha 4.x, que fixava os nomes legados, foi
  **removida na v5**: use `GetClaims(options)`.

> ⚠️ **Migrando da 4.x:** um token emitido por um serviço v5 sem sinalizadores explícitos tem `sub` e não tem `id`.
> Ligue `EmitLegacyClaims` enquanto houver leitores antigos (o token passa a carregar os dois conjuntos), leve os
> leitores para `sub`/`preferred_username` (ou para o `UserTokenDto`, que trata os dois) e desligue depois. Os
> tokens emitidos por um serviço 4.x continuam sendo lidos pelo `UserTokenDto` e pelo `AddTooarkJwtBearer`.

### Testando emissão e expiração

O `JwtTokenService` tem um construtor que recebe um `TimeProvider`: `iat`, `nbf` e `exp` saem dele, e a validação
da vida útil também o usa. Um relógio falso testa a expiração sem esperar:

```csharp
var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero));
var service = new JwtTokenService(Options.Create(jwtOptions), clock);

var token = service.Create(new JwtTokenDto(userId, login, securityStamp));

clock.Advance(TimeSpan.FromMinutes(jwtOptions.ExpirationTime + 1));
var result = service.Validate(token); // result.ErrorToken == "Token.Expired"
```

Quando o container registra um `TimeProvider`, a injeção de dependência escolhe esse construtor; sem ele, o
serviço usa o `TimeProvider.System`, com a validação de vida útil do próprio handler.

---

## 🔒 Criptografia - Algoritmos Suportados

| Algoritmo   | Modo        | Descrição                                          |
| ----------- | ----------- | -------------------------------------------------- |
| `GCM`       | AES-256-GCM | **Recomendado** - Criptografia autenticada         |
| `CBC`       | AES-256-CBC | Modo tradicional com IV aleatório                  |
| `CBCUnsafe` | AES-256-CBC | ⚠️ Legado - IV zerado, **somente descriptografia** |

> `CBCUnsafe` existe apenas para ler dados antigos criptografados com IV zero: criptografar neste modo
> lança exceção (`Options.Cryptography.AlgorithmDecryptOnly`). Para novos dados, use `GCM`. Um valor fora desta
> tabela falha no startup (`Options.Cryptography.AlgorithmNotSupported`).

---

## 🔁 Criptografia - Várias Chaves e Rotação

Com uma chave só, rotacioná-la significa decifrar tudo com a chave antiga e cifrar com a nova, à mão e de uma
vez. O `IKeyedCryptographyService` mantém várias chaves identificadas: os valores novos saem com a chave corrente,
os antigos continuam abrindo com a chave que os gravou, e cada registro é recifrado quando for conveniente — na
leitura, em um job em lote, ou nunca.

### Configurando as chaves

```json
{
  "Cryptography": {
    "Algorithm": "GCM",
    "CurrentKeyId": "k2",
    "Keys": {
      "k1": "<Base64 da chave antiga de 32 bytes>",
      "k2": "<Base64 da chave nova de 32 bytes>"
    },
    "SecretBase64": "<Base64 da chave única usada antes, se houver valores gravados com ela>"
  }
}
```

Com `Keys` preenchido, o `AddTooarkCryptography` (e o `AddTooarkSecurities`) registra o `KeyedCryptographyService`
como `ICryptographyService` **e** como `IKeyedCryptographyService`: o código que já injeta `ICryptographyService`
passa a cifrar com a chave corrente e a ler os valores legados sem mudar nada. Sem `Keys`, o `CryptographyService`
de chave única é registrado como sempre. As chaves identificadas são validadas no startup (veja as
[propriedades de `CryptographyOptions`](#propriedades-de-cryptographyoptions)).

### Formato do valor

```text
tk1.k2.AbCd...                       valor identificado: versão do formato . id da chave . payload em Base64
AbCd...                              valor legado, gravado antes da adoção das chaves
```

O ponto não existe no alfabeto Base64, então um valor legado nunca se confunde com um identificado. O payload é
exatamente o que o `CryptographyService` produz com aquela chave e o algoritmo configurado.

### Fluxo de rotação

1. Gere a chave nova (`openssl rand -base64 32`), adicione-a em `Keys` com um identificador novo e aponte o
   `CurrentKeyId` para ela. Mantenha a chave antiga em `Keys`.
2. Faça o deploy. Os valores novos saem com a chave nova; os antigos continuam abrindo.
3. Recifre os valores guardados no seu ritmo — na leitura, como abaixo, ou em um job em lote.
4. Quando nenhum valor usar a chave antiga (`KeyIdOf` devolve o identificador antigo, ou `null` para os
   legados), remova-a de `Keys` — e o `SecretBase64` quando não restar valor legado.

```csharp
public class CustomerRepository(IKeyedCryptographyService crypto, AppDbContext db)
{
    public async Task<string> ReadDocumentAsync(Customer customer)
    {
        var document = crypto.Decrypt(customer.EncryptedDocument);

        // Recifra na leitura: o registro passa para a chave corrente na primeira vez em que é usado
        if (!crypto.IsCurrent(customer.EncryptedDocument))
        {
            customer.EncryptedDocument = crypto.ReEncrypt(customer.EncryptedDocument);
            await db.SaveChangesAsync();
        }

        return document;
    }
}
```

### Limitações

- **Remover uma chave torna ilegíveis os valores dela**: o `Decrypt` falha com `Cryptography.KeyNotFound;{id}`.
  Só remova uma chave depois de recifrar tudo o que foi gravado com ela.
- **Valores legados precisam da chave legada**: sem `SecretBase64`, um valor sem prefixo falha com
  `Cryptography.LegacyKeyNotConfigured`.
- **Um algoritmo para todas as chaves**: `Algorithm` vale para todas, inclusive a legada. Trocar o algoritmo é
  uma recriptografia, não uma rotação.
- O `ReEncrypt` devolve o mesmo texto quando o valor já está na chave corrente.
- O valor cresce pelo prefixo (`tk1.` mais o identificador e um ponto): dimensione a coluna do banco.

---

## 🔏 Data Protection - Key Ring

O Data Protection do ASP.NET Core protege os payloads de vida curta da aplicação — cookie de autenticação,
cookies de correlação e `state` do OpenID Connect, antiforgery, TempData — sem que ninguém o configure. O
padrão, porém, grava as chaves no disco local de cada instância: com mais de uma instância, ou num contêiner
que reinicia sem volume, uma instância não abre o que a outra protegeu (`Correlation failed`,
`Unable to unprotect the message.State`, usuários deslogados). `AddTooarkDataProtection` configura onde o key
ring fica, como as chaves são protegidas e qual aplicação ele isola.

O recurso é opcional e não substitui o `ICryptographyService`:

| Recurso                | Use para                                                  | Chave                                 |
| ---------------------- | --------------------------------------------------------- | ------------------------------------- |
| `ICryptographyService` | Dados gravados por tempo indeterminado (colunas no banco) | Fixa, sob controle da aplicação       |
| Data Protection        | Payloads de vida curta (cookies, tokens de link)          | Gira sozinha (veja `KeyLifetimeDays`) |

> Não use o Data Protection para dados em repouso de longa duração: se o key ring se perder, tudo o que ele
> protegeu fica ilegível.

### Armazenamentos e proteções fora das opções

As opções cobrem o que o Data Protection oferece sem pacote extra: diretório, certificado e
[armazenamento próprio por callbacks](#armazenamento-próprio-com-readkeys-e-writekey). Para Redis, Azure
Blob Storage, banco de dados ou Azure Key Vault, instale o pacote do provedor e use `ConfigureDataProtection`,
que recebe o builder nativo e roda por último:

```csharp
builder.Services.AddTooarkDataProtection(builder.Configuration, options =>
{
    options.ConfigureDataProtection = dataProtection => dataProtection
        .PersistKeysToStackExchangeRedis(redis, "DataProtection-Keys");
});
```

Para o banco da aplicação com Entity Framework Core, o pacote oficial
`Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` faz o mesmo pelo `DbContext`: o contexto implementa
`IDataProtectionKeyContext` (um `DbSet<DataProtectionKey>`) e o builder persiste as chaves nele. O
`Tooark.Securities` não ganha dependência do Entity Framework Core por isso — só a aplicação que escolhe esse
armazenamento instala o pacote:

```csharp
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
}

builder.Services.AddTooarkDataProtection(builder.Configuration, options =>
{
    options.ConfigureDataProtection = dataProtection => dataProtection
        .PersistKeysToDbContext<AppDbContext>();
});
```

Nada fica travado: `services.AddDataProtection()` continua disponível antes ou depois, e o que for registrado
por último vence.

### De onde vêm as opções do key ring

As `KeyRingOptions` vêm de dois lugares, ambos lidos no registro: a seção `DataProtection` e a `Action` do
`AddTooarkDataProtection` (ou só a seção, pelo `AddTooarkSecurities`). Elas montam ali o builder nativo e não passam
pelo sistema de options:

- um `services.Configure<KeyRingOptions>` ou `PostConfigure` à parte, com ou sem nome, impede o host de subir, com
  `Options.DataProtection.ConfigureNotRead;KeyRingOptions`, em vez de ser ignorado. Isso inclui um `Configure` que a
  aplicação fez só para ler o tipo pelo próprio `IOptions<KeyRingOptions>`: leia a seção direto;
- uma fonte de configuração adicionada depois do registro que muda a seção impede também, com
  `Options.DataProtection.RegistrationOnly;{chave}`, como
  `Options.DataProtection.RegistrationOnly;DataProtection:KeysPath`.

Sem host, como numa aplicação de console que monta o `ServiceProvider` por conta própria, isso é conferido no primeiro
uso do Data Protection, que falha em vez de seguir com as opções do registro; para receber a falha logo depois de
montar o container, chame `provider.GetService<IStartupValidator>()?.Validate()`. Para um valor de um cofre, como o
`CertificatePassword`, adicione a fonte de configuração do `Tooark.Secrets` antes do registro, ou leia o valor na
`Action`:

```csharp
using Tooark.Secrets.Aws.Injections;
using Tooark.Securities.Injections;

// Com o SecretsPrefix "arkuest/prod", o segredo arkuest/prod/DataProtection/CertificatePassword
// vira a chave DataProtection:CertificatePassword
builder.Configuration.AddTooarkSecretsAws();

builder.Services.AddTooarkDataProtection(builder.Configuration);
```

O certificado é carregado no registro, com a senha da seção (só de fontes adicionadas antes dele) e da `Action`: uma
senha informada só num `PostConfigure` à parte, ou numa fonte adicionada depois do registro, não chega a ele, e o
registro falha com `Options.DataProtection.CertificateInvalid`, cuja mensagem diz de onde a senha é lida. Para ajustar
o Data Protection depois do registro, use `services.AddDataProtection()` ou o `ConfigureDataProtection`.

### Armazenamento próprio com `ReadKeys` e `WriteKey`

Para guardar as chaves no banco, num storage ou num vault sem instalar pacote de provedor, informe duas funções:
`ReadKeys`, que devolve o XML de todas as chaves, e `WriteKey`, que grava uma chave nova. Elas substituem o
`KeysPath` (informar os dois falha no startup) e satisfazem a trava `RequirePersistentKeyStorage`.

- Cada chamada recebe o provedor de serviços de um escopo próprio: serviços com escopo, como o `DbContext`, são
  resolvidos direto.
- `WriteKey` recebe o nome da chave (`key-{guid}`, único) e o XML. Com certificado configurado, o XML já chega
  cifrado, e o armazenamento nunca vê a chave aberta.
- O ASP.NET Core chama o armazenamento de forma síncrona, e o Tooark aguarda a tarefa. As chamadas são raras: a
  leitura ao carregar o key ring (no startup e depois periodicamente) e depois de criar uma chave; a gravação na
  primeira execução e a cada rotação (veja `KeyLifetimeDays`).
- Uma exceção nos callbacks chega a quem usa o Data Protection. Deixe-a subir: tratar a falha e devolver uma
  lista vazia faz o ASP.NET Core gerar chaves novas (veja a tabela abaixo).
- Os callbacks só existem em código, como o `ConfigureDataProtection`.

#### ✅ Faça: tabela no banco da aplicação

```json
{
  "ConnectionStrings": {
    "Default": "Server=...;Database=minha-api;..."
  },
  "DataProtection": {
    "ApplicationName": "minha-api",
    "RequirePersistentKeyStorage": true,
    "CertificatePath": "/run/secrets/dataprotection.pfx"
  }
}
```

```csharp
using Microsoft.EntityFrameworkCore;
using Tooark.Securities.Injections;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddTooarkDataProtection(builder.Configuration, options =>
{
    // Todas as chaves, inclusive as expiradas: elas ainda abrem o que protegeram
    options.ReadKeys = async services =>
    {
        var db = services.GetRequiredService<AppDbContext>();

        return await db.DataProtectionKeys.Select(key => key.Xml).ToListAsync();
    };

    // Só insere: cada chave tem nome único e nunca é alterada nem apagada
    options.WriteKey = async (services, name, xml) =>
    {
        var db = services.GetRequiredService<AppDbContext>();

        db.DataProtectionKeys.Add(new DataProtectionKeyRecord { Name = name, Xml = xml });
        await db.SaveChangesAsync();
    };
});

var app = builder.Build();

app.Run();
```

A tabela é uma entidade comum do `DbContext` da aplicação, criada por migration antes do primeiro startup:

```csharp
public class DataProtectionKeyRecord
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Xml { get; set; } = string.Empty;
}

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<DataProtectionKeyRecord> DataProtectionKeys => Set<DataProtectionKeyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Nome único: uma segunda gravação com o mesmo nome falha, em vez de sobrescrever a chave
        modelBuilder.Entity<DataProtectionKeyRecord>().HasIndex(key => key.Name).IsUnique();
    }
}
```

O resultado: todas as instâncias leem as mesmas chaves, um pod recriado continua abrindo os tokens antigos, e a
cada rotação a tabela ganha uma linha, com as anteriores preservadas. A senha do certificado vem de fora do
`appsettings.json`, pela variável de ambiente `DataProtection__CertificatePassword`.

#### ❌ Não faça: callbacks que perdem chaves

> ⚠️ **Estes callbacks perdem dados, e a trava não percebe:** para ela, há um armazenamento configurado.

```csharp
// ❌ Lista em memória: cada instância tem a sua, e ela some a cada restart
var keys = new List<string>();

builder.Services.AddTooarkDataProtection(builder.Configuration, options =>
{
    options.ReadKeys = _ => Task.FromResult<IEnumerable<string>>(keys);
    options.WriteKey = (_, _, xml) =>
    {
        keys.Add(xml);
        return Task.CompletedTask;
    };
});
```

```csharp
// ❌ Uma linha só, sobrescrita a cada chave nova: a chave anterior desaparece
options.ReadKeys = async services =>
{
    var db = services.GetRequiredService<AppDbContext>();
    var current = await db.DataProtectionKeys.SingleOrDefaultAsync();

    return current is null ? [] : [current.Xml];
};

options.WriteKey = async (services, name, xml) =>
{
    var db = services.GetRequiredService<AppDbContext>();
    var current = await db.DataProtectionKeys.SingleOrDefaultAsync();

    if (current is null)
    {
        db.DataProtectionKeys.Add(new DataProtectionKeyRecord { Name = name, Xml = xml });
    }
    else
    {
        current.Name = name;
        current.Xml = xml;
    }

    await db.SaveChangesAsync();
};
```

| Erro                                                                | O que acontece                                                                                                                                                                                                                |
| ------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Guardar em memória (lista, `IMemoryCache`, campo estático)          | Cada instância tem as próprias chaves, e elas somem no restart: `The key {…} was not found in the key ring` na outra instância e depois de cada deploy. É o mesmo que não configurar armazenamento                            |
| Sobrescrever a chave em vez de inserir                              | Funciona até a primeira rotação e passa em qualquer teste curto. Na rotação, a chave anterior some: segundos depois, quando o key ring recarrega, tudo o que ela protegeu para de abrir, de sessões e tokens a dados gravados |
| Ler só a chave mais recente, ou filtrar as expiradas                | O mesmo efeito da linha anterior, mesmo com a tabela intacta                                                                                                                                                                  |
| Apagar chaves antigas (rotina de limpeza, TTL, cache com expiração) | O que elas protegeram fica ilegível. Para dados em repouso, a perda é definitiva                                                                                                                                              |
| Tratar a falha de leitura e devolver lista vazia                    | Sem chaves, o ASP.NET Core gera e grava chaves novas, e o que foi protegido antes não abre nessa instância. Deixe a exceção subir                                                                                             |

### Clusters, contêineres e autoscale

Sem armazenamento configurado, o ASP.NET Core grava as chaves no perfil do usuário, que em contêiner fica dentro
da própria instância. A aplicação sobe normalmente e só registra um aviso no log. O problema aparece quando o
pod é recriado ou quando entra uma segunda instância: usuários deslogados, login OpenID Connect falhando e, para
o que foi protegido em repouso, dados ilegíveis.

`RequirePersistentKeyStorage` transforma esse aviso em falha no startup. Com `true`, a aplicação não sobe sem um
armazenamento de chaves (`Options.DataProtection.KeyStorageNotConfigured`): `KeysPath`, os callbacks `ReadKeys`
e `WriteKey`, um `PersistKeysTo*` em `ConfigureDataProtection` ou um encadeado a `services.AddDataProtection()`,
antes ou depois do `AddTooarkDataProtection`. A conferência roda no startup do host e, sem host, no primeiro uso do
Data Protection.

Sem valor informado, o padrão depende de onde a aplicação roda:

| `RequirePersistentKeyStorage` | Fora de contêiner | Em contêiner    |
| ----------------------------- | ----------------- | --------------- |
| não informado                 | Trava desligada   | Trava ligada    |
| `true`                        | Trava ligada      | Trava ligada    |
| `false`                       | Trava desligada   | Trava desligada |

A aplicação é tratada como em contêiner quando um destes sinais existe no ambiente do processo:

- `DOTNET_RUNNING_IN_CONTAINER` com `true` ou `1`, que as imagens oficiais do .NET (`mcr.microsoft.com/dotnet/*`)
  já definem;
- `KUBERNETES_SERVICE_HOST` com qualquer valor, que o Kubernetes injeta em todo pod, inclusive nos de imagens
  próprias que não definem a primeira.

Uma imagem própria fora do Kubernetes, sem nenhum dos dois, não é detectada: defina
`DOTNET_RUNNING_IN_CONTAINER=true` na imagem ou informe `"RequirePersistentKeyStorage": true`.

O valor informado sempre vence o padrão, na seção ou em código, e entre várias chamadas a
`AddTooarkDataProtection` vale o da última que informou um valor. Uma API que não usa cookies (só JWT) nem
protege dados com o Data Protection não depende de chaves persistentes: informe `false` para subir em contêiner
sem armazenamento.

```json
{
  "DataProtection": {
    "ApplicationName": "minha-api",
    "RequirePersistentKeyStorage": false
  }
}
```

A trava só existe para quem registra o Data Protection pelo Tooark: `AddTooarkDataProtection`, ou
`AddTooarkSecurities` com a seção `DataProtection` presente. O `AddTooarkService`, do agregador `Tooark`, chama
o `AddTooarkSecurities` quando a seção `Jwt` ou `Cryptography` existe, e então vale a mesma regra. Uma aplicação
que não passa por nenhum deles, ou que usa só o `services.AddDataProtection()` nativo, não é afetada. O ambiente
é lido uma vez, na chamada do registro.

**Azure App Service:** sem armazenamento configurado, o ASP.NET Core grava as chaves em
`%HOME%/ASP.NET/DataProtection-Keys`, uma pasta de rede que o App Service compartilha entre as instâncias. A
trava não reconhece esse fallback nativo, porque só confere o armazenamento configurado: em um contêiner no App
Service, aponte o `KeysPath` para a pasta persistente (`/home`, com o armazenamento do App Service habilitado)
ou informe `false` para continuar no fallback.

> ⚠️ **Mudou na v5:** na linha 4.x a trava vinha desligada em qualquer ambiente. Uma aplicação que registra o
> Data Protection pelo Tooark em contêiner, sem armazenamento de chaves, deixa de subir ao atualizar: configure o
> armazenamento ou informe `false`.

#### ❌ Não faça: chaves presas à instância

```json
{
  "DataProtection": {
    "ApplicationName": "minha-api"
  }
}
```

```csharp
using Tooark.Securities.Injections;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddTooarkDataProtection(builder.Configuration);

var app = builder.Build();

app.Run();
```

> ⚠️ **Esta configuração perde dados.** Sem `KeysPath` e sem armazenamento externo, cada contêiner gera a própria
> chave em `~/.aspnet/DataProtection-Keys`, dentro dele. Com a trava desligada (`false`, ou um contêiner que
> não é detectado), nada falha no registro nem no startup: o log só avisa
> `Storing keys in a directory '…' that may not be persisted outside of the container. Protected data will be
unavailable when container is destroyed.`

| Quando                                               | O que acontece                                                                                                                                                                                                                                                                                |
| ---------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A requisição cai em outra instância                  | A outra instância não tem a chave: `The key {…} was not found in the key ring`. O cookie de sessão é descartado e o usuário volta para o login, o login OpenID Connect falha com `Correlation failed` ou `Unable to unprotect the message.State`, e formulários com antiforgery são recusados |
| Deploy, restart, pod recriado ou autoscale reduzindo | A chave some com o contêiner, e todas as sessões caem de uma vez                                                                                                                                                                                                                              |
| Um valor protegido foi gravado no banco              | **Perdido para sempre**: nenhuma instância nova tem a chave, e não há como recuperá-la                                                                                                                                                                                                        |

Em contêiner, com a trava no padrão, esta mesma configuração não sobe: o erro aparece no deploy, e não depois,
com os usuários já conectados.

#### ❌ Não faça: `KeysPath` sem volume compartilhado

```json
{
  "DataProtection": {
    "ApplicationName": "minha-api",
    "RequirePersistentKeyStorage": true,
    "KeysPath": "/var/dataprotection/keys"
  }
}
```

> ⚠️ **A trava passa e os dados se perdem do mesmo jeito.** O diretório existe, mas, sem um volume montado, ele
> fica na camada gravável de cada contêiner: o resultado é o do exemplo anterior. O mesmo vale para um volume que
> só um pod monta, como o volume por réplica de um StatefulSet ou um disco `ReadWriteOnce`. A trava confere que o
> armazenamento existe, não que ele sobrevive à instância.

#### ✅ Faça: key ring compartilhado e protegido

```json
{
  "DataProtection": {
    "ApplicationName": "minha-api",
    "RequirePersistentKeyStorage": true,
    "KeysPath": "/var/dataprotection/keys",
    "CertificatePath": "/run/secrets/dataprotection.pfx"
  }
}
```

```csharp
using Tooark.Securities.Injections;

var builder = WebApplication.CreateBuilder(args);

// Key ring compartilhado: mesmo ApplicationName, mesmo diretório e mesmo certificado em todas as instâncias
builder.Services.AddTooarkDataProtection(builder.Configuration);

var app = builder.Build();

app.Run();
```

- `/var/dataprotection/keys` é um volume compartilhado por todas as instâncias: NFS, Azure Files ou EFS, e em
  Kubernetes um `PersistentVolumeClaim` com `ReadWriteMany`.
- `/run/secrets/dataprotection.pfx` é o certificado montado como secret, e a senha vem de fora do
  `appsettings.json`, pela variável de ambiente `DataProtection__CertificatePassword`. Para gerar o certificado,
  veja [Certificado do Data Protection (.pfx)](#certificado-do-data-protection-pfx).
- O resultado: uma instância abre o que outra protegeu, um pod recriado continua abrindo os tokens antigos, e as
  chaves ficam cifradas no volume.

Sem volume compartilhado, troque `KeysPath` pelos callbacks `ReadKeys` e `WriteKey` (veja
[Armazenamento próprio com `ReadKeys` e `WriteKey`](#armazenamento-próprio-com-readkeys-e-writekey)) ou por um
provedor em `ConfigureDataProtection`. A trava aceita todos.

#### Outros riscos

A trava não confere estes pontos. Antes de subir mais de uma instância, verifique também:

- **Redis sem persistência** — sem AOF ou RDB, ou com uma `maxmemory-policy` que descarta chaves
  (`allkeys-lru`), o Redis perde o key ring. Use persistência e `noeviction`.
- **Certificado das chaves** — se o `.pfx` se perder, ou for trocado sem manter o antigo, o key ring fica
  ilegível. Guarde-o com os segredos da aplicação e mantenha o antigo em `UnprotectKeysWithAnyCertificate`
  enquanto houver chaves protegidas por ele.
- **Limpeza do armazenamento** — o Data Protection não apaga chaves expiradas: elas continuam abrindo o que
  protegeram. Deixe o armazenamento fora de rotinas de limpeza e de TTL.
- **`ApplicationName`** — sem ele, o isolamento depende do caminho da aplicação, que pode mudar com a imagem.
  Informe o mesmo valor em todas as instâncias.

### Com `AddTooarkSecurities`

`AddTooarkSecurities` registra o Data Protection quando a seção `DataProtection` existe e tem ao menos uma
chave. Se a aplicação também chamar `AddTooarkDataProtection` — para passar `ConfigureDataProtection`, por
exemplo —, a chamada explícita prevalece em qualquer ordem: `AddTooarkSecurities` não reaplica a seção por
cima dela.

---

## 🧂 Hash de Senha

O `IPasswordHashService` gera hashes de senha com **PBKDF2-HMAC-SHA256**, nativo do .NET
(`Rfc2898DeriveBytes.Pbkdf2`), com salt aleatório por senha e 600.000 iterações por padrão — a recomendação atual
da OWASP. O value object `Password` do `Tooark.ValueObjects` valida e mascara uma senha; este serviço é o que vai
para o banco.

```csharp
public class AccountService(IPasswordHashService passwords, IUserRepository users)
{
    public async Task RegisterAsync(string login, string password)
    {
        var user = new User(login, passwordHash: passwords.Hash(password));
        await users.AddAsync(user);
    }

    public async Task<bool> LoginAsync(string login, string password)
    {
        var user = await users.FindByLoginAsync(login);

        if (user is null || !passwords.Verify(password, user.PasswordHash))
        {
            return false;
        }

        // Os parâmetros mudaram desde que este hash foi gravado: regrava enquanto a senha está à mão
        if (passwords.NeedsRehash(user.PasswordHash))
        {
            user.PasswordHash = passwords.Hash(password);
            await users.UpdateAsync(user);
        }

        return true;
    }
}
```

### Formato do hash

```text
$pbkdf2-sha256$i=600000$<salt em Base64>$<hash em Base64>
```

A string PHC carrega o algoritmo e os parâmetros, então o serviço continua validando hashes gravados com
parâmetros antigos e o `NeedsRehash` aponta quais regravar. Salt e hash usam Base64 sem preenchimento, como o
formato prescreve; o `Verify` aceita também a forma com preenchimento.

- O `Hash` lança `PasswordHash.PasswordNotProvided` para senha nula ou vazia, e `PasswordHash.PasswordInvalid`
  para uma com substituto UTF-16 sem par, que não tem forma em UTF-8; o `Verify` devolve `false` para ela.
- O `Verify` nunca lança: senha nula, hash nulo ou hash em outro formato (outro algoritmo, um texto puro)
  devolve `false`.
- O `NeedsRehash` devolve `true` quando as iterações, o tamanho do salt ou o tamanho do hash diferem das opções
  atuais, e também para um hash que ele não consegue ler.

### Por que PBKDF2 e não Argon2

O .NET não tem Argon2 nativo. Trazê-lo aqui obrigaria todos os consumidores do pacote a receber uma biblioteca
de terceiro, contra a política de dependências da família. O PBKDF2-HMAC-SHA256 com 600.000 iterações é a
configuração recomendada pela OWASP para o algoritmo, e o prefixo PHC deixa espaço para outro algoritmo conviver
na mesma coluna no futuro: um hash PBKDF2 antigo continua validando e é regravado no login seguinte.

### Ajuste

Cada login custa uma derivação; cada tentativa de um atacante que roubou os hashes também. Meça o tempo no
hardware de produção e aumente `Iterations` enquanto o login couber no orçamento (dezenas de milissegundos são
típicos). Baixar de 100.000 é recusado no startup (`Options.PasswordHash.IterationsTooLow;100000`).

---

## 🎫 Tokens Seguros, TOTP e Códigos de Recuperação

Três classes estáticas cobrem os tokens que uma aplicação entrega aos usuários. Nenhuma precisa de registro ou
configuração.

### `SecureToken` — links de redefinição, confirmações e chaves de API

```csharp
// Emissão: o token vai para o usuário (link, e-mail, chave de API), só o hash vai para o banco
var token = SecureToken.Create();                 // 32 bytes aleatórios em Base64Url (43 caracteres)
var hash = SecureToken.Hash(token);               // SHA-256 em Base64Url, determinístico: indexe a coluna
await resets.StoreAsync(userId, hash, expiresAt: DateTime.UtcNow.AddHours(1));

// Resgate: busca o registro pelo hash do que voltou e compara em tempo constante
var record = await resets.FindByHashAsync(SecureToken.Hash(received));

if (record is null || record.ExpiresAt < DateTime.UtcNow || !SecureToken.Verify(received, record.Hash))
{
    return Results.Unauthorized();
}
```

O hash é SHA-256 sem salt nem fator de custo de propósito: o token tem no mínimo 128 bits aleatórios, então a
força bruta é inviável mesmo com um hash rápido, e um hash determinístico permite achar o registro por ele. Hash
lento com salt é para senha, que tem pouca entropia (`IPasswordHashService`). O `Create` aceita de 16 a 1024
bytes; o `Verify` devolve `false` para qualquer coisa ausente ou malformada, nunca lança. O `Hash` lança
`SecureToken.TokenNotProvided` (`BadRequestException`) para um token nulo, vazio ou só com espaços.

> **`SecureToken` ou Data Protection?** O `SecureToken` é um valor opaco: o hash fica no banco, então o token é
> revogável, pode ser de uso único (apague o registro no resgate) e dura o quanto o registro durar. O protetor
> do Data Protection ([token de link](#data-protection---protegendo-um-token-de-link)) carrega o próprio
> conteúdo cifrado e dispensa a tabela, mas só serve para vida curta e não é revogável sem um controle à
> parte. O `GenerateString.Token` do `Tooark.Utils`, que só gerava o texto, foi removido na v5: use o
> `SecureToken.Create`.

### `Totp` — segundo fator com aplicativos autenticadores

RFC 6238 sobre HMAC-SHA1, 6 dígitos e passos de 30 segundos: a configuração que o Google Authenticator, o
Microsoft Authenticator e similares esperam.

```csharp
// Cadastro: gera o segredo, guarda cifrado, exibe o QR code montado a partir da URI
var secret = Totp.GenerateSecret();                                   // Base32, 20 bytes
user.TotpSecret = crypto.Encrypt(secret);                             // ICryptographyService: quem o lê gera códigos válidos
var uri = Totp.BuildUri(secret, issuer: "MinhaApp", account: user.Email); // otpauth://totp/MinhaApp:ana%40empresa.com?secret=...

// Confirma o cadastro com o primeiro código que o aplicativo mostra
if (!Totp.Verify(secret, typedCode, lastUsedStep: -1, out var step))
{
    return Results.BadRequest();
}

user.TotpLastUsedStep = step;                                         // o mesmo código nunca é aceito duas vezes
```

```csharp
// Login: confere contra o segredo guardado e o último passo aceito
var secret = crypto.Decrypt(user.TotpSecret);

if (!Totp.Verify(secret, typedCode, user.TotpLastUsedStep, out var step))
{
    return Results.Unauthorized();
}

user.TotpLastUsedStep = step;
```

- **Tolerância de relógio**: `window` (padrão 1, de 0 a 10) aceita o passo anterior e o seguinte além do atual —
  30 segundos para cada lado. Todos os passos são calculados e comparados em tempo constante, mesmo depois de um acerto.
- **Proteção contra reuso**: passos iguais ou anteriores a `lastUsedStep` são recusados. Grave o `matchedStep` de
  cada código aceito e informe-o na verificação seguinte; informe um valor negativo antes do primeiro.
- Código ausente, com tamanho errado ou com caracteres que não são dígitos devolve `false`; espaços são
  ignorados. Um segredo que não decodifica lança `Totp.InvalidSecret` (`InternalServerErrorException`), porque
  um segredo corrompido trancaria o usuário em silêncio. É erro interno, e não de requisição: o segredo vem do
  banco ou do serviço, nunca do usuário.
- O `BuildUri` lança `Totp.IssuerNotProvided` ou `Totp.AccountNotProvided` (`BadRequestException`) para emissor
  ou conta vazios. Faixas inválidas de `digits`, `periodSeconds`, `window` e tamanhos (`GenerateSecret`: 16 a 64
  bytes) lançam `ArgumentOutOfRangeException`: são erro de quem chama, não dado de entrada, e por isso não têm chave de tradução.
- `Compute(secret, step, digits)` e `GetTimeStep(at, period)` expõem as peças para testes e para exibir um código
  no servidor; o `TimeProvider` do `Verify` deixa um teste controlar o relógio.
- `digits` (6 a 8) e `periodSeconds` (1 a 300) são configuráveis, mas nem todo aplicativo honra valores diferentes
  de 6 e 30.

### `RecoveryCodes` — quando o autenticador se perde

```csharp
// Cadastro: gera, exibe uma vez, guarda só os hashes
var codes = RecoveryCodes.Generate();                                 // 10 códigos como "7KQ2M-8XR4N-PD6WT-3HJ9B"
user.RecoveryCodeHashes = codes
    .Select(code => SecureToken.Hash(RecoveryCodes.Normalize(code)))
    .ToList();

// Resgate: normaliza o que o usuário digitou (caixa, hífens, espaços), acha o hash, apaga-o
var normalized = RecoveryCodes.Normalize(typedCode);
var match = user.RecoveryCodeHashes.FirstOrDefault(hash => SecureToken.Verify(normalized, hash));

if (match is null)
{
    return Results.Unauthorized();
}

user.RecoveryCodeHashes.Remove(match);                                // cada código vale um uso
```

O alfabeto não tem `0`/`O` nem `1`/`I`, então um código impresso é digitado sem ambiguidade. O `Generate` devolve
códigos distintos, 10 de 20 caracteres por padrão (1 a 50 códigos, 8 a 32 caracteres). O código é exibido em
grupos de cinco caracteres separados por hífen: no tamanho padrão, `XXXXX-XXXXX-XXXXX-XXXXX`, com 23 caracteres
contando os hífens. Cada caractere vale 5 bits, então o código padrão tem 100 bits.

O tamanho padrão é 20 desde a v4.11.0. Até a v4.10.0 era 10 (`XXXXX-XXXXX`, 50 bits), pouco para um valor guardado
com o hash rápido do `SecureToken`: com o banco vazado, a força bruta ficava ao alcance de quem tem GPU.

- **Códigos já emitidos**: os de 10 caracteres continuam valendo. A conferência não depende do tamanho, e o que
  vai ao banco é o hash, de tamanho fixo.
- **Manter o tamanho anterior**: informe `RecoveryCodes.Generate(length: 10)`. Os códigos voltam a ter 50 bits.
- **Ao atualizar**: confira a tela que exibe os códigos e qualquer validação de tamanho ou de formato no campo em
  que o usuário digita o código.

---

## 📝 Exemplos de Uso

### JWT - Criação e Validação de Token

#### Configuração com HMAC (Simétrico)

```json
{
  "Jwt": {
    "Algorithm": "HS256",
    "Secret": "minha-chave-secreta-super-segura-32chars",
    "Issuer": "minha-api",
    "Audience": "meus-clientes",
    "ExpirationTime": 60
  }
}
```

#### Configuração com RSA (Assimétrico)

```json
{
  "Jwt": {
    "Algorithm": "RS256",
    "PrivateKey": "MIIEvQIBADANBgkqh...chave-privada-base64...",
    "PublicKey": "MIIBIjANBgkqhkiG9w...chave-publica-base64...",
    "Issuer": "minha-api",
    "Audience": "meus-clientes",
    "ExpirationTime": 60
  }
}
```

#### Criando um Token

```csharp
public class AuthController : ControllerBase
{
    private readonly IJwtTokenService _jwtService;

    public AuthController(IJwtTokenService jwtService)
    {
        _jwtService = jwtService;
    }

    [HttpPost("login")]
    public IActionResult Login(LoginRequest request)
    {
        // Validar credenciais...

        // Criar dados do token
        var tokenData = new JwtTokenDto(
            id: user.Id,
            login: user.Email,
            security: user.SecurityStamp
        );

        // Gerar token
        var token = _jwtService.Create(tokenData);

        return Ok(new { Token = token });
    }

    // Com audience customizada e claims extras
    [HttpPost("login-custom")]
    public IActionResult LoginCustom(LoginRequest request)
    {
        var tokenData = new JwtTokenDto(user.Id, user.Email, user.SecurityStamp);

        var extraClaims = new[]
        {
            new Claim("role", "admin"),
            new Claim("department", "IT")
        };

        var token = _jwtService.Create(tokenData, audience: "app-mobile", extraClaims: extraClaims);

        return Ok(new { Token = token });
    }
}
```

#### Validando um Token

O handler da Microsoft.IdentityModel expõe a validação apenas de forma assíncrona, então `ValidateAsync` é o
caminho direto e `Validate` é o encapsulamento síncrono. Em código que já é assíncrono, prefira `ValidateAsync`:

```csharp
[HttpGet("validate")]
public async Task<IActionResult> ValidateTokenAsync([FromHeader] string authorization)
{
    var token = authorization.Replace("Bearer ", "");

    var result = await _jwtService.ValidateAsync(token);

    if (!string.IsNullOrEmpty(result.ErrorToken))
    {
        return Unauthorized(new { Error = result.ErrorToken });
    }

    return Ok(new { UserId = result.Id, Login = result.Login });
}
```

Em código síncrono, a sobrecarga bloqueante entrega o mesmo resultado:

```csharp
[HttpGet("validate")]
public IActionResult ValidateToken([FromHeader] string authorization)
{
    var token = authorization.Replace("Bearer ", "");

    var result = _jwtService.Validate(token);

    if (!string.IsNullOrEmpty(result.ErrorToken))
    {
        return Unauthorized(new { Error = result.ErrorToken });
    }

    return Ok(new
    {
        UserId = result.Id,
        Login = result.Login,
        // Ou usando helpers
        GuidId = result.GetGuidId,
        IntId = result.GetIntId
    });
}
```

#### Lendo claims extras

As claims extras informadas no `Create` voltam no `UserTokenDto`. A propriedade `Claims` traz todas as
claims do token — as do usuário, as extras e as registradas pelo emissor (`exp`, `iat`, `nbf`, `iss`, `aud`) — e
os métodos abaixo leem uma claim pelo tipo. Como `Id`, `Login` e `Security`, uma claim ausente não lança
exceção:

| Método              | Retorno                                                                       |
| ------------------- | ----------------------------------------------------------------------------- |
| `GetClaim(type)`    | O primeiro valor da claim, ou vazio quando ela não existe                     |
| `GetClaim<T>(type)` | O valor convertido (`Guid`, `int`, `bool`, `decimal`...), ou o padrão do tipo |
| `GetClaims(type)`   | Todos os valores da claim (papéis, permissões), ou uma lista vazia            |
| `HasClaim(type)`    | Se a claim existe no token, mesmo com valor vazio                             |

```csharp
// Criação: as claims extras entram no token
var extraClaims = new[]
{
    new Claim("tenant", tenantId.ToString()),
    new Claim("role", "admin"),
    new Claim("role", "user")
};

var token = _jwtService.Create(tokenData, extraClaims: extraClaims);

// Validação: as mesmas claims saem no UserTokenDto
var result = await _jwtService.ValidateAsync(token);

var tenant = result.GetClaim<Guid>("tenant"); // Guid.Empty quando ausente ou inválida
var roles = result.GetClaims("role");         // ["admin", "user"]
```

> Uma claim repetida na criação vira um array no payload e volta como uma claim por valor: use
> `GetClaims` para ler todos. `GetClaim<T>` converte com a cultura invariante, então números decimais
> usam ponto (`1234.56`).

Para dar nome e tipo às claims próprias da aplicação, concentre os nomes em extensões do `UserTokenDto`
no projeto da aplicação. O restante do código lê propriedades, sem repetir strings:

```csharp
public static class AppClaims
{
    public const string Tenant = "tenant";
    public const string Role = "role";
}

public static class UserTokenDtoExtensions
{
    public static Guid GetTenantId(this UserTokenDto user) => user.GetClaim<Guid>(AppClaims.Tenant);

    public static IReadOnlyList<string> GetRoles(this UserTokenDto user) => user.GetClaims(AppClaims.Role);
}

// Uso
var tenantId = result.GetTenantId();
```

Com C# 14 (.NET 10 SDK), os mesmos atalhos podem ser propriedades de extensão:

```csharp
public static class UserTokenDtoExtensions
{
    extension(UserTokenDto user)
    {
        public Guid TenantId => user.GetClaim<Guid>(AppClaims.Tenant);

        public IReadOnlyList<string> Roles => user.GetClaims(AppClaims.Role);
    }
}

// Uso
var tenantId = result.TenantId;
```

---

### Criptografia - Encrypt e Decrypt

#### Configuração

```json
{
  "Cryptography": {
    "Algorithm": "GCM",
    "SecretBase64": "chave-de-32-bytes-em-base64"
  }
}
```

#### Usando ICryptographyService

```csharp
public class SensitiveDataService
{
    private readonly ICryptographyService _crypto;

    public SensitiveDataService(ICryptographyService crypto)
    {
        _crypto = crypto;
    }

    public string ProtectSensitiveData(string plainText)
    {
        // Retorna texto criptografado em Base64
        return _crypto.Encrypt(plainText);
    }

    public string UnprotectData(string encryptedText)
    {
        // Retorna texto original descriptografado
        return _crypto.Decrypt(encryptedText);
    }
}
```

#### Exemplo Completo

```csharp
// Configurar no Program.cs (registra ICryptographyService como singleton)
builder.Services.AddTooarkCryptography(builder.Configuration);

// Usar no serviço
public class UserService
{
    private readonly ICryptographyService _crypto;

    public UserService(ICryptographyService crypto)
    {
        _crypto = crypto;
    }

    public void SaveUser(User user)
    {
        // Criptografar dados sensíveis antes de salvar
        user.CreditCard = _crypto.Encrypt(user.CreditCard);
        user.SSN = _crypto.Encrypt(user.SSN);

        // Salvar no banco...
    }

    public User GetUser(int id)
    {
        var user = // Buscar do banco...

        // Descriptografar dados sensíveis
        user.CreditCard = _crypto.Decrypt(user.CreditCard);
        user.SSN = _crypto.Decrypt(user.SSN);

        return user;
    }
}
```

---

### Data Protection - Protegendo um Token de Link

Com o Data Protection registrado, qualquer serviço pode criar um protetor próprio. O propósito isola cada uso:
um protetor com outro propósito não abre estes tokens.

```csharp
public class InviteService
{
    private readonly IDataProtector _protector;

    public InviteService(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector("Convites");
    }

    public string CreateToken(Guid inviteId) => _protector.Protect(inviteId.ToString());

    public Guid? ReadToken(string token)
    {
        try
        {
            return Guid.Parse(_protector.Unprotect(token));
        }
        catch (CryptographicException)
        {
            // Token adulterado ou protegido por outro key ring
            return null;
        }
    }
}
```

> Para um token que expira sozinho, use `provider.CreateProtector("Convites").ToTimeLimitedDataProtector()` e
> informe a validade em `Protect` (pacote `Microsoft.AspNetCore.DataProtection.Extensions`, já incluso no
> ASP.NET Core).

---

## 🔑 Gerando Chaves

### Chave para HMAC (HS256/HS384/HS512)

```bash
# Gerar chave aleatória de 32 bytes (256 bits) para HS256
openssl rand -base64 32

# Gerar chave aleatória de 64 bytes (512 bits) para HS512
openssl rand -base64 64
```

### Chaves AES para `SecretBase64` e `Keys`

```bash
# Uma chave aleatória de 32 bytes em Base64, para SecretBase64 ou para cada entrada de Keys
openssl rand -base64 32
```

```csharp
// Ou no .NET
Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
```

### Chaves RSA (RS256/PS256)

```bash
# Gerar chave privada RSA de 2048 bits
openssl genrsa -out private.pem 2048

# Extrair chave pública
openssl rsa -in private.pem -pubout -out public.pem

# Converter para formato PKCS8 (obrigatório: a PrivateKey só aceita PKCS#8)
openssl pkcs8 -topk8 -inform PEM -outform PEM -nocrypt -in private.pem -out private_pkcs8.pem

# Obter chave em Base64 (sem headers)
cat private_pkcs8.pem | grep -v "BEGIN\|END" | tr -d '\n'
cat public.pem | grep -v "BEGIN\|END" | tr -d '\n'
```

### Chaves ECDsa (ES256/ES384/ES512)

```bash
# ES256 (P-256)
openssl ecparam -genkey -name prime256v1 -noout -out ec_private.pem
openssl ec -in ec_private.pem -pubout -out ec_public.pem

# ES384 (P-384)
openssl ecparam -genkey -name secp384r1 -noout -out ec_private.pem

# ES512 (P-521)
openssl ecparam -genkey -name secp521r1 -noout -out ec_private.pem

# Converter para PKCS8
openssl pkcs8 -topk8 -nocrypt -in ec_private.pem -out ec_private_pkcs8.pem
```

### Certificado do Data Protection (.pfx)

```bash
# Certificado autoassinado RSA de 2048 bits, válido por 2 anos
openssl req -x509 -newkey rsa:2048 -sha256 -days 730 -nodes -subj "/CN=dataprotection" \
  -keyout dataprotection.key -out dataprotection.crt

# Empacota o certificado e a chave privada em PKCS#12
openssl pkcs12 -export -inkey dataprotection.key -in dataprotection.crt \
  -out dataprotection.pfx -passout pass:senha-do-certificado
```

> O certificado precisa ser **RSA** (a criptografia XML das chaves não aceita ECDSA). Ao trocá-lo, mantenha o
> antigo disponível com `UnprotectKeysWithAnyCertificate` em `ConfigureDataProtection` até as chaves
> protegidas por ele expirarem.

---

## 📋 Dependências

| Pacote                                                                                                                          | Versão | Descrição                                                                       |
| ------------------------------------------------------------------------------------------------------------------------------- | ------ | ------------------------------------------------------------------------------- |
| [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions)                                                         | 5.x    | Exceções (ex.: `BadRequestException`)                                           |
| [`Microsoft.AspNetCore.Authentication.JwtBearer`](https://www.nuget.org/packages/Microsoft.AspNetCore.Authentication.JwtBearer) | 10.x   | Autenticação JWT para ASP.NET Core; traz a exigência do runtime do ASP.NET Core |

O pacote declara o framework compartilhado `Microsoft.AspNetCore.App`, que fornece o Data Protection e o binder de
configuração: a aplicação que o instala precisa do runtime do ASP.NET Core, inclusive um worker ou uma aplicação de
console. Na 5.0.0 o framework já chegava pelo `Microsoft.AspNetCore.Authentication.JwtBearer`, e o pacote referenciava
também o pacote avulso `Microsoft.AspNetCore.DataProtection`; desde a 5.1.0 o framework é declarado e essa referência
sai, com os mesmos assemblies em execução.

---

## 🎯 Boas Práticas

### JWT

1. **Use algoritmos assimétricos (RS/PS/ES) em produção** - Permite validar tokens sem expor a chave de assinatura
2. **Configure `ExpirationTime` apropriadamente** - Tokens de curta duração são mais seguros
3. **Use `Issuer` e `Audience`** - Previne uso indevido de tokens entre aplicações
4. **Armazene chaves em Secret Manager** - Nunca commite chaves no código fonte
5. **Registre `AddTooarkJwtBearer` em vez de um `AddJwtBearer` à mão** - Mesma chave, emissor e destinatário do emissor, validados no startup
6. **Defina `EmitLegacyClaims` e `EmitStandardClaims` explicitamente** - Sinalizadores explícitos mantêm os tokens estáveis nas trocas de versão; ligue o conjunto legado só enquanto houver leitores de `id`/`login`
7. **Leia as claims por `TooarkClaimNames` ou `UserTokenDto`** - Eles seguem os dois conjuntos de nomes

### Criptografia

1. **Prefira GCM sobre CBC** - GCM fornece autenticação integrada
2. **Nunca use CBCUnsafe para novos dados** - Modo somente-descriptografia para compatibilidade com sistemas legados
3. **Use `SecretBase64` com chave aleatória de 32 bytes** - A chave é usada diretamente, sem derivação
4. **Gere chaves aleatórias** - Use `openssl rand -base64 32` ou `RandomNumberGenerator.GetBytes(32)`
5. **Adote `Keys` antes que a primeira rotação seja urgente** - Valores gravados com chaves identificadas rotacionam sem recriptografia em massa
6. **Nunca remova uma chave com valores ainda cifrados por ela** - Confira com `KeyIdOf` ou recifre na leitura antes

### Hash de senha

1. **Guarde só a string PHC** - Nunca a senha, nunca um hash rápido dela
2. **Chame `NeedsRehash` depois de um `Verify` verdadeiro** - O hash é regravado enquanto a senha está à mão
3. **Aumente `Iterations` com o hardware** - Meça o tempo do login e mantenha-o no orçamento; nunca abaixo do mínimo
4. **Limite as tentativas** - Um hash lento não substitui o limite de taxa no endpoint de login

### Tokens e segundo fator

1. **Guarde hashes, não tokens** - `SecureToken.Hash` para tokens de redefinição, chaves de API e códigos de recuperação
2. **Dê expiração aos tokens** - O hash não expira sozinho; mantenha um `ExpiresAt` ao lado
3. **Cifre o segredo TOTP em repouso** - Quem o lê gera códigos válidos; use o `ICryptographyService`
4. **Persista o `matchedStep`** - Sem ele, um código interceptado dentro da janela é aceito duas vezes
5. **Mostre os códigos de recuperação uma vez** - E invalide cada um no uso
6. **Mantenha o tamanho padrão dos códigos de recuperação** - 20 caracteres (100 bits); com 10 caracteres (50 bits), um código guardado com hash rápido fica ao alcance de força bruta em GPU se o banco vazar

### Data Protection

1. **Defina `ApplicationName`** - O isolamento fica igual em todas as instâncias, independente do caminho de instalação
2. **Compartilhe o key ring entre as instâncias** - Volume persistente em `KeysPath`, os callbacks `ReadKeys` e `WriteKey` ou um armazenamento via `ConfigureDataProtection`
3. **Não desligue `RequirePersistentKeyStorage` em contêiner sem motivo** - Ela vem ligada e impede a aplicação de subir com as chaves presas à instância; informe `false` só em quem não depende de chaves persistentes
4. **Nos callbacks, só insira e leia tudo** - Chave sobrescrita, filtrada ou apagada torna ilegível o que ela protegeu
5. **Proteja as chaves em repouso** - Com `KeysPath` ou callbacks e sem certificado, as chaves ficam gravadas sem criptografia, em qualquer sistema operacional
6. **Não use para dados de longa duração** - Colunas criptografadas no banco ficam com o `ICryptographyService`

---

## ⚠️ Códigos de Erro e Soluções

| Serviço                    | Mensagem                                              | Descrição                                                                        | Solução                                                               | Exception             |
| -------------------------- | ----------------------------------------------------- | -------------------------------------------------------------------------------- | --------------------------------------------------------------------- | --------------------- |
| `AddTooark*`               | `Options.Configuration.UnknownKey;{seção};{chave}`    | Chave desconhecida em uma seção do pacote, com a configuração estrita ligada     | Corrija o nome da chave, ou tire-a da seção                           | `InternalServerError` |
| `CryptographyService`      | `Options.NotConfigured`                               | `Options` não configurado                                                        | Configure `CryptographyOptions`                                       | `InternalServerError` |
| `CryptographyService`      | `Options.Cryptography.SecretNotConfigured`            | Nenhuma chave configurada                                                        | Configure `SecretBase64` (ou `Keys`) em `CryptographyOptions`         | `InternalServerError` |
| `CryptographyService`      | `Options.Cryptography.SecretBase64Invalid`            | `SecretBase64` não é Base64 válido                                               | Forneça um valor Base64 válido em `SecretBase64`                      | `InternalServerError` |
| `CryptographyService`      | `Options.Cryptography.SecretBase64InvalidSize`        | `SecretBase64` não tem 32 bytes                                                  | Use uma chave de exatamente 32 bytes (AES-256)                        | `InternalServerError` |
| `CryptographyService`      | `Options.Cryptography.AlgorithmDecryptOnly;CBCUnsafe` | `CBCUnsafe` usado para criptografar                                              | Use `CBCUnsafe` apenas para descriptografar dados legados             | `InternalServerError` |
| `CryptographyService`      | `Options.Cryptography.AlgorithmNotSupported;{valor}`  | `Algorithm` fora de `GCM`, `CBC` e `CBCUnsafe`                                   | Corrija o valor; ausente ou vazio vale `GCM`                          | `InternalServerError` |
| `CryptographyService`      | `Cryptography.PlainTextNotProvided`                   | `PlainText` não fornecido                                                        | Forneça o texto plano para criptografar                               | `BadRequest`          |
| `CryptographyService`      | `Cryptography.CipherTextNotProvided`                  | `CipherText` não fornecido                                                       | Forneça o texto criptografado para descriptografar                    | `BadRequest`          |
| `CryptographyService`      | `Cryptography.InvalidCipherText`                      | `CipherText` inválido                                                            | Forneça um texto criptografado válido para descriptografar            | `BadRequest`          |
| `KeyedCryptographyService` | `Options.Cryptography.Keys.NotConfigured`             | Serviço identificado sem chaves                                                  | Preencha `Keys` ou use o `SecretBase64` de chave única                | `InternalServerError` |
| `AddTooarkCryptography`    | `Options.Cryptography.RegistrationOnly;Keys`          | `Keys` só num `Configure` à parte, com o serviço de chave única registrado       | Leve `Keys` para a seção ou para a ação do registro                   | `InternalServerError` |
| `KeyedCryptographyService` | `Options.Cryptography.CurrentKeyId.NotConfigured`     | `Keys` sem `CurrentKeyId`                                                        | Aponte `CurrentKeyId` para um dos identificadores de `Keys`           | `InternalServerError` |
| `KeyedCryptographyService` | `Options.Cryptography.CurrentKeyId.NotFound;{id}`     | `CurrentKeyId` fora de `Keys`                                                    | Use um identificador que exista em `Keys`                             | `InternalServerError` |
| `KeyedCryptographyService` | `Options.Cryptography.KeyId.Invalid;{id}`             | Identificador com ponto, espaço ou outro caractere inválido                      | Use só letras, dígitos, hífen e sublinhado                            | `InternalServerError` |
| `KeyedCryptographyService` | `Options.Cryptography.Keys.Invalid;{id}`              | Chave que não tem 32 bytes em Base64                                             | Gere a chave com `openssl rand -base64 32`                            | `InternalServerError` |
| `KeyedCryptographyService` | `Cryptography.KeyNotFound;{id}`                       | Valor cifrado com uma chave que não está configurada                             | Devolva a chave a `Keys`; só remova chaves depois de recifrar         | `BadRequest`          |
| `KeyedCryptographyService` | `Cryptography.LegacyKeyNotConfigured`                 | Valor sem prefixo e sem `SecretBase64`                                           | Mantenha a chave legada até recifrar todos os valores legados         | `BadRequest`          |
| `PasswordHashService`      | `Options.NotConfigured`                               | `Options` não configurado                                                        | Registre com `AddTooarkPasswordHash`                                  | `InternalServerError` |
| `PasswordHashService`      | `Options.PasswordHash.IterationsTooLow;100000`        | `Iterations` abaixo do mínimo                                                    | Use ao menos 100.000 iterações (padrão 600.000)                       | `InternalServerError` |
| `PasswordHashService`      | `Options.PasswordHash.SaltSizeTooSmall;16`            | `SaltSize` abaixo do mínimo                                                      | Use ao menos 16 bytes                                                 | `InternalServerError` |
| `PasswordHashService`      | `Options.PasswordHash.HashSizeTooSmall;32`            | `HashSize` abaixo do mínimo                                                      | Use ao menos 32 bytes                                                 | `InternalServerError` |
| `PasswordHashService`      | `PasswordHash.PasswordNotProvided`                    | Senha nula ou vazia em `Hash`                                                    | Valide a senha antes de gerar o hash                                  | `BadRequest`          |
| `PasswordHashService`      | `PasswordHash.PasswordInvalid`                        | Substituto UTF-16 sem par na senha em `Hash`                                     | Recuse o texto antes de gerar o hash                                  | `BadRequest`          |
| `SecureToken`              | `SecureToken.TokenNotProvided`                        | Token nulo, vazio ou só com espaços em `Hash`                                    | Valide o token antes de gerar o hash                                  | `BadRequest`          |
| `Totp`                     | `Totp.InvalidSecret`                                  | Segredo que não é um Base32 válido                                               | Confira o segredo guardado; refaça o cadastro do segundo fator        | `InternalServerError` |
| `Totp`                     | `Totp.IssuerNotProvided`                              | Emissor nulo ou vazio em `BuildUri`                                              | Informe o nome da aplicação                                           | `BadRequest`          |
| `Totp`                     | `Totp.AccountNotProvided`                             | Conta nula ou vazia em `BuildUri`                                                | Informe a identificação da conta, como o e-mail                       | `BadRequest`          |
| `AddTooarkDataProtection`  | `Options.DataProtection.KeyLifetimeTooShort;7`        | `KeyLifetimeDays` abaixo do mínimo                                               | Use ao menos 7 dias, ou deixe sem valor                               | `InternalServerError` |
| `AddTooarkDataProtection`  | `Options.DataProtection.CertificateAmbiguous`         | `CertificatePath` e `CertificateThumbprint` juntos                               | Informe apenas um dos dois                                            | `InternalServerError` |
| `AddTooarkDataProtection`  | `Options.DataProtection.CertificatePathNotConfigured` | `CertificatePassword` sem `CertificatePath`                                      | Informe `CertificatePath` ou remova a senha                           | `InternalServerError` |
| `AddTooarkDataProtection`  | `Options.DataProtection.CertificateNotFound;{valor}`  | Arquivo ou thumbprint não encontrado                                             | Confira o caminho, ou instale o certificado no repositório `My`       | `InternalServerError` |
| `AddTooarkDataProtection`  | `Options.DataProtection.CertificateInvalid`           | `.pfx` ilegível ou senha incorreta, lida da seção e da `Action`                  | Confira o arquivo e `CertificatePassword` (seção ou `Action`)         | `InternalServerError` |
| `AddTooarkDataProtection`  | `Options.DataProtection.CertificateWithoutPrivateKey` | Certificado sem chave privada                                                    | Exporte o `.pfx` com a chave privada                                  | `InternalServerError` |
| `AddTooarkDataProtection`  | `Options.DataProtection.CertificateNotRsa`            | Certificado sem chave RSA                                                        | Use um certificado RSA                                                | `InternalServerError` |
| `AddTooarkDataProtection`  | `Options.DataProtection.KeyStorageNotConfigured`      | Trava ligada e nenhum armazenamento de chaves                                    | Informe `KeysPath`, os callbacks ou um armazenamento externo          | `InternalServerError` |
| `AddTooarkDataProtection`  | `Options.DataProtection.KeyCallbacksIncomplete`       | Só um dos callbacks `ReadKeys` e `WriteKey`                                      | Informe os dois callbacks                                             | `InternalServerError` |
| `AddTooarkDataProtection`  | `Options.DataProtection.KeyStorageAmbiguous`          | `KeysPath` junto com `ReadKeys` e `WriteKey`                                     | Informe apenas um armazenamento                                       | `InternalServerError` |
| Início do host             | `Options.DataProtection.ConfigureNotRead;{tipo}`      | `Configure` ou `PostConfigure` à parte de `KeyRingOptions`, não lido             | Informe na seção (fonte adicionada antes) ou na `Action`              | `InternalServerError` |
| Início do host             | `Options.DataProtection.RegistrationOnly;{chave}`     | A seção mudou numa fonte de configuração adicionada depois                       | Adicione a fonte antes do registro, ou use a `Action`                 | `InternalServerError` |
| `JwtTokenService`          | `Options.NotConfigured`                               | `Options` não configurado                                                        | Configure `JwtOptions`                                                | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.SecretNotConfigured`                     | `Secret` não configurado                                                         | Configure `Secret` dentro de `JwtOptions` para token simétrico        | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.SecretTooShort;{mínimo}`                 | `Secret` abaixo do mínimo do algoritmo                                           | Use ao menos 32/48/64 bytes para HS256/HS384/HS512                    | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.KeysNotConfigured`                       | `Private` e `Public` não configurado                                             | Configure as chaves dentro de `JwtOptions` para token assimétrico     | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.PrivateKey.InvalidFormat`                | `PrivateKey` fora do Base64 (outro formato PEM)                                  | Use o formato PKCS#8 (`BEGIN PRIVATE KEY`)                            | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.PublicKey.InvalidFormat`                 | `PublicKey` fora do Base64 (outro formato PEM)                                   | Use o formato SPKI (`BEGIN PUBLIC KEY`)                               | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.PrivateKey.InvalidSize`                  | Tamanho da chave `Private` inválido                                              | Use uma chave `Private` de pelo menos 2048 bits                       | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.PublicKey.InvalidSize`                   | Tamanho da chave `Public` inválido                                               | Use uma chave `Public` de pelo menos 2048 bits                        | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.PrivateKey.InvalidCurve`                 | Curva diferente da do algoritmo (P-256 no ES256, P-384 no ES384, P-521 no ES512) | Use uma chave `Private` na curva do algoritmo                         | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.PublicKey.InvalidCurve`                  | Curva diferente da do algoritmo (P-256 no ES256, P-384 no ES384, P-521 no ES512) | Use uma chave `Public` na curva do algoritmo                          | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.InvalidKey`                              | Chave inválida                                                                   | [Utilize chaves válidas](#-gerando-chaves) para o algoritmo escolhido | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.AlgorithmNotSupported;{valor}`           | Algoritmo não suportado ou em branco                                             | [Utilize um algoritmo suportado](#-jwt---algoritmos-suportados)       | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.KeyNotConfigured;PrivateKey`             | Chave `Private` não configurado                                                  | Configure `PrivateKey` dentro de `JwtOptions` para gerar um token     | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.KeyNotConfigured;PublicKey`              | Chave `Public` não configurado                                                   | Configure `PublicKey` dentro de `JwtOptions` para validar um token    | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.ClaimsNotConfigured`                     | `EmitLegacyClaims` e `EmitStandardClaims` desligados                             | Ligue ao menos um dos dois conjuntos de claims                        | `InternalServerError` |
| `JwtTokenService`          | `Options.Jwt.ExpirationTimeInvalid;{valor}`           | `ExpirationTime` zero ou negativo com chave que assina                           | Use uma validade maior que zero minuto                                | `InternalServerError` |
| `AddTooarkJwtBearer`       | `Options.Jwt.KeyNotConfigured;PublicKey`              | Sem chave de validação para o esquema `Bearer`                                   | Configure `Secret` (HMAC) ou `PublicKey` na seção `Jwt`               | `InternalServerError` |
| `JwtTokenService`          | `Token.Expired`                                       | Token expirado                                                                   | Gere um novo token                                                    | N/A                   |
| `JwtTokenService`          | `Token.InvalidSignature`                              | Token com assinatura inválida                                                    | Utilize apenas token com assinatura válida                            | N/A                   |
| `JwtTokenService`          | `Token.Invalid`                                       | Token inválido                                                                   | Utilize apenas token válido                                           | N/A                   |
| `JwtTokenService`          | `InternalServerError`                                 | Erro interno do servidor                                                         | Analise os logs para mais detalhes                                    | N/A                   |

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

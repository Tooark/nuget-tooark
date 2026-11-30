using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;

namespace Tooark.Securities.Options;

/// <summary>
/// Opções do key ring do Data Protection do ASP.NET Core, lidas da seção <c>DataProtection</c>.
/// </summary>
/// <remarks>
/// <para>
/// O Data Protection protege payloads de vida curta — cookie de autenticação, cookies de correlação e o
/// <c>state</c> do OpenID Connect, antiforgery, TempData — com chaves que giram sozinhas. Estas opções dizem
/// onde o key ring fica, como as chaves são protegidas em repouso e qual aplicação ele isola. Nenhuma é
/// obrigatória: o que não for informado não é alterado pelo Tooark.
/// </para>
/// <para>
/// O <c>AddTooarkDataProtection</c> (e o <c>AddTooarkSecurities</c>, quando a seção existe) aplica a seção e, por
/// cima dela, o parâmetro <c>configure</c> (<c>Action&lt;KeyRingOptions&gt;</c>), e confere as opções no registro,
/// com <see cref="Validate"/> e ao carregar o certificado: uma configuração inconsistente impede a aplicação de
/// subir.
/// </para>
/// <para>
/// Para dados que ficam gravados por tempo indeterminado (colunas criptografadas no banco), use
/// <c>ICryptographyService</c>: se o key ring se perder, tudo o que ele protegeu fica ilegível. O nome da classe
/// evita colidir com <see cref="DataProtectionOptions"/>, do próprio ASP.NET Core.
/// </para>
/// </remarks>
public class KeyRingOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração das opções do Data Protection.
  /// </summary>
  public const string Section = "DataProtection";

  #endregion

  #region Constants

  /// <summary>
  /// Menor valor aceito em <see cref="KeyLifetimeDays"/>, em dias.
  /// </summary>
  public const int MinimumKeyLifetimeDays = 7;

  #endregion

  #region Properties

  /// <summary>
  /// Nome da aplicação no Data Protection, que decide quais instâncias abrem os payloads umas das outras. Padrão:
  /// nenhum (o Tooark não define o nome).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Instâncias com o mesmo nome e o mesmo armazenamento de chaves abrem os payloads umas das outras: o cookie
  /// emitido por uma é aceito pela outra. Aplicações com nomes diferentes não abrem os payloads umas das outras,
  /// mesmo compartilhando o armazenamento. Informe o mesmo valor em todas as instâncias da aplicação.
  /// </para>
  /// <para>
  /// O nome entra na proteção de cada payload: trocá-lo torna ilegível o que foi protegido com o nome anterior,
  /// com usuários deslogados e formulários antiforgery recusados até a próxima emissão.
  /// </para>
  /// </remarks>
  public string? ApplicationName { get; set; } = null;

  /// <summary>
  /// Diretório em que as chaves são gravadas e lidas. Padrão: nenhum (o Tooark não define o armazenamento).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Todas as instâncias que apontam para o mesmo diretório compartilham o key ring. Em contêiner, aponte para um
  /// volume persistente e compartilhado entre as instâncias: um diretório dentro do contêiner some com ele, e as
  /// chaves junto. Sem certificado (<see cref="CertificatePath"/> ou <see cref="CertificateThumbprint"/>) nem outra
  /// proteção configurada em <see cref="ConfigureDataProtection"/>, as chaves ficam gravadas sem criptografia.
  /// </para>
  /// <para>
  /// Atende a trava de <see cref="RequirePersistentKeyStorage"/>. Não pode ser informado junto com
  /// <see cref="ReadKeys"/> e <see cref="WriteKey"/> (<c>Options.DataProtection.KeyStorageAmbiguous</c>). Um
  /// armazenamento configurado em <see cref="ConfigureDataProtection"/> roda depois e o substitui.
  /// </para>
  /// </remarks>
  public string? KeysPath { get; set; } = null;

  /// <summary>
  /// Validade, em dias, de cada chave criada. Padrão: nenhum (o Tooark não altera a validade). Mínimo: 7.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Perto do fim da validade da chave corrente, o Data Protection cria uma chave nova, que passa a proteger os
  /// payloads novos; as chaves vencidas continuam abrindo o que protegeram. Um valor menor troca a chave com mais
  /// frequência e acumula mais chaves no armazenamento.
  /// </para>
  /// <para>
  /// Vale para as chaves criadas depois da mudança: cada chave grava a própria data de expiração. Abaixo de 7, o
  /// registro lança <c>Options.DataProtection.KeyLifetimeTooShort;7</c>.
  /// </para>
  /// </remarks>
  public int? KeyLifetimeDays { get; set; } = null;

  /// <summary>
  /// Impede esta aplicação de criar chaves: ela só lê as que outra criou. Padrão: <c>false</c>.
  /// </summary>
  /// <remarks>
  /// Para várias aplicações que compartilham o key ring, com uma só criando e girando as chaves. Com <c>true</c>, a
  /// aplicação depende dessa outra: sem uma chave ativa no armazenamento, proteger um payload pode falhar, e com as
  /// chaves vencidas os payloads novos podem sair protegidos por uma chave expirada.
  /// </remarks>
  public bool DisableAutomaticKeyGeneration { get; set; } = false;

  /// <summary>
  /// Exige um armazenamento de chaves configurado; sem ele, a aplicação não sobe. Padrão: ligada em contêiner e
  /// desligada fora dele.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Sem armazenamento configurado, o Data Protection escolhe sozinho onde guardar as chaves, como o perfil do
  /// usuário, ou as mantém só em memória. Em contêiner, esse local fica dentro da instância, e as chaves morrem com
  /// ela: usuários deslogados e tudo o que foi protegido ilegível.
  /// </para>
  /// <para>
  /// Ligada, a aplicação não sobe sem um armazenamento (<c>Options.DataProtection.KeyStorageNotConfigured</c>, no
  /// startup do host ou, sem host, no primeiro uso do Data Protection). Contam <see cref="KeysPath"/>, os callbacks
  /// <see cref="ReadKeys"/> e <see cref="WriteKey"/>, um <c>PersistKeysTo*</c> em
  /// <see cref="ConfigureDataProtection"/> ou um encadeado ao <c>services.AddDataProtection()</c>. A trava confere
  /// que o armazenamento existe, não que ele sobrevive à instância: <see cref="KeysPath"/> precisa apontar para um
  /// volume persistente e compartilhado, e os callbacks, para um armazenamento fora da instância.
  /// </para>
  /// <para>
  /// Sem valor, a trava liga quando a aplicação roda em contêiner (<c>DOTNET_RUNNING_IN_CONTAINER</c> igual a
  /// <c>true</c> ou <c>1</c>, que as imagens oficiais do .NET definem, ou <c>KUBERNETES_SERVICE_HOST</c> presente) e
  /// fica desligada fora dele. Informe <c>false</c> para mantê-la desligada em contêiner, como em uma API que não
  /// depende de chaves persistentes. Entre várias chamadas, vale a última que informou um valor. Na linha 4.x a
  /// trava era sempre desligada.
  /// </para>
  /// </remarks>
  public bool? RequirePersistentKeyStorage { get; set; } = null;

  /// <summary>
  /// Arquivo PKCS#12 (<c>.pfx</c>) do certificado que cifra as chaves antes de gravá-las. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com ele, cada chave nova é gravada cifrada com a chave pública do certificado e aberta com a privada: quem lê
  /// o armazenamento sem o certificado não consegue usar as chaves. Todas as instâncias que compartilham o key ring
  /// precisam do mesmo certificado. Ao trocá-lo, as chaves cifradas com o anterior só abrem enquanto ele continuar
  /// disponível para a leitura, por exemplo com <c>UnprotectKeysWithAnyCertificate</c> em
  /// <see cref="ConfigureDataProtection"/>.
  /// </para>
  /// <para>
  /// O arquivo é carregado no registro, e a aplicação não sobe quando ele não existe
  /// (<c>Options.DataProtection.CertificateNotFound;{caminho}</c>), não abre com a senha informada
  /// (<c>CertificateInvalid</c>), não tem a chave privada (<c>CertificateWithoutPrivateKey</c>) ou não usa chave
  /// RSA (<c>CertificateNotRsa</c>). Não pode ser informado junto com <see cref="CertificateThumbprint"/>
  /// (<c>CertificateAmbiguous</c>).
  /// </para>
  /// </remarks>
  public string? CertificatePath { get; set; } = null;

  /// <summary>
  /// Senha do arquivo de <see cref="CertificatePath"/>. Padrão: nenhum (arquivo sem senha).
  /// </summary>
  /// <remarks>
  /// Uma senha errada impede a aplicação de subir (<c>Options.DataProtection.CertificateInvalid</c>), e uma senha
  /// sem <see cref="CertificatePath"/> também (<c>Options.DataProtection.CertificatePathNotConfigured</c>). Guarde o
  /// valor num cofre de segredos ou numa variável de ambiente, e não no <c>appsettings.json</c>.
  /// </remarks>
  public string? CertificatePassword { get; set; } = null;

  /// <summary>
  /// Thumbprint de um certificado instalado no repositório do sistema, no lugar de <see cref="CertificatePath"/>.
  /// Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Tem o mesmo efeito de <see cref="CertificatePath"/>, com o certificado procurado no repositório <c>My</c> do
  /// usuário atual e depois no da máquina; em Linux, só o do usuário atual é consultado. Só um certificado válido
  /// (dentro da validade e com cadeia confiável) é encontrado.
  /// </para>
  /// <para>
  /// A busca é feita no registro: sem o certificado, a aplicação não sobe
  /// (<c>Options.DataProtection.CertificateNotFound;{thumbprint}</c>). Não pode ser informado junto com
  /// <see cref="CertificatePath"/>.
  /// </para>
  /// </remarks>
  public string? CertificateThumbprint { get; set; } = null;

  #endregion

  #region Callbacks

  /// <summary>
  /// Callback que lê todas as chaves do armazenamento próprio da aplicação (banco, storage, vault). Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Informado junto com <see cref="WriteKey"/>, no lugar de <see cref="KeysPath"/>, guarda o key ring onde a
  /// aplicação quiser, sem pacote de provedor, e atende a trava de <see cref="RequirePersistentKeyStorage"/>.
  /// Devolve o XML de todas as chaves gravadas, inclusive as expiradas, que continuam abrindo o que protegeram: uma
  /// chave que fica de fora torna ilegível o que ela protegeu, e uma lista vazia faz o Data Protection criar chaves
  /// novas.
  /// </para>
  /// <para>
  /// Recebe o provedor de serviços de um escopo criado para a chamada: serviços com escopo, como o
  /// <c>DbContext</c>, são resolvidos direto. O Data Protection lê o armazenamento de forma síncrona e o Tooark
  /// aguarda a tarefa. As leituras são raras: ao carregar o key ring, no startup e depois periodicamente, e depois
  /// de criar uma chave. Informar só um dos dois callbacks, ou os dois junto com <see cref="KeysPath"/>, impede a
  /// aplicação de subir. Só em código.
  /// </para>
  /// </remarks>
  public Func<IServiceProvider, Task<IEnumerable<string>>>? ReadKeys { get; set; }

  /// <summary>
  /// Callback que grava uma chave nova no armazenamento próprio da aplicação (banco, storage, vault). Padrão:
  /// nenhum.
  /// </summary>
  /// <remarks>
  /// Informado junto com <see cref="ReadKeys"/>. Recebe o provedor de serviços do escopo da chamada, o nome da
  /// chave (<c>key-{guid}</c>, único) e o XML da chave, já cifrado quando há certificado configurado. A gravação
  /// só insere: uma chave nunca é alterada nem apagada, e sobrescrever ou descartar chaves antigas torna ilegível o
  /// que elas protegeram. É chamado a cada chave nova: na primeira execução e a cada troca de chave (veja
  /// <see cref="KeyLifetimeDays"/>). Só em código.
  /// </remarks>
  public Func<IServiceProvider, string, string, Task>? WriteKey { get; set; }

  /// <summary>
  /// Callback para configuração adicional do Data Protection, executado depois das opções acima. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Dá acesso ao builder nativo para o que as opções não cobrem: outros armazenamentos
  /// (<c>PersistKeysToStackExchangeRedis</c>, <c>PersistKeysToAzureBlobStorage</c>,
  /// <c>PersistKeysToDbContext</c>), proteção por Azure Key Vault ou certificados antigos
  /// (<c>UnprotectKeysWithAnyCertificate</c>). Por rodar por último, sobrescreve o que as opções configuraram. Só
  /// em código.
  /// </remarks>
  public Action<IDataProtectionBuilder>? ConfigureDataProtection { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções no startup, para que uma configuração inconsistente falhe antes da primeira chave gravada.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando <see cref="KeyLifetimeDays"/> é menor que <see cref="MinimumKeyLifetimeDays"/>.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="CertificatePath"/> e <see cref="CertificateThumbprint"/> são informados juntos.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="CertificatePassword"/> é informado sem <see cref="CertificatePath"/>.</exception>
  /// <exception cref="InternalServerErrorException">Quando o arquivo de <see cref="CertificatePath"/> não existe.</exception>
  /// <exception cref="InternalServerErrorException">Quando apenas um entre <see cref="ReadKeys"/> e <see cref="WriteKey"/> é informado.</exception>
  /// <exception cref="InternalServerErrorException">Quando <see cref="KeysPath"/> e os callbacks de armazenamento são informados juntos.</exception>
  public void Validate()
  {
    // O ASP.NET Core recusa vidas úteis menores, mas só ao montar as opções, longe do ponto de configuração
    if (KeyLifetimeDays < MinimumKeyLifetimeDays)
    {
      throw new InternalServerErrorException($"Options.DataProtection.KeyLifetimeTooShort;{MinimumKeyLifetimeDays}");
    }

    // Leitura sem gravação perde toda chave nova; gravação sem leitura gera uma chave nova a cada início
    if ((ReadKeys is null) != (WriteKey is null))
    {
      throw new InternalServerErrorException("Options.DataProtection.KeyCallbacksIncomplete");
    }

    // Dois armazenamentos: nunca escolhe um deles silenciosamente
    if (ReadKeys is not null && !string.IsNullOrWhiteSpace(KeysPath))
    {
      throw new InternalServerErrorException("Options.DataProtection.KeyStorageAmbiguous");
    }

    // Duas fontes de certificado: nunca escolhe uma delas silenciosamente
    if (HasCertificatePath && HasCertificateThumbprint)
    {
      throw new InternalServerErrorException("Options.DataProtection.CertificateAmbiguous");
    }

    // Senha sem arquivo indica um caminho que ficou de fora, e as chaves seriam gravadas sem proteção
    if (!HasCertificatePath && !string.IsNullOrEmpty(CertificatePassword))
    {
      throw new InternalServerErrorException("Options.DataProtection.CertificatePathNotConfigured");
    }

    // Arquivo ausente: falha aqui, e não ao gravar a primeira chave
    if (HasCertificatePath && !File.Exists(CertificatePath))
    {
      throw new InternalServerErrorException($"Options.DataProtection.CertificateNotFound;{CertificatePath}");
    }
  }

  #endregion

  #region Configure Builder

  /// <summary>
  /// Aplica as opções ao builder nativo do Data Protection.
  /// </summary>
  /// <remarks>
  /// Apenas o que foi informado é aplicado; o restante o Tooark não altera. O callback
  /// <see cref="ConfigureDataProtection"/> é executado por último, para que o consumidor possa sobrescrever
  /// qualquer ajuste. Chame <see cref="Validate"/> antes.
  /// </remarks>
  /// <param name="builder">Builder do Data Protection.</param>
  /// <exception cref="InternalServerErrorException">Quando o certificado de <see cref="CertificatePath"/> não pode ser carregado.</exception>
  /// <exception cref="InternalServerErrorException">Quando o certificado de <see cref="CertificatePath"/> não tem chave privada.</exception>
  /// <exception cref="InternalServerErrorException">Quando o certificado de <see cref="CertificatePath"/> não usa chave RSA.</exception>
  /// <exception cref="InternalServerErrorException">Quando o certificado de <see cref="CertificateThumbprint"/> não é encontrado.</exception>
  public void ConfigureBuilder(IDataProtectionBuilder builder)
  {
    // Isolamento entre aplicações que compartilham o armazenamento de chaves
    if (!string.IsNullOrWhiteSpace(ApplicationName))
    {
      builder.SetApplicationName(ApplicationName);
    }

    // Armazenamento das chaves: diretório ou callbacks da aplicação
    if (!string.IsNullOrWhiteSpace(KeysPath))
    {
      builder.PersistKeysToFileSystem(new DirectoryInfo(KeysPath));
    }
    else if (ReadKeys is not null && WriteKey is not null)
    {
      PersistKeysToCallbacks(builder, ReadKeys, WriteKey);
    }

    // Proteção das chaves em repouso
    if (HasCertificatePath)
    {
      builder.ProtectKeysWithCertificate(LoadCertificate(CertificatePath, CertificatePassword));
    }
    else if (HasCertificateThumbprint)
    {
      ProtectKeysWithThumbprint(builder, CertificateThumbprint);
    }

    // Rotação das chaves
    if (KeyLifetimeDays is int days)
    {
      builder.SetDefaultKeyLifetime(TimeSpan.FromDays(days));
    }

    if (DisableAutomaticKeyGeneration)
    {
      builder.DisableAutomaticKeyGeneration();
    }

    // O consumidor fala por último
    ConfigureDataProtection?.Invoke(builder);
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Guarda as chaves pelos callbacks de leitura e gravação da aplicação.
  /// </summary>
  /// <remarks>
  /// O repositório precisa do provedor de serviços, que só existe depois do registro: por isso entra por um
  /// <see cref="IConfigureOptions{TOptions}"/>, o mesmo caminho do <c>PersistKeysToDbContext</c>.
  /// </remarks>
  /// <param name="builder">Builder do Data Protection.</param>
  /// <param name="read">Callback de leitura de todas as chaves.</param>
  /// <param name="write">Callback de gravação de uma chave nova.</param>
  private static void PersistKeysToCallbacks(
    IDataProtectionBuilder builder,
    Func<IServiceProvider, Task<IEnumerable<string>>> read,
    Func<IServiceProvider, string, string, Task> write
  )
  {
    builder.Services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(services =>
      new ConfigureOptions<KeyManagementOptions>(options =>
        options.XmlRepository = new CallbackXmlRepository(services, read, write)));
  }

  /// <summary>
  /// Indica se <see cref="CertificatePath"/> foi informado.
  /// </summary>
  [MemberNotNullWhen(true, nameof(CertificatePath))]
  private bool HasCertificatePath => !string.IsNullOrWhiteSpace(CertificatePath);

  /// <summary>
  /// Indica se <see cref="CertificateThumbprint"/> foi informado.
  /// </summary>
  [MemberNotNullWhen(true, nameof(CertificateThumbprint))]
  private bool HasCertificateThumbprint => !string.IsNullOrWhiteSpace(CertificateThumbprint);

  /// <summary>
  /// Carrega o certificado PKCS#12 informado em <see cref="CertificatePath"/>.
  /// </summary>
  /// <param name="path">Caminho do arquivo do certificado.</param>
  /// <param name="password">Senha do certificado.</param>
  /// <returns>Certificado com chave privada.</returns>
  /// <exception cref="InternalServerErrorException">Quando o arquivo não é um PKCS#12 válido ou a senha está errada.</exception>
  /// <exception cref="InternalServerErrorException">Quando o certificado não tem chave privada.</exception>
  /// <exception cref="InternalServerErrorException">Quando o certificado não usa chave RSA.</exception>
  private static X509Certificate2 LoadCertificate(string path, string? password)
  {
    X509Certificate2 certificate;

    try
    {
      certificate = X509CertificateLoader.LoadPkcs12FromFile(path, password);
    }
    catch (CryptographicException)
    {
      // Arquivo corrompido, formato errado ou senha incorreta: a mensagem não distingue os casos
      throw new InternalServerErrorException("Options.DataProtection.CertificateInvalid");
    }

    // Sem a chave privada as chaves seriam gravadas, mas nunca mais abertas
    if (!certificate.HasPrivateKey)
    {
      certificate.Dispose();

      throw new InternalServerErrorException("Options.DataProtection.CertificateWithoutPrivateKey");
    }

    // A criptografia XML das chaves só aceita RSA: outro algoritmo falharia apenas ao gravar a primeira chave
    using (var rsa = certificate.GetRSAPublicKey())
    {
      if (rsa is null)
      {
        certificate.Dispose();

        throw new InternalServerErrorException("Options.DataProtection.CertificateNotRsa");
      }
    }

    return certificate;
  }

  /// <summary>
  /// Protege as chaves com o certificado do repositório do sistema informado em <see cref="CertificateThumbprint"/>.
  /// </summary>
  /// <param name="builder">Builder do Data Protection.</param>
  /// <param name="thumbprint">Thumbprint do certificado.</param>
  /// <exception cref="InternalServerErrorException">Quando o certificado não é encontrado.</exception>
  private static void ProtectKeysWithThumbprint(IDataProtectionBuilder builder, string thumbprint)
  {
    try
    {
      builder.ProtectKeysWithCertificate(thumbprint);
    }
    catch (InvalidOperationException)
    {
      // O ASP.NET Core procura o certificado no registro e lança quando ele não existe
      throw new InternalServerErrorException($"Options.DataProtection.CertificateNotFound;{thumbprint}");
    }
  }

  #endregion
}

/// <summary>
/// Repositório de chaves que delega a leitura e a gravação aos callbacks da aplicação.
/// </summary>
/// <param name="services">Provedor de serviços raiz, usado para criar um escopo por chamada.</param>
/// <param name="read">Callback de leitura de todas as chaves.</param>
/// <param name="write">Callback de gravação de uma chave nova.</param>
internal sealed class CallbackXmlRepository(
  IServiceProvider services,
  Func<IServiceProvider, Task<IEnumerable<string>>> read,
  Func<IServiceProvider, string, string, Task> write
) : IXmlRepository
{
  /// <summary>
  /// Lê todas as chaves pelo callback de leitura.
  /// </summary>
  /// <returns>Elementos XML das chaves gravadas.</returns>
  public IReadOnlyCollection<XElement> GetAllElements()
  {
    var keys = Run(read);

    return [.. keys.Select(key => XElement.Parse(key))];
  }

  /// <summary>
  /// Grava uma chave nova pelo callback de gravação.
  /// </summary>
  /// <param name="element">Elemento XML da chave, já cifrado quando há certificado configurado.</param>
  /// <param name="friendlyName">Nome único da chave (<c>key-{guid}</c>).</param>
  public void StoreElement(XElement element, string friendlyName)
  {
    var xml = element.ToString(SaveOptions.DisableFormatting);

    Run(async provider =>
    {
      await write(provider, friendlyName, xml).ConfigureAwait(false);

      return true;
    });
  }

  /// <summary>
  /// Executa um callback num escopo próprio e aguarda o resultado.
  /// </summary>
  /// <remarks>
  /// O <see cref="IXmlRepository"/> é síncrono. A tarefa roda no pool de threads para que a espera não trave num
  /// contexto de sincronização da aplicação, e cada chamada ganha um escopo para os serviços com escopo.
  /// </remarks>
  /// <typeparam name="T">Tipo do resultado do callback.</typeparam>
  /// <param name="callback">Callback a executar.</param>
  /// <returns>Resultado do callback.</returns>
  private T Run<T>(Func<IServiceProvider, Task<T>> callback) =>
    Task.Run(async () =>
    {
      await using var scope = services.CreateAsyncScope();

      return await callback(scope.ServiceProvider).ConfigureAwait(false);
    }).GetAwaiter().GetResult();
}

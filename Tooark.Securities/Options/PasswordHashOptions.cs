using Tooark.Exceptions;

namespace Tooark.Securities.Options;

/// <summary>
/// Opções do hash de senha (PBKDF2-HMAC-SHA256) do <see cref="Interfaces.IPasswordHashService"/>, lidas da seção
/// <c>PasswordHash</c>.
/// </summary>
/// <remarks>
/// <para>
/// A seção é opcional: sem ela valem os padrões abaixo. O <c>AddTooarkPasswordHash</c> (chamado também pelo
/// <c>AddTooarkSecurities</c>) aplica a seção e, por cima dela, o parâmetro <c>configure</c>
/// (<c>Action&lt;PasswordHashOptions&gt;</c>), e confere os mínimos no início da aplicação, com as opções finais,
/// que incluem um <c>services.Configure&lt;PasswordHashOptions&gt;</c> ou <c>PostConfigure</c> à parte: abaixo de um
/// deles, a aplicação não sobe.
/// </para>
/// <para>
/// Cada hash guarda no próprio texto as iterações, o salt e o hash com que foi gerado
/// (<c>$pbkdf2-sha256$i=600000$&lt;salt&gt;$&lt;hash&gt;</c>). Por isso mudar as opções não invalida senha
/// nenhuma: o <c>Verify</c> usa os parâmetros gravados no hash, e as opções valem para os hashes novos. O
/// <see cref="Interfaces.IPasswordHashService.NeedsRehash"/> aponta os hashes gerados com parâmetros diferentes dos
/// atuais, para a aplicação regravá-los no login seguinte; o Tooark não regrava nada sozinho.
/// </para>
/// </remarks>
public class PasswordHashOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração do hash de senha.
  /// </summary>
  public const string Section = "PasswordHash";

  #endregion

  #region Constants

  /// <summary>
  /// Iterações padrão do PBKDF2-HMAC-SHA256, a recomendação atual da OWASP.
  /// </summary>
  public const int DefaultIterations = 600_000;

  /// <summary>
  /// Menor quantidade de iterações aceita.
  /// </summary>
  public const int MinimumIterations = 100_000;

  /// <summary>
  /// Tamanho padrão e mínimo do salt em bytes (128 bits).
  /// </summary>
  public const int DefaultSaltSize = 16;

  /// <summary>
  /// Tamanho padrão e mínimo do hash em bytes (256 bits, a saída do SHA-256).
  /// </summary>
  public const int DefaultHashSize = 32;

  #endregion

  #region Properties

  /// <summary>
  /// Quantas vezes o PBKDF2 repete o HMAC-SHA256 em cada hash. Padrão: 600.000. Mínimo: 100.000.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O custo de cada hash cresce na mesma proporção para o login legítimo e para cada tentativa de quem obteve os
  /// hashes: dobrar as iterações dobra o tempo do login e o da força bruta. Meça o login no hardware de produção
  /// antes de aumentar.
  /// </para>
  /// <para>
  /// Os hashes já gravados continuam conferindo com as iterações com que foram gerados. Depois de qualquer mudança,
  /// para mais ou para menos, o <see cref="Interfaces.IPasswordHashService.NeedsRehash"/> devolve verdadeiro para
  /// eles. Abaixo do mínimo, o início da aplicação falha com <c>Options.PasswordHash.IterationsTooLow;100000</c>.
  /// </para>
  /// </remarks>
  public int Iterations { get; set; } = DefaultIterations;

  /// <summary>
  /// Tamanho, em bytes, do salt aleatório gerado para cada senha. Padrão e mínimo: 16.
  /// </summary>
  /// <remarks>
  /// O salt faz duas senhas iguais terem hashes diferentes e impede tabelas pré-calculadas. Mudar o tamanho vale
  /// para os hashes novos; os gravados continuam conferindo, e o
  /// <see cref="Interfaces.IPasswordHashService.NeedsRehash"/> devolve verdadeiro para eles. Abaixo do mínimo, o
  /// início da aplicação falha com <c>Options.PasswordHash.SaltSizeTooSmall;16</c>.
  /// </remarks>
  public int SaltSize { get; set; } = DefaultSaltSize;

  /// <summary>
  /// Tamanho, em bytes, do hash derivado que é guardado. Padrão e mínimo: 32.
  /// </summary>
  /// <remarks>
  /// Um valor maior deixa o texto guardado mais longo; dimensione a coluna. Mudar o tamanho vale para os hashes
  /// novos; os gravados continuam conferindo com o tamanho que têm, e o
  /// <see cref="Interfaces.IPasswordHashService.NeedsRehash"/> devolve verdadeiro para eles. Abaixo do mínimo, o
  /// início da aplicação falha com <c>Options.PasswordHash.HashSizeTooSmall;32</c>.
  /// </remarks>
  public int HashSize { get; set; } = DefaultHashSize;

  #endregion

  #region Methods

  /// <summary>
  /// Valida as opções, falhando no startup quando algum valor fica abaixo do mínimo seguro.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando as iterações, o salt ou o hash ficam abaixo do mínimo.</exception>
  public void Validate()
  {
    // Nenhum dos mínimos é substituído em silêncio: configuração fraca é erro de configuração
    if (Iterations < MinimumIterations)
    {
      throw new InternalServerErrorException($"Options.PasswordHash.IterationsTooLow;{MinimumIterations}");
    }

    if (SaltSize < DefaultSaltSize)
    {
      throw new InternalServerErrorException($"Options.PasswordHash.SaltSizeTooSmall;{DefaultSaltSize}");
    }

    if (HashSize < DefaultHashSize)
    {
      throw new InternalServerErrorException($"Options.PasswordHash.HashSizeTooSmall;{DefaultHashSize}");
    }
  }

  #endregion
}

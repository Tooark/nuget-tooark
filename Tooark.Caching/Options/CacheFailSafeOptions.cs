using Tooark.Exceptions;

namespace Tooark.Caching.Options;

/// <summary>
/// Opções do fail-safe: o valor vencido que o cache devolve quando a origem falha.
/// </summary>
/// <remarks>
/// Lidas de <c>Cache:FailSafe</c>. Validadas no registro, com <c>Options.Cache.FailSafe.*</c>.
/// </remarks>
public sealed class CacheFailSafeOptions
{
  #region Constants

  /// <summary>
  /// Maior tempo aceito para o valor vencido continuar guardado, em segundos (7 dias).
  /// </summary>
  public const int MaximumMaxStaleSeconds = 604_800;

  /// <summary>
  /// Maior tempo aceito entre as novas tentativas na origem, em segundos (uma hora).
  /// </summary>
  public const int MaximumThrottleSeconds = 3_600;

  #endregion

  #region Properties

  /// <summary>
  /// Liga o fail-safe. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ligado, quando o factory falha e ainda há um valor vencido guardado, o cache devolve o valor vencido no lugar da
  /// exceção: uma queda do banco ou de um serviço chamado vira dado um pouco desatualizado, e não erro. Sem valor
  /// vencido, a exceção chega a quem chamou. Uma <c>TooarkException</c> 4xx (menos 408 e 429), como a
  /// <c>NotFoundException</c>, é uma resposta da origem e chega a quem chamou mesmo com o fail-safe.
  /// </para>
  /// <para>
  /// Para isso, cada entrada fica guardada por mais <see cref="MaxStaleSeconds"/> depois de vencer, o que aumenta a
  /// memória usada. Desligado, a entrada sai do cache quando vence, e a falha do factory sempre chega a quem chamou.
  /// </para>
  /// </remarks>
  public bool Enabled { get; set; } = true;

  /// <summary>
  /// Por quanto tempo, em segundos, o valor vencido continua guardado para o fail-safe, de 1 a 604800 (7 dias).
  /// Padrão: 3600 (uma hora).
  /// </summary>
  /// <remarks>
  /// Uma falha da origem dentro desse tempo depois do vencimento devolve o valor vencido; depois dele, a entrada sai
  /// do cache e a falha chega a quem chamou. Um tempo maior cobre quedas mais longas e guarda as entradas por mais
  /// tempo na memória e no nível distribuído. Só vale com o fail-safe ligado.
  /// </remarks>
  public int MaxStaleSeconds { get; set; } = 3_600;

  /// <summary>
  /// Por quanto tempo, em segundos, o valor vencido devolvido pelo fail-safe vale antes de a origem ser consultada de
  /// novo, de 1 a 3600. Padrão: 30.
  /// </summary>
  /// <remarks>
  /// Depois de uma falha, as leituras da chave recebem o valor vencido nesse tempo, sem rodar o factory: a origem que
  /// caiu não recebe uma consulta por leitura. Passado o tempo, a próxima leitura tenta a origem de novo. Só vale com
  /// o fail-safe ligado.
  /// </remarks>
  public int ThrottleSeconds { get; set; } = 30;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções, falhando no startup quando um valor está fora da faixa.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando alguma opção é inválida.</exception>
  public void Validate()
  {
    if (MaxStaleSeconds is < 1 or > MaximumMaxStaleSeconds)
    {
      throw new InternalServerErrorException($"Options.Cache.FailSafe.MaxStaleInvalid;1;{MaximumMaxStaleSeconds}");
    }

    if (ThrottleSeconds is < 1 or > MaximumThrottleSeconds)
    {
      throw new InternalServerErrorException($"Options.Cache.FailSafe.ThrottleInvalid;1;{MaximumThrottleSeconds}");
    }
  }

  #endregion
}

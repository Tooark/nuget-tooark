using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tooark.Securities.Options;

namespace Tooark.Securities.Injections;

/// <summary>
/// Classe para adicionar os serviços de injeção de dependência de Securities.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Adiciona os serviços de Securities ao container de injeção de dependência, permitindo configuração de options.
  /// </summary>
  /// <remarks>
  /// O serviço de hash de senha é registrado sempre, porque tem padrão seguro e não exige seção; a seção
  /// <c>PasswordHash</c> é lida quando existe. Os demais serviços dependem da própria seção existir.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <returns>A coleção de serviços com os serviços de Securities adicionados.</returns>
  public static IServiceCollection AddTooarkSecurities(this IServiceCollection services, IConfiguration configuration)
  {
    // Verifica se a seção de configuração do JWT existe antes de registrar os serviços relacionados
    if (configuration.GetSection(JwtOptions.Section).Exists())
    {
      AddTooarkJwtToken(services, configuration);
    }

    // Verifica se a seção de configuração de Criptografia existe antes de registrar os serviços relacionados
    if (configuration.GetSection(CryptographyOptions.Section).Exists())
    {
      AddTooarkCryptography(services, configuration);
    }

    // Verifica se a seção do Data Protection existe; uma chamada explícita a AddTooarkDataProtection tem prioridade
    if (configuration.GetSection(KeyRingOptions.Section).Exists() && !IsDataProtectionRegistered(services))
    {
      AddTooarkDataProtection(services, configuration);
    }

    // O hash de senha não exige configuração: registra sempre, lendo a seção quando ela existe
    AddTooarkPasswordHash(services, configuration);

    return services;
  }
}

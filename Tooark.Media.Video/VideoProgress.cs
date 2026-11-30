using Tooark.Media.Video.Enums;

namespace Tooark.Media.Video;

/// <summary>
/// Progresso do processamento de um vídeo, para mostrar ao usuário ou registrar.
/// </summary>
/// <param name="Stage">A etapa em andamento.</param>
/// <param name="Percent">Quanto da etapa foi feito, de 0 a 100, ou nulo quando a duração do vídeo não é conhecida.</param>
/// <param name="Position">Até onde o vídeo foi codificado.</param>
public sealed record VideoProgress(EVideoStage Stage, double? Percent, TimeSpan Position);

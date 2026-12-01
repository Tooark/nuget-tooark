using Tooark.Exceptions;
using Tooark.Storage.Dtos;

namespace Tooark.Storage.Interfaces;

/// <summary>
/// Interface do serviço de upload direto do navegador ao storage, sem o conteúdo passar pela API.
/// </summary>
/// <remarks>
/// <para>
/// Fica separada do <see cref="IStorageService"/> para não quebrar quem já o implementa. O fluxo do backend é o mesmo
/// nos dois provedores: <see cref="StartUploadAsync"/> abre a sessão, o navegador envia o arquivo seguindo o modo
/// devolvido, e <see cref="CompleteUploadAsync"/> conclui; <see cref="AbortUploadAsync"/> desiste. Para arquivos
/// menores, <see cref="CreateUploadFormAsync"/> gera um formulário assinado com limite de tamanho e tipo.
/// </para>
/// <para>
/// A fila, o processamento depois do upload e o estado "pronto" do arquivo ficam na aplicação. Falhas do provedor
/// chegam como exceções do Tooark, como no <see cref="IStorageService"/>.
/// </para>
/// </remarks>
public interface IDirectUploadService
{
  /// <summary>
  /// Abre uma sessão de upload direto para o navegador enviar um arquivo grande.
  /// </summary>
  /// <remarks>
  /// Na AWS, cria o multipart com o tipo e o <c>Cache-Control</c> pedidos e assina uma URL por parte (modo
  /// <c>Parts</c>). No Google Cloud, abre uma sessão resumível com o tamanho exato, o tipo, o <c>Cache-Control</c> e
  /// a origem pedidos (modo <c>Resumable</c>). Guarde a chave, o <c>UploadId</c> e o tamanho para concluir.
  /// </remarks>
  /// <param name="request">O pedido da sessão.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>A sessão, com o modo e as URLs que o navegador usa.</returns>
  /// <exception cref="ArgumentNullException">Quando o pedido é nulo.</exception>
  /// <exception cref="BadRequestException">
  /// Quando a chave, o tamanho, o tipo do conteúdo, o <c>Cache-Control</c>, a origem ou a validade são inválidos.
  /// </exception>
  /// <exception cref="InternalServerErrorException">Quando não há bucket, a credencial não assina ou o provedor falha.</exception>
  Task<DirectUploadSessionDto> StartUploadAsync(DirectUploadRequest request, CancellationToken cancellationToken = default);

  /// <summary>
  /// Conclui uma sessão de upload direto e devolve os dados do objeto criado.
  /// </summary>
  /// <remarks>
  /// <para>
  /// No modo <c>Parts</c>, confere as partes informadas com as que o storage recebeu (número, ETag e soma dos
  /// tamanhos igual ao tamanho registrado) e junta as partes no objeto.
  /// </para>
  /// <para>
  /// No modo <c>Resumable</c>, o front-end não conclui nada: o último bloco já cria o objeto. A chamada não recebe
  /// partes: pergunta à sessão se ela terminou e confere que o objeto criado por ela tem a chave e o tamanho
  /// registrados e ainda é o objeto atual da chave, para o backend marcar o arquivo como recebido do mesmo jeito nos
  /// dois provedores.
  /// </para>
  /// </remarks>
  /// <param name="request">O pedido de conclusão.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>Os dados do objeto criado.</returns>
  /// <exception cref="ArgumentNullException">Quando o pedido é nulo.</exception>
  /// <exception cref="BadRequestException">
  /// Quando os argumentos são inválidos, o upload ainda não recebeu todo o conteúdo, as partes não conferem ou o
  /// tamanho recebido difere do registrado.
  /// </exception>
  /// <exception cref="NotFoundException">Quando o upload não existe mais: abortado, vencido, já concluído (<c>Parts</c>) ou com o objeto apagado ou trocado depois (<c>Resumable</c>).</exception>
  /// <exception cref="InternalServerErrorException">Quando não há bucket ou o provedor falha.</exception>
  Task<StorageObjectDto> CompleteUploadAsync(DirectUploadCompleteRequest request, CancellationToken cancellationToken = default);

  /// <summary>
  /// Aborta uma sessão de upload direto, descartando o que já foi enviado.
  /// </summary>
  /// <remarks>
  /// Na AWS, as partes enviadas e não concluídas são cobradas até o abort; no Google Cloud, a URI da sessão deixa de
  /// aceitar blocos. Chame ao desistir de um upload, inclusive depois de uma conclusão recusada.
  /// </remarks>
  /// <param name="key">A chave (nome) do objeto, como na sessão.</param>
  /// <param name="uploadId">O identificador do upload, como na sessão.</param>
  /// <param name="bucket">O bucket. Opcional: sem ele, vale o das opções.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>Verdadeiro quando o upload foi abortado; falso quando ele não existia mais.</returns>
  /// <exception cref="BadRequestException">Quando a chave ou o identificador do upload é inválido.</exception>
  /// <exception cref="InternalServerErrorException">Quando não há bucket ou o provedor falha.</exception>
  Task<bool> AbortUploadAsync(string key, string uploadId, string? bucket = null, CancellationToken cancellationToken = default);

  /// <summary>
  /// Gera um formulário assinado (POST) para o navegador enviar um arquivo numa requisição, com limite de tamanho
  /// e tipo conferidos pelo storage.
  /// </summary>
  /// <remarks>
  /// A assinatura é calculada localmente, sem consultar o storage. Serve para arquivos que cabem numa requisição; para
  /// os grandes, use <see cref="StartUploadAsync"/>.
  /// </remarks>
  /// <param name="request">O pedido do formulário.</param>
  /// <param name="cancellationToken">Token de cancelamento.</param>
  /// <returns>O endereço e os campos do formulário.</returns>
  /// <exception cref="ArgumentNullException">Quando o pedido é nulo.</exception>
  /// <exception cref="BadRequestException">
  /// Quando a chave, o tipo do conteúdo, o tamanho máximo, o <c>Cache-Control</c> ou a validade são inválidos.
  /// </exception>
  /// <exception cref="InternalServerErrorException">Quando não há bucket ou a credencial não assina.</exception>
  Task<UploadFormDto> CreateUploadFormAsync(UploadFormRequest request, CancellationToken cancellationToken = default);
}

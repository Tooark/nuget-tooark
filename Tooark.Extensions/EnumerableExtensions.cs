using System.Linq.Expressions;
using System.Reflection;
using Tooark.Utils;

namespace Tooark.Extensions;

/// <summary>
/// Métodos de extensão para <see cref="IEnumerable{T}"/>.
/// </summary>
/// <remarks>
/// O nome da propriedade pode atravessar objetos aninhados com ponto (<c>Endereco.Cidade</c>) e aceita
/// propriedades e campos públicos. Um objeto nulo no meio do caminho ordena como o valor padrão do tipo. Um caminho com
/// mais de 8 passos é tratado como propriedade inexistente.
/// </remarks>
public static class EnumerableExtensions
{
  #region Constants

  /// <summary>
  /// Quantidade máxima de passos do caminho.
  /// </summary>
  /// <remarks>
  /// O nome pode vir do cliente, e um tipo que tem uma propriedade do próprio tipo aceita um caminho sem fim
  /// (<c>CriadoEm.Date.Date</c>). O custo de compilar a expressão cresce mais rápido que o número de passos, e cada
  /// passo é um nível de recursão.
  /// </remarks>
  private const int MaximumSteps = 8;

  #endregion

  #region Private Static Fields

  /// <summary>
  /// Método de seleção.
  /// </summary>
  private static readonly MethodInfo SelectMethod = typeof(Enumerable)
    .GetMethods(BindingFlags.Static | BindingFlags.Public)
    .First(m =>
      m.Name == "Select" &&
      m.GetParameters().Length == 2);

  /// <summary>
  /// Método de primeiro ou padrão.
  /// </summary>
  private static readonly MethodInfo FirstOrDefaultMethod = typeof(Enumerable)
    .GetMethods(BindingFlags.Static | BindingFlags.Public)
    .First(m =>
      m.Name == "FirstOrDefault" &&
      m.GetParameters().Length == 1 &&
      m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(IEnumerable<>));

  #endregion

  #region Methods

  /// <summary>
  /// Ordena uma sequência de objetos por uma propriedade e de forma ascendente.
  /// </summary>
  /// <typeparam name="T">Tipo do objeto a ser ordenado.</typeparam>
  /// <param name="source">Sequência de objetos a ser ordenada.</param>
  /// <param name="sortProperty">Propriedade a ser utilizada para ordenar.</param>
  /// <returns>
  /// Retorna a sequência de objetos ordenados de forma ascendente. Propriedade nula, vazia ou inexistente, ou um
  /// caminho com mais de 8 passos, devolve a sequência original, sem ordenar.
  /// </returns>
  public static IEnumerable<T> OrderByProperty<T>(this IEnumerable<T> source, string sortProperty)
  {
    return Sort(source, sortProperty, true);
  }

  /// <summary>
  /// Ordena uma sequência de objetos por uma propriedade e de forma descendente.
  /// </summary>
  /// <typeparam name="T">Tipo do objeto a ser ordenado.</typeparam>
  /// <param name="source">Sequência de objetos a ser ordenada.</param>
  /// <param name="sortProperty">Propriedade a ser utilizada para ordenar.</param>
  /// <returns>
  /// Retorna a sequência de objetos ordenados de forma descendente. Propriedade nula, vazia ou inexistente, ou um
  /// caminho com mais de 8 passos, devolve a sequência original, sem ordenar.
  /// </returns>
  public static IEnumerable<T> OrderByPropertyDescending<T>(this IEnumerable<T> source, string sortProperty)
  {
    return Sort(source, sortProperty, false);
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Ordena uma sequência de objetos por uma propriedade.
  /// </summary>
  /// <typeparam name="T">Tipo do objeto a ser ordenado.</typeparam>
  /// <param name="source">Sequência de objetos a ser ordenada.</param>
  /// <param name="sortProperty">Propriedade a ser utilizada para ordenar.</param>
  /// <param name="ascending">Indica se a ordenação é ascendente.</param>
  /// <returns>Retorna a sequência de objetos ordenados.</returns>
  private static IEnumerable<T> Sort<T>(IEnumerable<T> source, string sortProperty, bool ascending)
  {
    // Verifica se a propriedade existe no tipo de objeto
    if (!PropertyExists<T>(sortProperty))
    {
      // Retorna a sequência de objetos se a propriedade não existir no tipo de objeto
      return source;
    }

    // Quebra a string para verificar se existe a propriedade ou campo
    var properties = sortProperty.Split('.');

    // Cria uma expressão de parâmetro
    ParameterExpression parameterExpression = Expression.Parameter(typeof(T), "Param_0");

    // Monta a expressão de propriedade para ordenação
    Expression propertyExpression = BuildExpression(parameterExpression, properties);

    // Cria uma expressão lambda para a propriedade
    var lambda = Expression.Lambda<Func<T, object>>(Expression.Convert(propertyExpression, typeof(object)), parameterExpression);

    // Retorna a sequência de objetos ordenada, ascendente ou descendente
    return ascending ? source.OrderBy(lambda.Compile()) : source.OrderByDescending(lambda.Compile());
  }

  /// <summary>
  /// Expressão de igualdade com nulo.
  /// </summary>
  /// <param name="expression">Expressão a ser utilizada.</param>
  /// <returns>Retorna a expressão de igualdade com nulo.</returns>
  private static BinaryExpression EqualNull(Expression expression)
  {
    // Pega o tipo da expressão
    Type type = expression.Type;

    // Verifica se o tipo é anulável
    if (type.IsValueType && Nullable.GetUnderlyingType(type) == null)
    {
      // Torna o tipo anulável
      type = typeof(Nullable<>).MakeGenericType(type);
    }

    // Cria a constante nula com o tipo ajustado
    ConstantExpression nullConstant = Expression.Constant(null, type);

    // Converte a expressão para o tipo ajustado se necessário
    Expression convertedExpression = expression.Type == type ? expression : Expression.Convert(expression, type);

    // Retorna a expressão de igualdade com nulo
    return Expression.Equal(convertedExpression, nullConstant);
  }

  /// <summary>
  /// Expressão lambda de igualdade com nulo.
  /// </summary>
  /// <param name="expression">Expressão a ser utilizada.</param>
  /// <param name="member">Membro a ser utilizado.</param>
  /// <returns>Retorna a expressão lambda de igualdade com nulo.</returns>
  private static LambdaExpression LambdaNull(Expression expression, MemberExpression member)
  {
    // Cria uma expressão de parâmetro
    ParameterExpression parameterExpression = Expression.Parameter(expression.Type, "Param_0");

    // Retorna a expressão lambda
    return Expression
      .Lambda(
        EqualNull(member),
        parameterExpression
      );
  }

  /// <summary>
  /// Monta expressão condicional.
  /// </summary>
  /// <param name="lambda">Expressão lambda a ser utilizada.</param>
  /// <param name="expression">Expressão a ser utilizada.</param>
  /// <returns>Retorna a expressão condicional.</returns>
  private static ConditionalExpression MountConditional(LambdaExpression lambda, Expression expression)
  {
    // Pega o corpo da expressão lambda
    var body = lambda.Body;

    // Retorna a expressão condicional, com o valor padrão do tipo quando o objeto é nulo
    return Expression.Condition(
      body,
      Expression.Default(expression.Type),
      expression
    );
  }

  /// <summary>
  /// Monta a expressão de propriedade para ordenação.
  /// </summary>
  /// <param name="expression">Expressão a ser utilizada.</param>
  /// <param name="properties">Propriedades a serem utilizadas.</param>
  /// <param name="index">Índice a ser utilizado. Padrão é 0.</param>
  /// <returns>Retorna a expressão de propriedade para ordenação.</returns>
  private static Expression BuildExpression(
    Expression expression,
    string[] properties,
    int index = 0
  )
  {
    // Verifica se o índice é maior ou igual ao tamanho das propriedades
    if (index >= properties.Length)
    {
      // Retorna a expressão se o índice for maior ou igual ao tamanho das propriedades
      return expression;
    }

    // Pega a propriedade
    string property = properties[index];

    // Cria uma expressão recursiva
    Expression recursiveExpression;

    // Pega a expressão da propriedade ou campo
    MemberExpression propertyOrField = GetPropertyOrField(expression, property);

    // Cria uma expressão lambda para a condição de igualdade com nulo sobre a propriedade ou campo
    LambdaExpression lambdaNull = LambdaNull(expression, propertyOrField);

    // Uma coleção no caminho passa ao elemento dela, salvo quando o próximo passo é da própria coleção (Itens.Count)
    if (ElementType(propertyOrField.Type) is { } elementType
      && (index + 1 >= properties.Length || !HasMember(propertyOrField.Type, properties[index + 1])))
    {
      // Pega a expressão padrão
      Expression defaultExpression = propertyOrField;

      // Cria uma expressão de parâmetro para a coleção
      ParameterExpression collectionParameterExpression = Expression.Parameter(elementType, GenerateString.Sequential(index + 1));

      // Pega a expressão da propriedade ou campo
      var collectionExpression = BuildExpression(collectionParameterExpression, properties, index + 1);

      // Cria uma expressão lambda para o Select
      var lambdaSelect = Expression.Lambda(collectionExpression, collectionParameterExpression);

      // Aplica Select à coleção
      var selectMethod = SelectMethod.MakeGenericMethod(elementType, collectionExpression.Type);
      var selectExpression = Expression.Call(selectMethod, defaultExpression, lambdaSelect);

      // Aplica FirstOrDefault à coleção
      var firstOrDefaultMethod = FirstOrDefaultMethod.MakeGenericMethod(collectionExpression.Type);
      var firstOrDefaultExpression = Expression.Call(firstOrDefaultMethod, selectExpression);

      // Atualiza a expressão padrão
      recursiveExpression = firstOrDefaultExpression;
    }
    else
    {
      // Chama recursivamente a função
      recursiveExpression = BuildExpression(propertyOrField, properties, index + 1);
    }

    // Retorna a expressão condicional recursiva
    return MountConditional(lambdaNull, recursiveExpression);
  }

  /// <summary>
  /// Obtém o tipo do elemento quando o tipo é uma coleção.
  /// </summary>
  /// <param name="type">Tipo a ser verificado.</param>
  /// <remarks>
  /// Vale qualquer tipo que implementa <see cref="IEnumerable{T}"/>: as interfaces de coleção, <c>List&lt;T&gt;</c>,
  /// <c>HashSet&lt;T&gt;</c> e os arrays. O <see cref="string"/>, que é uma sequência de caracteres, não é coleção aqui.
  /// </remarks>
  /// <returns>O tipo do elemento da coleção, ou nulo quando o tipo não é uma coleção.</returns>
  private static Type? ElementType(Type type)
  {
    if (type == typeof(string))
    {
      return null;
    }

    if (type.IsArray)
    {
      return type.GetElementType();
    }

    if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
    {
      return type.GetGenericArguments()[0];
    }

    return type.GetInterfaces()
      .FirstOrDefault(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEnumerable<>))
      ?.GetGenericArguments()[0];
  }

  /// <summary>
  /// Confirma se a propriedade existe no tipo de objeto.
  /// </summary>
  /// <typeparam name="T">Tipo do objeto a ser ordenado.</typeparam>
  /// <param name="sortProperty">Propriedade a ser utilizada para ordenar.</param>
  /// <returns>Retorna verdadeiro se a propriedade existir no tipo de objeto.</returns>
  private static bool PropertyExists<T>(string sortProperty)
  {
    // Retorna falso se a propriedade for nula ou vazia
    if (string.IsNullOrEmpty(sortProperty))
    {
      // Retorna falso se a propriedade for nula ou vazia
      return false;
    }

    // Quebra a string para verificar se existe a propriedade ou campo, sem passar do primeiro passo além do limite
    var properties = sortProperty.Split('.', MaximumSteps + 1);

    // Um caminho além do limite é recusado aqui, antes da montagem da expressão, que é recursiva
    if (properties.Length > MaximumSteps)
    {
      return false;
    }

    // Pega o tipo do objeto
    Type type = typeof(T);

    // Itera sobre as propriedades a serem ordenadas
    for (var index = 0; index < properties.Length; index++)
    {
      var property = properties[index];

      // Depois de uma coleção, o passo é procurado primeiro nela (Itens.Count) e só então no elemento (Itens.Valor).
      // O tipo da sequência nunca é trocado pelo elemento: o primeiro passo é sempre do próprio objeto
      if (index > 0 && !HasMember(type, property) && ElementType(type) is { } element)
      {
        type = element;
      }

      // Verifica se a propriedade ou campo existe no tipo de objeto
      var tempType = PropertyType(type, property) ?? FieldType(type, property);

      // Verifica se a propriedade ou campo é nulo
      if (tempType == null)
      {
        // Retorna falso se a propriedade ou campo não existir
        return false;
      }

      // Pega o tipo da propriedade ou campo
      type = tempType;
    }

    // Retorna verdadeiro se todas as propriedades ou campos existirem
    return true;
  }

  /// <summary>
  /// Indica se o tipo tem a propriedade ou o campo público.
  /// </summary>
  /// <param name="type">Tipo do objeto verificado.</param>
  /// <param name="member">Nome da propriedade ou do campo.</param>
  /// <returns>Verdadeiro quando o tipo tem o membro.</returns>
  private static bool HasMember(Type type, string member) => (PropertyType(type, member) ?? FieldType(type, member)) is not null;

  /// <summary>
  /// Pega o tipo da propriedade do objeto.
  /// </summary>
  /// <param name="type">Tipo do objeto verificado.</param>
  /// <param name="property">Propriedade a ser verificada.</param>
  /// <returns>Retorna o tipo da propriedade do objeto.</returns>
  private static Type? PropertyType(Type type, string property)
  {
    // Retorna o tipo da propriedade do objeto
    return type.GetProperty(property, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.PropertyType;
  }

  /// <summary>
  /// Pega o tipo do campo do objeto.
  /// </summary>
  /// <param name="type">Tipo do objeto verificado.</param>
  /// <param name="field">Campo a ser verificado.</param>
  /// <returns>Retorna o tipo do campo do objeto.</returns>
  private static Type? FieldType(Type type, string field)
  {
    // Retorna o tipo do campo do objeto
    return type.GetField(field, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)?.FieldType;
  }

  /// <summary>
  /// Representa o acesso a uma propriedade ou campo.
  /// </summary>
  /// <param name="expression">Expressão do objeto.</param>
  /// <param name="property">Nome da propriedade.</param>
  /// <returns>Retorna a representação da propriedade ou campo.</returns>
  private static MemberExpression GetPropertyOrField(Expression expression, string property)
  {
    // Retorna a propriedade ou o campo se existir
    return Expression.PropertyOrField(expression, property);
  }

  #endregion
}

using Core.Data.DTO;
using Newtonsoft.Json;
using System.Linq.Expressions;

namespace Core.Utils
{
    public static class BaseUtil
    {
        public static Expression<Func<T, bool>> AddSearchCriteria<T>(FilterVM model, Expression<Func<T, bool>> predicate)
        {
            if (string.IsNullOrEmpty(model.SearchBy) || model.SearchBy == "[]")
                return predicate;

            IList<SearchParams> filters = JsonConvert.DeserializeObject<List<SearchParams>>(model.SearchBy);
            if (filters == null || !filters.Any())
                return predicate;

            var parameterExp = Expression.Parameter(typeof(T), "x");
            var propertyCache = typeof(T).GetProperties().ToDictionary(p => p.Name, p => p);

            foreach (var criteria in filters)
            {
                if (!propertyCache.TryGetValue(criteria.Key, out var propertyInfo))
                    continue;

                var propertyExp = Expression.Property(parameterExp, propertyInfo);
                var propertyType = propertyInfo.PropertyType;

                Expression comparisonExp = null;
                var value = criteria.Value;

                if (propertyType == typeof(string))
                {
                    comparisonExp = BuildStringComparison(propertyExp, value, criteria.Op);
                    var lambda = Expression.Lambda<Func<T, bool>>(comparisonExp, parameterExp);
                    predicate = predicate.And(lambda);
                }
                else if (TryBuildComparison(propertyExp, value, propertyType, out comparisonExp))
                {
                    var lambda = Expression.Lambda<Func<T, bool>>(comparisonExp, parameterExp);
                    predicate = predicate.And(lambda);
                }
            }

            return predicate;
        }

        // ⚠️ `method` must be the exact name of a one-string-arg string method (see OpStrings), otherwise GetMethod returns null and Expression.Call throws.
        private static Expression BuildStringComparison(Expression propertyExp, string value,string method)
        {
            var valueExp = Expression.Constant(value.ToLower());
            var toLowerMethod = typeof(string).GetMethod("ToLower", Type.EmptyTypes);
            var propertyToLowerCase = Expression.Call(propertyExp, toLowerMethod);
            var opMethod = typeof(string).GetMethod(method, new[] { typeof(string) });
            return Expression.Call(propertyToLowerCase, opMethod, valueExp);
        }

        private static bool TryBuildComparison(Expression propertyExp, string value, Type propertyType, out Expression comparisonExp)
        {
            comparisonExp = null;

            if (propertyType == typeof(int) && int.TryParse(value, out int intValue))
            {
                comparisonExp = Expression.Equal(propertyExp, Expression.Constant(intValue));
                return true;
            }
            if (propertyType == typeof(int?) && int.TryParse(value, out intValue))
            {
                comparisonExp = Expression.Equal(propertyExp, Expression.Constant((int?)intValue, typeof(int?)));
                return true;
            }
            if (propertyType == typeof(bool) && bool.TryParse(value, out bool boolValue))
            {
                comparisonExp = Expression.Equal(propertyExp, Expression.Constant(boolValue));
                return true;
            }
            if (propertyType == typeof(DateTime) && DateTime.TryParse(value, out DateTime dateTimeValue))
            {
                comparisonExp = Expression.Equal(propertyExp, Expression.Constant(dateTimeValue.Date));
                return true;
            }
            if (propertyType == typeof(DateTime?) && DateTime.TryParse(value, out dateTimeValue))
            {
                var opt = propertyExp.ToString().Replace("x.", "");
                comparisonExp = opt switch
                {
                    "ValidFrom" => Expression.GreaterThanOrEqual(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?))),
                    "ValidTo" => Expression.LessThanOrEqual(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?))),
                    "startDate" => Expression.GreaterThanOrEqual(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?))),
                    "endDate" => Expression.LessThanOrEqual(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?))),
                    _ => Expression.Equal(propertyExp, Expression.Constant((DateTime?)dateTimeValue.Date, typeof(DateTime?)))
                };
                return true;
            }

            return false;
        }
    }
}

using System.Collections.Immutable;
using System.Linq;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    internal static class TemplateFacts
    {
        public static TypeSymbol GetUnderlyingType(this TypeSymbol type)
        {
            while (type is TypeAliasSymbol alias)
                type = alias.ValueType;
            return type;
        }

        public static TypeSymbol Substitute(this TypeSymbol type, TemplateMap map)
        {
            switch (type)
            {
                case TypeParameterSymbol typeParameter:
                    return map.TryGetArgument(typeParameter, out var argument)
                        ? argument.Type ?? TypeFacts.Dependent
                        : type;

                case DependentTypeSymbol dependentType:
                    return dependentType.Substitute(map);

                case ArraySymbol array:
                {
                    var valueType = array.ValueType.Substitute(map);
                    var dimension = array.DependentDimension?.Substitute(map);
                    return ReferenceEquals(valueType, array.ValueType) && ReferenceEquals(dimension, array.DependentDimension)
                        ? array
                        : ArraySymbol.Create(valueType, array.Dimension, dimension);
                }

                case IntrinsicObjectTypeSymbol objectType when objectType.ValueType != null:
                {
                    var valueType = objectType.ValueType.Substitute(map);
                    return ReferenceEquals(valueType, objectType.ValueType)
                        ? objectType
                        : IntrinsicTypes.CreateObjectType(objectType.PredefinedType, valueType);
                }

                case StructSymbol structType:
                    return structType.SubstituteCore(map);

                case TypeAliasSymbol alias:
                {
                    var valueType = alias.ValueType.Substitute(map);
                    return ReferenceEquals(valueType, alias.ValueType) ? alias : valueType;
                }

                default:
                    return type;
            }
        }

        public static TypeSymbol CreateVectorType(TemplateArgument scalarType, TemplateArgument size)
        {
            if (scalarType.Type is IntrinsicScalarTypeSymbol scalar && scalar.ScalarType != ScalarType.Void && scalar.ScalarType != ScalarType.String && IsValidDimension(size))
                return IntrinsicTypes.GetVectorType(scalar.ScalarType, (int) size.Value);

            return new DependentTypeSymbol($"vector<{scalarType}, {size}>", DependentTypeKind.Vector,
                ImmutableArray.Create(scalarType, size), x => CreateVectorType(x[0], x[1]));
        }

        public static TypeSymbol CreateMatrixType(TemplateArgument scalarType, TemplateArgument rows, TemplateArgument cols)
        {
            if (scalarType.Type is IntrinsicScalarTypeSymbol scalar && scalar.ScalarType != ScalarType.Void && scalar.ScalarType != ScalarType.String && IsValidDimension(rows) && IsValidDimension(cols))
                return IntrinsicTypes.GetMatrixType(scalar.ScalarType, (int) rows.Value, (int) cols.Value);

            return new DependentTypeSymbol($"matrix<{scalarType}, {rows}, {cols}>", DependentTypeKind.Matrix,
                ImmutableArray.Create(scalarType, rows, cols), x => CreateMatrixType(x[0], x[1], x[2]));
        }

        private static bool IsValidDimension(TemplateArgument size) => size.Value >= 1 && size.Value <= 4;

        public static TypeSymbol CreateMemberType(TypeSymbol container, string name)
        {
            return new DependentTypeSymbol($"{container.Name}::{name}", DependentTypeKind.Member,
                ImmutableArray.Create(TemplateArgument.FromType(container)),
                x => x[0].Type.LookupMembers<TypeSymbol>(name).FirstOrDefault()?.GetUnderlyingType()
                    ?? (x[0].Type.IsDependent() ? CreateMemberType(x[0].Type, name) : TypeFacts.Dependent));
        }

        /// <summary>
        /// Creates a template function's symbol for a specific call, or returns null if the arguments can't match.
        /// </summary>
        public static FunctionSymbol TryConstruct(FunctionSymbol function, ImmutableArray<TemplateArgument> templateArguments, ImmutableArray<TypeSymbol> argumentTypes)
        {
            var parameters = function.TemplateParameters;
            if (templateArguments.Length > parameters.Length)
                return null;

            for (var i = 0; i < templateArguments.Length; i++)
                if ((templateArguments[i].Type != null) != (parameters[i] is TypeParameterSymbol))
                    return null;

            var deduction = new TemplateDeduction(parameters, templateArguments);
            for (var i = 0; i < function.Parameters.Length && i < argumentTypes.Length; i++)
                deduction.Deduce(function.Parameters[i].ValueType, argumentTypes[i]);

            var map = deduction.GetResult(argumentTypes.Any(x => x.IsDependent()));
            return map != null
                ? new ConstructedFunctionSymbol(function, function.Parent, map, true)
                : null;
        }
    }
}

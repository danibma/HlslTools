using System.Collections.Immutable;
using System.Linq;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    /// <summary>
    /// Works out template arguments from types, for example T = float for "T Max(T a, T b)" and "Max(1.0, 2.0)".
    /// </summary>
    internal sealed class TemplateDeduction
    {
        private readonly ImmutableArray<ITemplateParameterSymbol> _parameters;
        private readonly int _explicitArgumentCount;
        private readonly TemplateMap _map;
        private bool _failed;

        public TemplateDeduction(ImmutableArray<ITemplateParameterSymbol> parameters, ImmutableArray<TemplateArgument> explicitArguments)
        {
            _parameters = parameters;
            _explicitArgumentCount = explicitArguments.Length;
            _map = new TemplateMap(parameters, explicitArguments);
        }

        /// <summary>
        /// Checks if a specialization with the given parameters and arguments, such as "Foo&lt;T, 3>",
        /// can be used for the actual arguments.
        /// </summary>
        public static TemplateMap Match(ImmutableArray<ITemplateParameterSymbol> parameters, ImmutableArray<TemplateArgument> pattern, ImmutableArray<TemplateArgument> actual, int depth)
        {
            if (pattern.Length != actual.Length)
                return null;

            var deduction = new TemplateDeduction(parameters, ImmutableArray<TemplateArgument>.Empty);
            for (var i = 0; i < pattern.Length; i++)
                deduction.Deduce(pattern[i], actual[i]);

            if (deduction._failed || !parameters.All(deduction._map.Contains))
                return null;

            if (!pattern.Select(x => x.Substitute(deduction._map)).SequenceEqual(actual))
                return null;

            return new TemplateMap(parameters, parameters.Select(x => deduction.Get(x)).ToImmutableArray(), depth);
        }

        /// <summary>
        /// Checks if every call that works with the second function also works with the first one.
        /// </summary>
        public static bool IsAtLeastAsGeneral(FunctionSymbol function, FunctionSymbol other)
        {
            if (function.Parameters.Length != other.Parameters.Length)
                return false;

            var deduction = new TemplateDeduction(function.TemplateParameters, ImmutableArray<TemplateArgument>.Empty);
            for (var i = 0; i < function.Parameters.Length; i++)
                deduction.Deduce(function.Parameters[i].ValueType, other.Parameters[i].ValueType);

            return !deduction._failed && function.Parameters
                .Zip(other.Parameters, (x, y) => x.ValueType.Substitute(deduction._map).Equals(y.ValueType))
                .All(x => x);
        }

        /// <summary>
        /// Returns null if not all arguments are known.
        /// </summary>
        public TemplateMap GetResult(bool allowUnknownArguments)
        {
            if (_failed)
                return null;

            foreach (var parameter in _parameters)
            {
                if (_map.Contains(parameter))
                    continue;

                if (parameter.Default != null)
                    _map.Set(parameter, parameter.Default.Substitute(_map));
                else if (allowUnknownArguments)
                    _map.Set(parameter, parameter is TypeParameterSymbol ? TemplateArgument.FromType(TypeFacts.Dependent) : TemplateArgument.UnknownValue);
                else
                    return null;
            }

            return _map;
        }

        public void Deduce(TypeSymbol parameterType, TypeSymbol argumentType)
        {
            parameterType = parameterType.GetUnderlyingType();
            argumentType = argumentType.GetUnderlyingType();

            switch (parameterType)
            {
                case TypeParameterSymbol typeParameter:
                    // Swizzles such as "color.r" have the type float1 here, but they are scalars.
                    if (argumentType is IntrinsicVectorTypeSymbol singleValue && singleValue.NumComponents == 1)
                        argumentType = IntrinsicTypes.GetScalarType(singleValue.ScalarType);
                    Set(typeParameter, TemplateArgument.FromType(argumentType));
                    break;

                case DependentTypeSymbol dependentType:
                    DeduceDependentType(dependentType, argumentType);
                    break;

                case ArraySymbol array when argumentType is ArraySymbol argumentArray:
                    Deduce(array.ValueType, argumentArray.ValueType);
                    if (array.DependentDimension != null)
                    {
                        if (argumentArray.DependentDimension != null)
                            Deduce(array.DependentDimension, argumentArray.DependentDimension);
                        else if (argumentArray.Dimension != null)
                            Deduce(array.DependentDimension, TemplateArgument.FromValue(argumentArray.Dimension.Value));
                    }
                    break;

                case IntrinsicObjectTypeSymbol objectType when objectType.ValueType != null:
                    if (argumentType is IntrinsicObjectTypeSymbol argumentObjectType
                        && argumentObjectType.ValueType != null
                        && argumentObjectType.PredefinedType == objectType.PredefinedType)
                        Deduce(objectType.ValueType, argumentObjectType.ValueType);
                    break;

                case StructSymbol structType when structType.Template != null:
                    for (var type = argumentType as StructSymbol; type != null; type = type.BaseType)
                    {
                        if (!ReferenceEquals(type.Template, structType.Template))
                            continue;
                        var arguments = type.TemplateArgumentsOrParameters;
                        var parameters = structType.TemplateArgumentsOrParameters;
                        for (var i = 0; i < parameters.Length && i < arguments.Length; i++)
                            Deduce(parameters[i], arguments[i]);
                        break;
                    }
                    break;
            }
        }

        private void DeduceDependentType(DependentTypeSymbol parameterType, TypeSymbol argumentType)
        {
            var arguments = ImmutableArray<TemplateArgument>.Empty;
            switch (argumentType)
            {
                case IntrinsicVectorTypeSymbol vector when parameterType.DependentKind == DependentTypeKind.Vector:
                    arguments = ImmutableArray.Create(
                        TemplateArgument.FromType(IntrinsicTypes.GetScalarType(vector.ScalarType)),
                        TemplateArgument.FromValue(vector.NumComponents));
                    break;

                case IntrinsicMatrixTypeSymbol matrix when parameterType.DependentKind == DependentTypeKind.Matrix:
                    arguments = ImmutableArray.Create(
                        TemplateArgument.FromType(IntrinsicTypes.GetScalarType(matrix.ScalarType)),
                        TemplateArgument.FromValue(matrix.Rows),
                        TemplateArgument.FromValue(matrix.Cols));
                    break;

                case DependentTypeSymbol dependentType when parameterType.DependentKind == dependentType.DependentKind && dependentType.DependentKind != DependentTypeKind.Member:
                    arguments = dependentType.Arguments;
                    break;
            }

            for (var i = 0; i < arguments.Length && i < parameterType.Arguments.Length; i++)
                Deduce(parameterType.Arguments[i], arguments[i]);
        }

        private void Deduce(TemplateArgument parameter, TemplateArgument argument)
        {
            if (parameter.Type != null && argument.Type != null)
                Deduce(parameter.Type, argument.Type);
            else if (parameter.ValueParameter != null && argument.Type == null)
                Set(parameter.ValueParameter, argument);
        }

        private TemplateArgument Get(ITemplateParameterSymbol parameter)
        {
            _map.TryGetArgument((Symbol) parameter, out var result);
            return result;
        }

        private void Set(ITemplateParameterSymbol parameter, TemplateArgument argument)
        {
            var index = _parameters.IndexOf(parameter);
            if (index < _explicitArgumentCount)
                return;

            var current = Get(parameter);
            if (current == null)
            {
                _map.Set(parameter, argument);
                return;
            }

            if (current.Equals(argument))
                return;

            if (current.Type == null || argument.Type == null)
            {
                _failed |= current.Value != null && argument.Value != null;
                return;
            }

            // Compilers don't allow "Max(1, 2.0)", but a clear type is more useful here than an error.
            if (current.Type.IsDependent() || argument.Type.IsDependent())
                _map.Set(parameter, TemplateArgument.FromType(TypeFacts.Dependent));
            else if (current.Type is IntrinsicNumericTypeSymbol left && argument.Type is IntrinsicNumericTypeSymbol right)
                _map.Set(parameter, TemplateArgument.FromType(GetWiderType(left, right)));
            else
                _failed = true;
        }

        private static TypeSymbol GetWiderType(IntrinsicNumericTypeSymbol left, IntrinsicNumericTypeSymbol right)
        {
            var scalarType = GetRank(right.ScalarType) > GetRank(left.ScalarType) ? right.ScalarType : left.ScalarType;
            var shape = right.GetNumElements() > left.GetNumElements() ? right : left;
            return shape.GetNumericTypeWithScalarType(scalarType);
        }

        private static int GetRank(ScalarType type)
        {
            switch (type)
            {
                case ScalarType.Bool:
                    return 0;
                case ScalarType.Min12Int:
                    return 1;
                case ScalarType.Min16Int:
                case ScalarType.Int16_t:
                    return 2;
                case ScalarType.Min16Uint:
                case ScalarType.Uint16_t:
                    return 3;
                case ScalarType.Int:
                    return 4;
                case ScalarType.Uint:
                    return 5;
                case ScalarType.Int64_t:
                    return 6;
                case ScalarType.Uint64_t:
                    return 7;
                case ScalarType.Min10Float:
                    return 8;
                case ScalarType.Min16Float:
                    return 9;
                case ScalarType.Half:
                case ScalarType.Float16_t:
                    return 10;
                case ScalarType.Float:
                    return 11;
                default:
                    return 12;
            }
        }
    }
}

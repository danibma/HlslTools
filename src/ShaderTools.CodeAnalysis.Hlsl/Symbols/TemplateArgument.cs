using System;
using ShaderTools.CodeAnalysis.Hlsl.Binding;
using ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes;
using ShaderTools.CodeAnalysis.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    /// <summary>
    /// A type or a value that is passed to a template. A value isn't always known,
    /// for example if it depends on the parameter of another template.
    /// </summary>
    internal sealed class TemplateArgument
    {
        public static readonly TemplateArgument UnknownValue = new TemplateArgument(null, null, null, null, "<dependent>");

        private readonly BoundExpression _expression;
        private readonly Func<VariableSymbol, long?> _getConstant;

        private TemplateArgument(TypeSymbol type, long? value, BoundExpression expression, Func<VariableSymbol, long?> getConstant, string name)
        {
            Type = type;
            Value = value;
            _expression = expression;
            _getConstant = getConstant;
            Name = name;
        }

        public static TemplateArgument FromType(TypeSymbol type)
        {
            type = type.GetUnderlyingType();
            return new TemplateArgument(type, null, null, null, type.Name);
        }

        public static TemplateArgument FromValue(long value)
        {
            return new TemplateArgument(null, value, null, null, value.ToString());
        }

        public static TemplateArgument FromParameter(ITemplateParameterSymbol parameter)
        {
            return parameter is TypeParameterSymbol typeParameter
                ? FromType(typeParameter)
                : FromExpression(new BoundVariableExpression((VariableSymbol) parameter), null, parameter.Name);
        }

        public static TemplateArgument FromExpression(BoundExpression expression, Func<VariableSymbol, long?> getConstant, string text)
        {
            var value = ConstantEvaluator.Evaluate(expression, getConstant);
            return value != null
                ? new TemplateArgument(null, value, null, null, text)
                : new TemplateArgument(null, null, expression, getConstant, text);
        }

        /// <summary>
        /// Null if this is a value.
        /// </summary>
        public TypeSymbol Type { get; }

        /// <summary>
        /// Null if this is a type, or if the value isn't known.
        /// </summary>
        public long? Value { get; }

        public string Name { get; }

        public TemplateValueParameterSymbol ValueParameter =>
            (_expression as BoundVariableExpression)?.Symbol as TemplateValueParameterSymbol;

        public bool IsDependent => Type != null ? Type.IsDependent() : Value == null;

        public TemplateArgument Substitute(TemplateMap map)
        {
            if (Type != null)
            {
                var type = Type.Substitute(map);
                return ReferenceEquals(type, Type) ? this : FromType(type);
            }

            if (_expression == null)
                return this;

            if (ValueParameter != null)
                return map.TryGetArgument(ValueParameter, out var argument) && argument.Type == null ? argument : this;

            var usesParameters = false;
            var value = ConstantEvaluator.Evaluate(_expression, x =>
            {
                if (!map.TryGetArgument(x, out var parameterArgument))
                    return _getConstant?.Invoke(x);
                usesParameters = true;
                return parameterArgument.Value;
            });

            if (value != null)
                return FromValue(value.Value);

            return usesParameters ? UnknownValue : this;
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(this, obj))
                return true;
            if (!(obj is TemplateArgument other) || (Type == null) != (other.Type == null))
                return false;
            if (Type != null)
                return Type.Equals(other.Type);
            if (Value != null || other.Value != null)
                return Value == other.Value;
            return ReferenceEquals(ValueParameter, other.ValueParameter) && Name == other.Name;
        }

        public override int GetHashCode()
        {
            // The hash codes of equal types can be different, so don't use them.
            return Type != null ? 0 : Value?.GetHashCode() ?? 1;
        }

        public override string ToString() => Name;
    }
}

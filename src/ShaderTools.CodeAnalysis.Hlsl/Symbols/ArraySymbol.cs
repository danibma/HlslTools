using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using ShaderTools.CodeAnalysis.Symbols;
using ShaderTools.CodeAnalysis.Syntax;
using ShaderTools.CodeAnalysis.Text;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    public sealed class ArraySymbol : TypeSymbol
    {
        public TypeSymbol ValueType { get; }
        public int? Dimension { get; }

        public override SyntaxTreeBase SourceTree => null;
        public override ImmutableArray<SourceRange> Locations => ImmutableArray<SourceRange>.Empty;
        public override ImmutableArray<SyntaxNodeBase> DeclaringSyntaxNodes => ImmutableArray<SyntaxNodeBase>.Empty;

        /// <summary>
        /// Set if the dimension isn't known until the arguments of a template are known.
        /// </summary>
        internal TemplateArgument DependentDimension { get; }

        internal static ArraySymbol Create(TypeSymbol valueType, int? dimension, TemplateArgument dependentDimension)
        {
            if (dependentDimension == null)
                return new ArraySymbol(valueType, dimension);

            return dependentDimension.Value >= 0 && dependentDimension.Value <= int.MaxValue
                ? new ArraySymbol(valueType, (int) dependentDimension.Value)
                : new ArraySymbol(valueType, null, dependentDimension);
        }

        internal ArraySymbol(TypeSymbol valueType, int? dimension, TemplateArgument dependentDimension = null)
            : base(SymbolKind.Array, $"{valueType.FullName}[{dimension?.ToString() ?? dependentDimension?.Name ?? string.Empty}]", "Array of " + valueType.Name, null)
        {
            foreach (var member in CreateArrayMembers(this, valueType))
                AddMember(member);

            ValueType = valueType;
            Dimension = dimension;
            DependentDimension = dependentDimension;
        }

        private static IEnumerable<Symbol> CreateArrayMembers(TypeSymbol parent, TypeSymbol valueType)
        {
            yield return new IndexerSymbol("[]", string.Empty, parent, IntrinsicTypes.Uint, valueType);
        }

        private bool Equals(ArraySymbol other)
        {
            return base.Equals(other) 
                && Equals(ValueType, other.ValueType) 
                && Dimension == other.Dimension
                && Equals(DependentDimension, other.DependentDimension);
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            return obj is ArraySymbol && Equals((ArraySymbol) obj);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hashCode = base.GetHashCode();
                hashCode = (hashCode * 397) ^ ValueType.GetHashCode();
                hashCode = (hashCode * 397) ^ Dimension.GetHashCode();
                return hashCode;
            }
        }
    }
}
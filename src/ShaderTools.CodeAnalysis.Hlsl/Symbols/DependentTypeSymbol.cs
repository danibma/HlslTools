using System;
using System.Collections.Immutable;
using System.Linq;
using ShaderTools.CodeAnalysis.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    /// <summary>
    /// A type that isn't known until the arguments of a template are known, such as "vector&lt;T, 3>" or "T::Type".
    /// </summary>
    internal sealed class DependentTypeSymbol : IntrinsicTypeSymbol
    {
        private readonly Func<ImmutableArray<TemplateArgument>, TypeSymbol> _create;

        public DependentTypeSymbol(string name, DependentTypeKind kind, ImmutableArray<TemplateArgument> arguments, Func<ImmutableArray<TemplateArgument>, TypeSymbol> create)
            : base(SymbolKind.TypeParameter, name, string.Empty)
        {
            DependentKind = kind;
            Arguments = arguments;
            _create = create;
        }

        public DependentTypeKind DependentKind { get; }
        public ImmutableArray<TemplateArgument> Arguments { get; }

        public TypeSymbol Substitute(TemplateMap map)
        {
            var arguments = Arguments.Select(x => x.Substitute(map)).ToImmutableArray();
            return arguments.SequenceEqual(Arguments) ? this : _create(arguments);
        }

        public override bool Equals(object obj)
        {
            return ReferenceEquals(this, obj)
                || (obj is DependentTypeSymbol other
                    && DependentKind != DependentTypeKind.Unknown
                    && DependentKind == other.DependentKind
                    && Name == other.Name
                    && Arguments.SequenceEqual(other.Arguments));
        }

        public override int GetHashCode() => Name.GetHashCode();
    }

    internal enum DependentTypeKind
    {
        Unknown,
        Vector,
        Matrix,
        Member
    }
}

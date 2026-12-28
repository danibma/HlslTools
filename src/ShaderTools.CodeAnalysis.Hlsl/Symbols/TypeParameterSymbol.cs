using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Symbols;
using ShaderTools.CodeAnalysis.Syntax;
using ShaderTools.CodeAnalysis.Text;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    /// <summary>
    /// The "T" in "template&lt;typename T>".
    /// </summary>
    public sealed class TypeParameterSymbol : TypeSymbol, ITemplateParameterSymbol
    {
        internal TypeParameterSymbol(string name, string documentation)
            : base(SymbolKind.TypeParameter, name, documentation, null)
        {
        }

        internal TypeParameterSymbol(TemplateParameterSyntax syntax)
            : this(syntax.Name?.Text ?? string.Empty, string.Empty)
        {
            SourceTree = syntax.SyntaxTree;
            Locations = ImmutableArray.Create((syntax.Name ?? syntax.TypeKeyword).SourceRange);
            DeclaringSyntaxNodes = ImmutableArray.Create((SyntaxNodeBase) syntax);
        }

        TemplateArgument ITemplateParameterSymbol.Default { get; set; }

        public override SyntaxTreeBase SourceTree { get; }
        public override ImmutableArray<SourceRange> Locations { get; } = ImmutableArray<SourceRange>.Empty;
        public override ImmutableArray<SyntaxNodeBase> DeclaringSyntaxNodes { get; } = ImmutableArray<SyntaxNodeBase>.Empty;

        // Type parameters of different templates often have the same name.
        public override bool Equals(object obj) => ReferenceEquals(this, obj);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
    }
}

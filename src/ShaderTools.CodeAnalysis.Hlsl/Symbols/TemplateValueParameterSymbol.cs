using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Syntax;
using ShaderTools.CodeAnalysis.Text;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    /// <summary>
    /// The "N" in "template&lt;int N>".
    /// </summary>
    internal sealed class TemplateValueParameterSymbol : ParameterSymbol, ITemplateParameterSymbol
    {
        internal TemplateValueParameterSymbol(TemplateParameterSyntax syntax, TypeSymbol valueType)
            : base(syntax.Name?.Text ?? string.Empty, string.Empty, null, valueType)
        {
            SourceTree = syntax.SyntaxTree;
            Locations = ImmutableArray.Create(syntax.Name?.SourceRange ?? syntax.Type.SourceRange);
            DeclaringSyntaxNodes = ImmutableArray.Create((SyntaxNodeBase) syntax);
        }

        public TemplateArgument Default { get; set; }

        public override SyntaxTreeBase SourceTree { get; }
        public override ImmutableArray<SourceRange> Locations { get; }
        public override ImmutableArray<SyntaxNodeBase> DeclaringSyntaxNodes { get; }

        public override bool Equals(object obj) => ReferenceEquals(this, obj);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);
    }
}

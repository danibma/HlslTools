using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes
{
    internal sealed class BoundTemplateParameter : BoundNode
    {
        public Symbol Symbol { get; }

        public BoundTemplateParameter(Symbol symbol)
            : base(BoundNodeKind.TemplateParameter)
        {
            Symbol = symbol;
        }
    }
}

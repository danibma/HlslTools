using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes
{
    internal sealed class BoundErrorExpression : BoundExpression
    {
        public BoundErrorExpression(TypeSymbol type = null)
            : base(BoundNodeKind.ErrorExpression)
        {
            Type = type ?? TypeFacts.Unknown;
        }

        public override TypeSymbol Type { get; }
    }
}
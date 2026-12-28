using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes
{
    internal sealed class BoundSizeofExpression : BoundExpression
    {
        /// <summary>
        /// A type or an expression.
        /// </summary>
        public BoundExpression Operand { get; }

        public override TypeSymbol Type => IntrinsicTypes.Uint;

        public BoundSizeofExpression(BoundExpression operand)
            : base(BoundNodeKind.SizeofExpression)
        {
            Operand = operand;
        }
    }
}

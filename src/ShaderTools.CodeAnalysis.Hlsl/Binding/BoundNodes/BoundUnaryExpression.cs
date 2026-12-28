using ShaderTools.CodeAnalysis.Hlsl.Binding.Signatures;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes
{
    internal sealed class BoundUnaryExpression : BoundExpression
    {
        public UnaryOperatorKind OperatorKind { get; }
        public BoundExpression Expression { get; }
        public OverloadResolutionResult<UnaryOperatorSignature> Result { get; }

        private readonly TypeSymbol _dependentType;

        public override TypeSymbol Type => _dependentType ?? (Result.Selected == null ? TypeFacts.Unknown : Result.Selected.Signature.ReturnType);

        public BoundUnaryExpression(UnaryOperatorKind operatorKind, BoundExpression expression, OverloadResolutionResult<UnaryOperatorSignature> result, TypeSymbol dependentType = null)
            : base(BoundNodeKind.UnaryExpression)
        {
            OperatorKind = operatorKind;
            Expression = expression;
            Result = result;
            _dependentType = dependentType;
        }
    }
}
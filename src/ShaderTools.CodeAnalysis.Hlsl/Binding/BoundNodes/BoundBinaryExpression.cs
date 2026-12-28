using ShaderTools.CodeAnalysis.Hlsl.Binding.Signatures;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes
{
    internal sealed class BoundBinaryExpression : BoundExpression
    {
        public BinaryOperatorKind OperatorKind { get; }
        public BoundExpression Left { get; }
        public BoundExpression Right { get; }
        public OverloadResolutionResult<BinaryOperatorSignature> Result { get; }

        private readonly TypeSymbol _dependentType;

        public override TypeSymbol Type => _dependentType ?? (Result.Selected == null ? TypeFacts.Unknown : Result.Selected.Signature.ReturnType);

        public BoundBinaryExpression(BinaryOperatorKind operatorKind, BoundExpression left, BoundExpression right, OverloadResolutionResult<BinaryOperatorSignature> result, TypeSymbol dependentType = null)
            : base(BoundNodeKind.BinaryExpression)
        {
            OperatorKind = operatorKind;
            Left = left;
            Right = right;
            Result = result;
            _dependentType = dependentType;
        }
    }
}
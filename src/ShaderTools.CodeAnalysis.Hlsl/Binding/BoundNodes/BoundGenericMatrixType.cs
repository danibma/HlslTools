using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes
{
    internal sealed class BoundGenericMatrixType : BoundType
    {
        public BoundType ScalarType { get; }

        public BoundGenericMatrixType(TypeSymbol matrixSymbol, BoundType scalarType)
            : base(BoundNodeKind.IntrinsicGenericMatrixType, matrixSymbol)
        {
            ScalarType = scalarType;
        }
    }
}
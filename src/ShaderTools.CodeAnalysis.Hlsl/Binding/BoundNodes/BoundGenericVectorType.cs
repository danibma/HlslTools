using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes
{
    internal sealed class BoundGenericVectorType : BoundType
    {
        public BoundType ScalarType { get; }

        public BoundGenericVectorType(TypeSymbol vectorSymbol, BoundType scalarType)
            : base(BoundNodeKind.IntrinsicGenericVectorType, vectorSymbol)
        {
            ScalarType = scalarType;
        }
    }
}
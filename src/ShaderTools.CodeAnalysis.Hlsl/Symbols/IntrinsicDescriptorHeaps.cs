using System.Collections.Immutable;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    /// <summary>
    /// The Shader Model 6.6 <c>ResourceDescriptorHeap</c> and <c>SamplerDescriptorHeap</c> globals.
    /// Indexing them gives an untyped element, which is implicitly convertible to any resource or
    /// sampler type respectively - see <see cref="TypeFacts.HasImplicitConversionTo"/>.
    /// The types themselves can't be named in HLSL, so they aren't in <see cref="IntrinsicTypes.AllTypes"/>.
    /// </summary>
    internal static class IntrinsicDescriptorHeaps
    {
        public static readonly ImmutableArray<VariableSymbol> AllHeaps = ImmutableArray.Create(
            CreateHeap(
                "ResourceDescriptorHeap",
                "The currently bound CBV/SRV/UAV descriptor heap. Index it to get a resource, e.g. Texture2D<float4> t = ResourceDescriptorHeap[index]. (Requires shader model 6.6.)",
                PredefinedObjectType.ResourceDescriptorHeap,
                PredefinedObjectType.ResourceDescriptorHeapElement),
            CreateHeap(
                "SamplerDescriptorHeap",
                "The currently bound sampler descriptor heap. Index it to get a sampler, e.g. SamplerState s = SamplerDescriptorHeap[index]. (Requires shader model 6.6.)",
                PredefinedObjectType.SamplerDescriptorHeap,
                PredefinedObjectType.SamplerDescriptorHeapElement));

        private static VariableSymbol CreateHeap(string name, string documentation, PredefinedObjectType heapKind, PredefinedObjectType elementKind)
        {
            var elementType = new IntrinsicObjectTypeSymbol(name + "Element", "An untyped descriptor heap element.", elementKind);

            var heapType = new IntrinsicObjectTypeSymbol(name, documentation, heapKind);
            heapType.AddMember(new IndexerSymbol("[]", "Gets the descriptor at the specified index.", heapType, IntrinsicTypes.Uint, elementType));

            return new VariableSymbol(SymbolKind.Variable, name, documentation, null, heapType);
        }
    }
}

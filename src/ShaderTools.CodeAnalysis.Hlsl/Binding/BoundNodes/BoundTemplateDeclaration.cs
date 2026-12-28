using System.Collections.Immutable;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes
{
    internal sealed class BoundTemplateDeclaration : BoundNode
    {
        public ImmutableArray<BoundTemplateParameter> Parameters { get; }
        public BoundNode Declaration { get; }

        public BoundTemplateDeclaration(ImmutableArray<BoundTemplateParameter> parameters, BoundNode declaration)
            : base(BoundNodeKind.TemplateDeclaration)
        {
            Parameters = parameters;
            Declaration = declaration;
        }
    }
}

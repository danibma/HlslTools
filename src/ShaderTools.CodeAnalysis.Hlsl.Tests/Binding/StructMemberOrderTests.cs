using System.Linq;
using ShaderTools.CodeAnalysis.Hlsl.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Syntax;
using Xunit;

namespace ShaderTools.CodeAnalysis.Hlsl.Tests.Binding
{
    public class StructMemberOrderTests
    {
        [Fact]
        public void MethodCanUseMembersDeclaredAfterIt()
        {
            DiagnosticTestUtility.AssertNoDiagnostics(@"
struct Light
{
    float3 GetColor() { return GetScale() * color; }
    float GetScale() { return intensity; }

    float3 color;
    float intensity;
};");
        }

        [Fact]
        public void MethodCannotUseUnknownMember()
        {
            DiagnosticTestUtility.AssertDiagnostics(@"
struct Light
{
    float GetScale() { return missing; }
    float intensity;
};", DiagnosticId.UndeclaredVariable);
        }

        [Fact]
        public void MembersKeepTheirSourceOrder()
        {
            var semanticModel = DiagnosticTestUtility.GetSemanticModel("struct S { float A() { return b; } float b; float C(); };");
            var syntax = ((SyntaxNode) semanticModel.SyntaxTree.Root).DescendantNodes().OfType<StructTypeSyntax>().Single();

            Assert.Equal(new[] { "A", "b", "C" }, semanticModel.GetDeclaredSymbol(syntax).Members.Select(x => x.Name));
        }
    }
}

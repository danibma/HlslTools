using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.Text;
using ShaderTools.CodeAnalysis.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Symbols.Markup;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Symbols;
using ShaderTools.CodeAnalysis.Symbols.Markup;
using Xunit;

namespace ShaderTools.CodeAnalysis.Hlsl.Tests.Binding
{
    public class DescriptorHeapTests
    {
        private static List<Diagnostic> GetErrors(string statements)
        {
            var code = @"
struct Data { float4 color; uint next; };

float4 SampleIt(Texture2D<float4> t, SamplerState s) { return t.SampleLevel(s, float2(0, 0), 0); }

float4 main(uint index : INDEX) : SV_Target
{
    " + statements + @"
}";
            var syntaxTree = SyntaxFactory.ParseSyntaxTree(SourceText.From(code));
            Assert.Equal(code, syntaxTree.Root.ToFullString());

            var semanticModel = new CodeAnalysis.Hlsl.Compilation.Compilation(syntaxTree).GetSemanticModel();
            return syntaxTree.GetDiagnostics()
                .Concat(semanticModel.GetDiagnostics())
                .Where(x => x.Severity == DiagnosticSeverity.Error)
                .ToList();
        }

        [Theory]
        [InlineData("Texture2D<float4> t = ResourceDescriptorHeap[index]; return t.Load(int3(0, 0, 0));")]
        [InlineData("Texture2D t = ResourceDescriptorHeap[0]; return t.Load(int3(0, 0, 0));")]
        [InlineData("Texture2D t = ResourceDescriptorHeap[NonUniformResourceIndex(index)]; return t.Load(int3(0, 0, 0));")]
        [InlineData("RWTexture2D<float4> t = ResourceDescriptorHeap[index + 1]; t[uint2(0, 0)] = 1; return 0;")]
        [InlineData("StructuredBuffer<Data> b = ResourceDescriptorHeap[index]; return b[0].color;")]
        [InlineData("ConstantBuffer<Data> c = ResourceDescriptorHeap[index]; return c.color;")]
        [InlineData("ByteAddressBuffer b = ResourceDescriptorHeap[index]; return b.Load<Data>(0).color;")]
        [InlineData("RaytracingAccelerationStructure a = ResourceDescriptorHeap[index]; return 0;")]
        [InlineData("SamplerState s = SamplerDescriptorHeap[index]; return 0;")]
        [InlineData("SamplerComparisonState s = SamplerDescriptorHeap[index]; return 0;")]
        [InlineData("return ((Texture2D<float4>) ResourceDescriptorHeap[index]).Load(int3(0, 0, 0));")]
        [InlineData("return SampleIt(ResourceDescriptorHeap[index], SamplerDescriptorHeap[0]);")]
        public void AllowsValidUsage(string statements)
        {
            Assert.Empty(GetErrors(statements));
        }

        [Theory]
        [InlineData("return SampleIt(SamplerDescriptorHeap[0], ResourceDescriptorHeap[index]);")]
        [InlineData("SamplerState s = (SamplerState) ResourceDescriptorHeap[index]; return 0;")]
        [InlineData("Texture2D t = (Texture2D) SamplerDescriptorHeap[index]; return 0;")]
        [InlineData("return (float4) ResourceDescriptorHeap[index];")]
        [InlineData("return ResourceDescriptorHeap[index].Load(int3(0, 0, 0));")]
        public void ReportsInvalidUsage(string statements)
        {
            Assert.NotEmpty(GetErrors(statements));
        }

        [Theory]
        [InlineData("ResourceDescriptorHeap")]
        [InlineData("SamplerDescriptorHeap")]
        public void HeapHasSymbolAndMarkup(string name)
        {
            var code = "void main() { (" + name + "[0]); }";
            var syntaxTree = SyntaxFactory.ParseSyntaxTree(SourceText.From(code));
            var semanticModel = new CodeAnalysis.Hlsl.Compilation.Compilation(syntaxTree).GetSemanticModel();

            var function = (FunctionDefinitionSyntax) syntaxTree.Root.ChildNodes.First();
            var parenthesized = (ParenthesizedExpressionSyntax) ((ExpressionStatementSyntax) function.Body.Statements[0]).Expression;
            var elementAccess = (ElementAccessExpressionSyntax) parenthesized.Expression;
            var symbol = semanticModel.GetSymbol(elementAccess.Expression);

            Assert.NotNull(symbol);
            Assert.Equal(name, symbol.Name);
            Assert.Contains(name, symbol.ToMarkup(SymbolDisplayFormat.QuickInfo).ToString());
        }
    }
}

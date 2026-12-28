using ShaderTools.CodeAnalysis.Hlsl.Diagnostics;
using Xunit;

namespace ShaderTools.CodeAnalysis.Hlsl.Tests.Binding
{
    public class SelectTests
    {
        [Theory]
        [InlineData("bool c, float a, float b", "float")]
        [InlineData("bool3 c, float3 a, float3 b", "float3")]
        [InlineData("bool2 c, uint2 a, uint2 b", "uint2")]
        [InlineData("bool3x3 c, float3x3 a, float3x3 b", "float3x3")]
        public void SelectReturnsTypeOfValues(string parameters, string expectedType)
        {
            var code = $"void main({parameters}) {{ {expectedType} result = select(c, a, b); }}";

            DiagnosticTestUtility.AssertNoDiagnostics(code);
            DiagnosticTestUtility.AssertResultType(code, expectedType);
        }

        [Fact]
        public void SelectAcceptsComparisonAsCondition()
        {
            DiagnosticTestUtility.AssertNoDiagnostics("float3 main(float3 a, float3 b) : SV_Target { return select(a > b, a, b); }");
        }

        [Fact]
        public void SelectNeedsThreeArguments()
        {
            DiagnosticTestUtility.AssertDiagnostics(
                "float3 main(float3 a) : SV_Target { return select(a > 0, a); }",
                DiagnosticId.FunctionOverloadResolutionFailure);
        }
    }
}

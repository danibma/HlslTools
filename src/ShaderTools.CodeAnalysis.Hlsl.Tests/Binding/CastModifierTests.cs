using Xunit;

namespace ShaderTools.CodeAnalysis.Hlsl.Tests.Binding
{
    public class CastModifierTests
    {
        [Theory]
        [InlineData("(const float4) v", "float4")]
        [InlineData("(row_major float4x4) m", "float4x4")]
        [InlineData("(const row_major float4x4) m", "float4x4")]
        public void CastCanHaveModifiers(string expression, string expectedType)
        {
            var code = $"void main(float4 v, float4x4 m) {{ {expectedType} result = {expression}; }}";

            DiagnosticTestUtility.AssertNoDiagnostics(code);
            DiagnosticTestUtility.AssertResultType(code, expectedType);
        }

        [Fact]
        public void CastToStructCanHaveModifiers()
        {
            DiagnosticTestUtility.AssertNoDiagnostics("struct S { float a; }; void main() { S s = (const S) 0; }");
        }
    }
}

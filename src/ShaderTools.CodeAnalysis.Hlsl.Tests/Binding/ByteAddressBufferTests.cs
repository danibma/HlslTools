using Xunit;

namespace ShaderTools.CodeAnalysis.Hlsl.Tests.Binding
{
    public class ByteAddressBufferTests
    {
        [Theory]
        [InlineData("buf.Load(0)", "uint")]
        [InlineData("buf.Load(0, status)", "uint")]
        [InlineData("buf.Load4(0)", "uint4")]
        [InlineData("buf.Load<int>(0)", "int")]
        [InlineData("buf.Load<float4>(0)", "float4")]
        [InlineData("buf.Load<float4>(0, status)", "float4")]
        [InlineData("buf.Load<Data>(0)", "struct Data")]
        [InlineData("buf.Load<Data>(0).y", "float")]
        [InlineData("buf.Load<Data[2]>(0)[1].y", "float")]
        [InlineData("buf.Load<float3[2][3]>(0)[1][2]", "float3")]
        [InlineData("i < sizeof(Data[2]) && sizeof(values[i]) > (i)", "bool")]
        [InlineData("values[0] < values[1] && values[1] > (i)", "bool")]
        [InlineData("buf.Load<Data>(i * sizeof(Data))", "struct Data")]
        [InlineData("buf.Load<vector<float, 3> >(0)", "float3")]
        [InlineData("i < buf.Load<uint>(0) && buf.Load<float4>(16).x < 1.0", "bool1")]
        public void Load(string expression, string expectedType)
        {
            foreach (var type in new[] { "ByteAddressBuffer", "RWByteAddressBuffer" })
            {
                var code = @"
struct Data { int x; float y; };
" + type + @" buf;
void main()
{
    uint status; uint i = 0; uint values[2] = { 1, 2 };
    Data result = " + expression + @";
}";
                DiagnosticTestUtility.AssertNoDiagnostics(code);
                DiagnosticTestUtility.AssertResultType(code, expectedType);
            }
        }

        [Theory]
        [InlineData("buf.Store(0, 1u);")]
        [InlineData("buf.Store(0, data);")]
        [InlineData("buf.Store<Data>(0, data);")]
        [InlineData("buf.Store<float4>(16, float4(1, 2, 3, 4));")]
        [InlineData("buf.Store4(16, uint4(1, 2, 3, 4));")]
        public void Store(string statement)
        {
            DiagnosticTestUtility.AssertNoDiagnostics(@"
struct Data { int x; float y; };
RWByteAddressBuffer buf;
void main()
{
    Data data = (Data) 0;
    " + statement + @"
}");
        }
    }
}

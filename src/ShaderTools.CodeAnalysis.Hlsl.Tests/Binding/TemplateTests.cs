using ShaderTools.CodeAnalysis.Hlsl.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using Xunit;

namespace ShaderTools.CodeAnalysis.Hlsl.Tests.Binding
{
    public class TemplateTests
    {
        private const string Declarations = @"
template<typename T>
T Max(T a, T b)
{
    return a > b ? a : b;
}

template<typename T, typename U>
U Second(T a, U b) { return b; }

template<typename To, typename From>
To Convert(From value) { return (To) value; }

template<typename T, int N>
T Sum(vector<T, N> v)
{
    T r = v[0];
    for (int i = 1; i < N; i++)
        r += v[i];
    return r;
}

template<typename T, int N>
T First(T values[N]) { return values[0]; }

template<typename T, uint Rows, uint Cols>
vector<T, Cols> Row(matrix<T, Rows, Cols> m) { return m[0]; }

template<typename T>
struct Box
{
    typedef T Type;

    T value;
    T values[4];

    T Get() { return value; }
    void Set(T v) { value = v; }
    Box<T> Clone() { Box<T> r; r.value = value; return r; }
    Box Self() { return Clone(); }

    template<typename U>
    U As() { return (U) value; }

    static Box<T> Create(T v) { Box<T> r; r.Set(v); return r; }
};

template<typename T, int N = 3, typename U = T>
struct Many
{
    vector<T, N> v;
    U u;
    float data[N * 2];
    static const int Count = N;
};

template<typename T>
struct Derived : Box<T>
{
    int extra;
    T GetTwice() { return Get() + value; }
};

template<typename T> struct Traits { static const bool IsFloat = false; typedef int Tag; T general; };
template<> struct Traits<float> { static const bool IsFloat = true; typedef float2 Tag; float special; };
template<typename T> struct Traits<Box<T> > { T boxed; };

struct Data { int x; float3 color; };
static const int Four = 4;
typedef Box<float4> Box4;
typedef float3 Color;
";

        private static string InFunction(string statements) => Declarations + @"
void main()
{
    float f = 1; float2 f2 = 1; float3 f3 = 1; float4x4 m = 0; int i = 0; uint u = 0;
    float array[5];
    " + statements + @"
}";

        [Theory]
        // Deduced arguments
        [InlineData("Max(f, f)", "float")]
        [InlineData("Max(f3, f3)", "float3")]
        [InlineData("Max(1, 2)", "int")]
        [InlineData("Max(1, 2.0)", "float")]
        [InlineData("Max(f3, 1.0)", "float3")]
        [InlineData("Max(f3.x, f3.y)", "float")]
        [InlineData("Second(f, f2)", "float2")]
        [InlineData("Convert<int>(f)", "int")]
        [InlineData("Sum(f3)", "float")]
        [InlineData("Sum(int2(1, 2))", "int")]
        [InlineData("First(array)", "float")]
        [InlineData("Row(m)", "float4")]
        // Explicit arguments
        [InlineData("Max<float>(f, f)", "float")]
        [InlineData("Max<float3>(f3, f3)", "float3")]
        [InlineData("Max<Color>(f3, f3).xy", "float2")]
        [InlineData("Max<vector<float, 2> >(f2, f2)", "float2")]
        [InlineData("Max<vector<float, 2>>(f2, f2)", "float2")]
        [InlineData("Convert<float4, Data>((Data) 0)", "float4")]
        [InlineData("Convert<Box<Box<float2>>>(f).value.value", "float2")]
        [InlineData("Sum<float, 3>(f3)", "float")]
        // Structs
        [InlineData("(Box<float4>) 0", "struct Box<float4>")]
        [InlineData("((Box<float4>) 0).value", "float4")]
        [InlineData("((Box<float4>) 0).value.xyz", "float3")]
        [InlineData("((Box<float2>) 0).values[1]", "float2")]
        [InlineData("((Box<Data>) 0).value.color", "float3")]
        [InlineData("((Box<Data>) 0).Get().color", "float3")]
        [InlineData("((Box<float2>) 0).Clone().value", "float2")]
        [InlineData("((Box<float2>) 0).Self().value", "float2")]
        [InlineData("((Box<float2>) 0).As<int>()", "int")]
        [InlineData("Box<float2>::Create(f2).value", "float2")]
        [InlineData("((Box4) 0).value", "float4")]
        [InlineData("((Box<float2>::Type) 0)", "float2")]
        [InlineData("((Box<Box<int>>) 0).value.value", "int")]
        [InlineData("((Derived<float3>) 0).value", "float3")]
        [InlineData("((Derived<float3>) 0).Get()", "float3")]
        [InlineData("((Derived<float3>) 0).GetTwice()", "float3")]
        // Default and value arguments
        [InlineData("((Many<float>) 0).v", "float3")]
        [InlineData("((Many<float>) 0).u", "float")]
        [InlineData("((Many<float, 2>) 0).v", "float2")]
        [InlineData("((Many<int, 1 + 1, Data>) 0).v", "int2")]
        [InlineData("((Many<int, Four>) 0).v", "int4")]
        [InlineData("((Many<int, (Four > 2) ? 2 : 3>) 0).v", "int2")]
        [InlineData("((Many<int, (Four >> 1)>) 0).v", "int2")]
        [InlineData("((Many<int, 2, Data>) 0).u.x", "int")]
        [InlineData("Many<float, 2>::Count", "int")]
        // Specializations
        [InlineData("((Traits<int>) 0).general", "int")]
        [InlineData("((Traits<float>) 0).special", "float")]
        [InlineData("((Traits<Box<int2> >) 0).boxed", "int2")]
        [InlineData("(Traits<float>::Tag) 0", "float2")]
        // Built-in types
        [InlineData("vector<float, 3>(1, 2, 3)", "float3")]
        [InlineData("sizeof(float4)", "uint")]
        [InlineData("sizeof(Box<float4>) * 2", "uint")]
        [InlineData("sizeof(f3)", "uint")]
        public void ResultType(string expression, string expectedType)
        {
            var code = InFunction("Data result = " + expression + ";");
            DiagnosticTestUtility.AssertNoDiagnostics(code);
            DiagnosticTestUtility.AssertResultType(code, expectedType);
        }

        [Theory]
        [InlineData("Max(f);", DiagnosticId.FunctionOverloadResolutionFailure)]
        [InlineData("Convert(f);", DiagnosticId.FunctionOverloadResolutionFailure)]
        [InlineData("Max<int, int>(1, 2);", DiagnosticId.FunctionOverloadResolutionFailure)]
        [InlineData("Max<Missing>(1, 2);", DiagnosticId.UndeclaredType)]
        [InlineData("Box<Missing> b;", DiagnosticId.UndeclaredType)]
        [InlineData("Box<int, int> b;", DiagnosticId.WrongTemplateArgumentCount)]
        [InlineData("Box b;", DiagnosticId.WrongTemplateArgumentCount)]
        [InlineData("Box<4> b;", DiagnosticId.InvalidTemplateArgument)]
        [InlineData("Many<float, float> b;", DiagnosticId.InvalidTemplateArgument)]
        [InlineData("Data<int> b;", DiagnosticId.NotATemplate)]
        [InlineData("Box<int> b; b.missing = 1;", DiagnosticId.UndeclaredField)]
        [InlineData("Box<int> b; b.Missing();", DiagnosticId.UndeclaredMethod)]
        [InlineData("Traits<float> t; t.general = 1;", DiagnosticId.UndeclaredField)]
        [InlineData("Box<int>::Missing x;", DiagnosticId.UndeclaredType)]
        public void ReportsErrors(string statements, DiagnosticId expected)
        {
            DiagnosticTestUtility.AssertDiagnostics(InFunction(statements), expected);
        }

        [Theory]
        // Things that can only be checked when the template is used.
        [InlineData("template<typename T> float F(T x) { return x.a.b + x.Method(1).c + x[0].d; }")]
        [InlineData("template<typename T> float F(T x) { return dot(x, x) + length(x.xyz - 1) + saturate(-x).r; }")]
        [InlineData("template<typename T> T F(T x) { T y = x * 2 + T(1); y += (T) 0; y.x++; return !y ? lerp(x, y, 0.5) : -y; }")]
        [InlineData("template<typename T> T F(T x) { return T(x.x, 0, 0); }")]
        [InlineData("template<typename T> float4 F(T x) { float4 r = float4(x.xyz, 1); return mul(r, (float4x4) x.m); }")]
        [InlineData("template<typename T> typename T::Type F(T x) { typename T::Type y = x.Get(); T::Run(y); return T::value + y; }")]
        [InlineData("template<typename T, int N> void F(inout T x[N]) { for (uint i = 0; i < N; ++i) x[i] = x[N - 1 - i]; }")]
        [InlineData("template<typename T> T F(StructuredBuffer<T> b, uint i) { T x = b[i]; return b.Load(i).member; }")]
        [InlineData("template<typename T> void F(RWStructuredBuffer<T> b, T x) { b[0] = x; b[0].y = 1; }")]
        [InlineData("template<typename T> T F(Texture2D<T> t, SamplerState s) { return t.Sample(s, 0.5) + t.SampleLevel(s, 0.5, 0) + t[uint2(0, 0)] + t.Gather(s, 0.5).x; }")]
        [InlineData("template<typename T> T F(Buffer<T> b) { return b[0]; }")]
        [InlineData("template<typename T> T F(ConstantBuffer<T> b) { b.x = 1; return (T) b; }")]
        [InlineData("template<typename T, int N> T F(vector<T, N> v) { vector<T, 3> w = v.xyz; matrix<T, N, N> m; return dot(v, v) + w.x + w.zy.x + m[0][1] + m[0].x; }")]
        [InlineData("template<typename T> T F(ByteAddressBuffer b, uint i) { return b.Load<T>(i * sizeof(T)); }")]
        [InlineData("template<typename T> void F(RWByteAddressBuffer b, uint i, T x) { b.Store<T>(i * sizeof(T), x); b.Store(i, x); }")]
        [InlineData("template<typename T> T F(T x) { return x; } template<typename T> T G(T x) { return F(x) + F<T>(x) + F<float>(1); }")]
        [InlineData("template<typename T> T F(T x) { if (x > 0 && x < 10 || x == 5) return F(x - 1); switch (x) { case 1: return x; } while (x < 3) x++; return x; }")]
        // Different kinds of declarations
        [InlineData("template<typename T> T F(T x); template<typename U> U F(U y) { return y; } float g() { return F(1.0); }")]
        [InlineData("template<class T> T F(T x) { return x; } float g() { return F(1.0); }")]
        [InlineData("template<typename> struct S { int x; }; template<int> struct V { int x; }; S<int> s; V<1> v;")]
        [InlineData("template<typename T> struct S; template<typename T> struct S { T x; }; float g(S<float> s) { return s.x; }")]
        [InlineData("template<typename T = float, int N = 2> struct S; template<typename T, int N> struct S { vector<T, N> x; }; float g(S<> s, S<int> t) { return s.x.y + t.x.y; }")]
        [InlineData("template<typename T> struct S; S<float> f(S<float> s); template<typename T> struct S { T x; }; float g(S<float> s) { return s.x; }")]
        [InlineData("template<typename T> struct S { T Get(); T x; }; template<typename T> T S<T>::Get() { return x; } float g(S<float> s) { return s.Get(); }")]
        [InlineData("template<typename T> struct S { T Get(T a); T x; }; template<typename U> U S<U>::Get(U b) { U r = x; return r + b; } float g(S<float> s) { return s.Get(1); }")]
        [InlineData("template<typename T> struct S { typedef T Type; Type Get(Type a); T x; }; template<typename T> typename S<T>::Type S<T>::Get(typename S<T>::Type b) { return b; } float g(S<float> s) { return s.Get(1); }")]
        [InlineData("template<typename T> struct S { template<typename U> U As(T a); T x; }; template<typename T> template<typename U> U S<T>::As(T a) { return (U) x; } int g(S<float> s) { return s.As<int>(1); }")]
        [InlineData("template<typename T> T F(T x) { return x; } template<> float F<float>(float x) { return x * 2; } template<> int F(int x) { return 1; } float g() { return F(1.0) + F(1); }")]
        [InlineData("template<typename T> T F(T x); template<> float F<float>(float x) { return x * 2; } float g() { return F(1.0); }")]
        [InlineData("template<typename T> struct S { T x; T Get() { return x; } }; template<> float S<float>::Get() { return x * 2; } float g(S<float> s) { return s.Get(); }")]
        [InlineData("template<typename T> struct S { T x; }; template<> struct S<int> { int y; int Get() { return y; } S Self() { S s; s.y = 1; return s; } }; int g(S<int> s) { return s.y + s.Self().y; }")]
        [InlineData("template<typename T, int N> struct S { T x; }; template<typename T> struct S<T, 2> { T y; }; float g(S<float, 1> a, S<float, 2> b) { return a.x + b.y; }")]
        [InlineData("template<int N> struct S { static const int v = N * S<N - 1>::v; }; template<> struct S<0> { static const int v = 1; }; int g() { return S<4>::v; }")]
        [InlineData("namespace N { template<typename T> struct S { T x; }; template<typename T> T F(T x) { return x; } } float g(N::S<float> s) { return s.x + N::F(1.0) + N::F<float>(1); }")]
        [InlineData("template<typename T> struct S { struct Inner { T a; }; Inner inner; T Get() { return inner.a; } }; float g(S<float> s) { return s.inner.a; }")]
        [InlineData("template<typename T> struct S { T x; T Get() { return x; } }; struct D : S<float> { float Twice() { return x + Get(); } };")]
        [InlineData("template<typename T> struct S : T { T Base() { T t; return t; } }; struct B { float x; }; float g(S<B> s) { return s.x; }")]
        [InlineData("template<typename T, typename U> struct Pair { T first; U second; }; Pair<int, Pair<float, float2>> p; StructuredBuffer<Pair<int, float>> b; float g() { return p.second.second.y + b[0].second; }")]
        [InlineData("template<typename T> struct S { T x; }; ConstantBuffer<S<float4>> cb; cbuffer C { S<float> s; }; float g() { return cb.x.y + s.x; }")]
        [InlineData("template<bool B, typename T, typename F> struct If { typedef T Type; }; template<typename T, typename F> struct If<false, T, F> { typedef F Type; }; float3 g() { If<false, float, float3>::Type x = 1; return x.xyz; }")]
        [InlineData("template<typename T> inline static T F(in T x, out T y) { y = x; return x; } float g() { float r; return F(1.0, r); }")]
        [InlineData("template<typename T> T F(T x) { return x; } template<typename T> T F(T x, T y) { return x + y; } float F(float x) { return x; } template<typename T, int N> T F(vector<T, N> x) { return x.x; } float g(float2 v) { return F(1.0) + F(1, 2) + F(v); }")]
        [InlineData("template<typename T> [numthreads(1, 1, 1)] void F() { } void g() { F<int>(); }")]
        [InlineData("#define TYPE float\n#define BOX(T) S<T>\ntemplate<typename T> struct S { T x; }; float g(BOX(TYPE) a, BOX(S<float>) b) { return a.x + b.x.x; }")]
        [InlineData("interface I { float Get(); }; template<typename T> struct S : I { float Get() { return 1; } T x; }; float g(S<int> s) { return s.x; }")]
        // Names that aren't templates
        [InlineData("typedef float3 Color; Color F(Color a) { Color b = a * 2; return b + Color(1, 1, 1); } float3 g(float3 x) { return F(x).xyz; }")]
        [InlineData("template<typename T> struct S { struct { T x; } inner; T y; }; float g(S<float> s) { return s.inner.x + s.y; }")]
        [InlineData("template<typename T> struct S { T x; }; float g(S<float[2]> s) { return s.x[1]; }")]
        [InlineData("template<typename T, int N> struct S { StructuredBuffer<T[N]> b; T Get() { return b[0][1]; } }; float g(S<float, 2> s) { return s.Get(); }")]
        [InlineData("template<int N> struct S : S<N - 1> { }; template<> struct S<0> { int x; }; int g(S<3> s) { return s.x; }")]
        public void ValidCodeHasNoErrors(string code)
        {
            DiagnosticTestUtility.AssertNoDiagnostics(code);
        }

        [Theory]
        [InlineData("bool r = i < u;")]
        [InlineData("bool r = i < u && u > (i);")]
        [InlineData("bool r = Data2(i < u, u > (i));")]
        [InlineData("float r = max(i < u ? 1 : 2, u > (i) ? 1 : 2);")]
        [InlineData("for (int j = 0; j < i; j++) { }")]
        [InlineData("int r = i < u ? u : i >> 2;")]
        [InlineData("bool r = d.x < d.y;")]
        [InlineData("bool r = d.x < i && i > (d.y);")]
        [InlineData("bool r = i < int(f);")]
        [InlineData("i << 1; u >>= 1;")]
        [InlineData("float r = array[i < 2 ? 0 : 1] > (1);")]
        [InlineData("i < u;")]
        public void LessThanIsNotATemplateArgumentList(string statement)
        {
            DiagnosticTestUtility.AssertNoDiagnostics(@"
struct D { int x; int y; };
bool Data2(bool a, bool b) { return a; }
void main()
{
    D d = (D) 0; int i = 0; uint u = 0; float f = 0; float array[2];
    " + statement + @"
}");
        }

        [Theory]
        // Templates that never end or that go around in circles.
        [InlineData("template<typename T, typename U> struct S : S<U, T> { T Get() { return missing; } }; float g(S<int, float> s) { return s.x; }")]
        [InlineData("template<typename T> struct S : S<T> { }; float g(S<int> s) { return s.x; }")]
        [InlineData("template<int N> struct S : S<N + 1> { }; float g(S<1> s) { return s.x; }")]
        [InlineData("template<typename T, typename U> struct S { typedef typename S<U, T>::X X; X x; }; float g(S<int, float> s) { return s.x.y + missing; }")]
        [InlineData("template<int N> struct S { typedef typename S<N - 1>::A A; typedef typename S<N - 2>::B B; A a; B b; }; float g(S<100> s) { return s.a.x + s.b.x + missing; }")]
        [InlineData("template<typename T, typename U> struct P { }; template<typename T> struct S { typedef typename S<P<T, T> >::X X; X x; }; float g(S<int> s) { return s.x.y + missing; }")]
        [InlineData("static const int A = B; static const int B = A; template<int N> struct S { int x[N]; }; S<A> a; S<B> b;")]
        [InlineData("template<typename T> T F(T x) { return F(F<T>(x)); } float g() { return F(1.0) + missing; }")]
        public void EndlessTemplatesDoNotHang(string code)
        {
            Assert.NotEmpty(DiagnosticTestUtility.GetDiagnostics(code));
        }

        [Theory]
        [InlineData("template")]
        [InlineData("template<")]
        [InlineData("template<typename")]
        [InlineData("template<typename T")]
        [InlineData("template<typename T>")]
        [InlineData("template<typename T,>")]
        [InlineData("template<typename T> struct")]
        [InlineData("template<typename T> struct S")]
        [InlineData("template<typename T> struct S {")]
        [InlineData("template<typename T> struct S { template<")]
        [InlineData("template<typename T> T")]
        [InlineData("template<typename T> T F(")]
        [InlineData("template<typename T> T F(T x) { return F<")]
        [InlineData("template<typename T> T F(T x) { return F<T>")]
        [InlineData("template<typename T> T F(T x) { return x.F<T")]
        [InlineData("template<typename T, typename T> T F(T x) { return x; }")]
        [InlineData("template<typename T> struct S { }; S<")]
        [InlineData("template<typename T> struct S { }; S< x;")]
        [InlineData("template<typename T> struct S { }; S<S<float x;")]
        [InlineData("template<typename T> struct S { }; S<S<S<S<")]
        [InlineData("template<typename T> struct S { }; template<> struct S<")]
        [InlineData("template<> struct S<int> { };")]
        [InlineData("template<typename T> T::F() { }")]
        [InlineData("template<typename T> int T::F() { return 1; }")]
        [InlineData("template<typename T> int F<T>::G() { return 1; }")]
        [InlineData("template<typename T> cbuffer C { int x; };")]
        [InlineData("template<typename T> 1;")]
        [InlineData("template<typename T> { }")]
        [InlineData("template<typename T> struct S { S<S<T>> x; }; void g(S<int> s) { s.x.x.x.y = 1; }")]
        [InlineData("vector<float, 0> x; vector<float4, 2> y; matrix<S, 1, 2> z; vector<> w; vector<float> v; matrix<float,,> n;")]
        [InlineData("StructuredBuffer<> x; StructuredBuffer<1> y; Buffer<> z; ConstantBuffer<> c; Texture2D<> t; void f() { x[0]; t.Load(0); }")]
        [InlineData("void f() { sizeof; sizeof(; sizeof(); sizeof(Missing); int x = sizeof(1 + ); }")]
        [InlineData("typename x; typename T::X y; void f(typename a) { typename }")]
        public void InvalidCodeDoesNotCrash(string code)
        {
            for (var length = 0; length <= code.Length; length++)
            {
                var part = code.Substring(0, length);
                var semanticModel = DiagnosticTestUtility.GetSemanticModel(part);
                Assert.Equal(part, ((SyntaxNode) semanticModel.SyntaxTree.Root).ToFullString());
                semanticModel.GetDiagnostics();
            }

            Assert.NotEmpty(DiagnosticTestUtility.GetDiagnostics(code));
        }
    }
}

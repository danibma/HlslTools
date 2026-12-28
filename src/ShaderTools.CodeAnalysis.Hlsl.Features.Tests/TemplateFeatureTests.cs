using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.Classification;
using Microsoft.CodeAnalysis.Text;
using ShaderTools.CodeAnalysis.Completion;
using ShaderTools.CodeAnalysis.Hlsl.Classification;
using ShaderTools.CodeAnalysis.Hlsl.Compilation;
using ShaderTools.CodeAnalysis.Hlsl.Completion.CompletionProviders;
using ShaderTools.CodeAnalysis.Hlsl.Structure;
using ShaderTools.CodeAnalysis.Hlsl.SymbolSearch;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.NavigateTo;
using ShaderTools.CodeAnalysis.Shared.Extensions;
using ShaderTools.CodeAnalysis.Text;
using ShaderTools.Testing.Workspaces;
using Xunit;

namespace ShaderTools.CodeAnalysis.Hlsl.Tests
{
    public class TemplateFeatureTests
    {
        private const string Code = @"
template<typename T, int N>
struct Box
{
    typedef T Type;
    T value;
    T Get() { return value * N; }
};

struct Data { float3 color; };

template<typename T>
T Twice(T x)
{
    T y = x.field + x.Method();
    return y;
}

float4 main() : SV_Target
{
    Box<float4, 2> box = (Box<float4, 2>) 0;
    Box<Data, 1> data = (Box<Data, 1>) 0;
    return Twice<float4>(box.value) + box.Get() + Twice(data.value.color.x);
}
";

        [Theory]
        [InlineData("return box.$$;", "value,Get", "color,Type")]
        [InlineData("return box.value.$$;", "", "value,Get,color")]
        [InlineData("return data.value.$$;", "color", "value")]
        [InlineData("return data.Get().$$;", "color", "value")]
        [InlineData("Box<Da$$, 1> other;", "Data,Box", "")]
        [InlineData("return Twi$$;", "Twice", "T,N")]
        public async Task Completion(string statement, string expected, string unexpected)
        {
            var items = await GetCompletions(Code.Replace("    return Twice<float4>", "    " + statement + "\n    return Twice<float4>"));
            Assert.All(Split(expected), x => Assert.Contains(x, items));
            Assert.All(Split(unexpected), x => Assert.DoesNotContain(x, items));
        }

        [Fact]
        public async Task CompletionInsideTemplate()
        {
            var items = await GetCompletions(Code.Replace("{ return value * N; }", "{ T$$ }"));
            Assert.All(new[] { "T", "value" }, x => Assert.Contains(x, items));
        }

        [Theory]
        [InlineData("Twice<", "float4 Twice<float4>(float4 x)")]
        [InlineData("Twice(data", "float Twice<float>(float x)")]
        [InlineData("Twice(T", "T Twice<T>(T x)")]
        [InlineData("value) +", "(field) float4 Box<float4, 2>.value")]
        [InlineData("value.color", "(field) Data Box<Data, 1>.value")]
        [InlineData("Get() +", "float4 Box<float4, 2>.Get()")]
        [InlineData("Box\r", "struct Box<T, N>")]
        [InlineData("Box<Data, 1> data", "struct Box<Data, 1>")]
        [InlineData("T x)", "(type parameter) T")]
        [InlineData("N; }", "(parameter) int N")]
        public void Hover(string text, string expected)
        {
            var code = Code.Replace("\r", "").Replace("\n", "\r\n");
            var semanticModel = GetSemanticModel(code);
            var symbol = new HlslSymbolSearchService().FindSymbol(semanticModel, semanticModel.SyntaxTree.MapRootFilePosition(code.IndexOf(text)));
            Assert.Equal(expected, symbol.Value.Symbol.ToMarkup(ShaderTools.CodeAnalysis.Symbols.SymbolDisplayFormat.QuickInfo).ToString());
        }

        [Theory]
        [InlineData("Twice(T", 3)]
        [InlineData("value;", 4)]
        [InlineData("Get()", 2)]
        [InlineData("Box", 5)]
        [InlineData("T x)", 4)]
        [InlineData("N>", 2)]
        public void FindReferences(string text, int expectedCount)
        {
            var semanticModel = GetSemanticModel(Code);
            var service = new HlslSymbolSearchService();
            var symbol = service.FindSymbol(semanticModel, semanticModel.SyntaxTree.MapRootFilePosition(Code.IndexOf(text))).Value.Symbol;
            Assert.Equal(expectedCount, service.FindUsages(semanticModel, symbol).Select(x => x.SourceRange).Distinct().Count());

            // Go to definition.
            Assert.All(service.FindUsages(semanticModel, symbol), x => Assert.Equal(symbol.Locations.ToArray(), x.Symbol.Locations.ToArray()));
        }

        [Theory]
        [InlineData("T, int", HlslClassificationTypeNames.StructIdentifier)]
        [InlineData("N>", HlslClassificationTypeNames.ParameterIdentifier)]
        [InlineData("N; }", HlslClassificationTypeNames.ParameterIdentifier)]
        [InlineData("T value", HlslClassificationTypeNames.StructIdentifier)]
        [InlineData("field", HlslClassificationTypeNames.FieldIdentifier)]
        [InlineData("Method", HlslClassificationTypeNames.MethodIdentifier)]
        [InlineData("Box<float4", HlslClassificationTypeNames.StructIdentifier)]
        [InlineData("Data, 1", HlslClassificationTypeNames.StructIdentifier)]
        [InlineData("Twice<", HlslClassificationTypeNames.FunctionIdentifier)]
        [InlineData("Twice(T", HlslClassificationTypeNames.FunctionIdentifier)]
        [InlineData("Get() +", HlslClassificationTypeNames.MethodIdentifier)]
        [InlineData("value) +", HlslClassificationTypeNames.FieldIdentifier)]
        public void SemanticColors(string text, string expected)
        {
            var result = new List<ClassifiedSpan>();
            new HlslClassificationService().AddSemanticClassifications(GetSemanticModel(Code), new TextSpan(0, Code.Length), null, result, CancellationToken.None);
            var start = Code.IndexOf(text);
            Assert.Equal(new[] { expected }, result.Where(x => x.TextSpan.Start == start).Select(x => x.ClassificationType).Distinct());
        }

        [Theory]
        [InlineData("template")]
        [InlineData("typename")]
        public void KeywordColors(string keyword)
        {
            var result = new List<ClassifiedSpan>();
            new HlslClassificationService().AddSyntacticClassifications(GetSemanticModel(Code).SyntaxTree, new TextSpan(0, Code.Length), result, CancellationToken.None);
            Assert.Contains(result, x => x.TextSpan.Start == Code.IndexOf(keyword) && x.ClassificationType == ClassificationTypeNames.Keyword);
        }

        [Fact]
        public async Task OutliningAndNavigation()
        {
            // Includes a forward declaration, which has no members and no braces.
            var code = "template<typename T> struct Box;\n" + Code + "template<> struct Box<int, 1> { int special; };";
            var document = OpenDocument(code);

            var structure = await new HlslBlockStructureProvider().ProvideBlockStructureAsync(document, CancellationToken.None);
            Assert.Equal(6, structure.Length);

            var results = await new NavigateToSearchService().SearchDocumentAsync(document, "Box", CancellationToken.None);
            Assert.Equal(3, results.Length);
        }

        private static string[] Split(string names) => names.Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries);

        private static SemanticModel GetSemanticModel(string code)
        {
            return new Compilation.Compilation(SyntaxFactory.ParseSyntaxTree(new SourceFile(SourceText.From(code)))).GetSemanticModel();
        }

        private static Document OpenDocument(string code)
        {
            return new TestWorkspace().OpenDocument(DocumentId.CreateNewId(), new SourceFile(SourceText.From(code)), LanguageNames.Hlsl);
        }

        private static async Task<IReadOnlyList<string>> GetCompletions(string code)
        {
            var index = code.IndexOf("$$");
            var document = OpenDocument(code.Remove(index, 2));
            var provider = new SymbolCompletionProvider();
            var context = new CompletionContext(provider, document, index, new TextSpan(),
                Microsoft.CodeAnalysis.Completion.CompletionTrigger.Invoke, await document.GetOptionsAsync(), CancellationToken.None);
            await provider.ProvideCompletionsAsync(context);
            return context.Items.Select(x => x.DisplayText).ToList();
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.Text;
using ShaderTools.CodeAnalysis.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Compilation;
using ShaderTools.CodeAnalysis.Hlsl.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Syntax;
using Xunit;

namespace ShaderTools.CodeAnalysis.Hlsl.Tests.Binding
{
    internal static class DiagnosticTestUtility
    {
        public static SemanticModel GetSemanticModel(string code)
        {
            var syntaxTree = SyntaxFactory.ParseSyntaxTree(SourceText.From(code));
            return new CodeAnalysis.Hlsl.Compilation.Compilation(syntaxTree).GetSemanticModel();
        }

        /// <summary>
        /// Gets the warnings and errors from both parsing and binding.
        /// </summary>
        public static IReadOnlyList<Diagnostic> GetDiagnostics(string code)
        {
            var semanticModel = GetSemanticModel(code);
            return semanticModel.SyntaxTree.GetDiagnostics().Concat(semanticModel.GetDiagnostics()).ToList();
        }

        public static void AssertNoDiagnostics(string code)
        {
            Assert.Equal(string.Empty, string.Join("\n", GetDiagnostics(code)));
        }

        public static void AssertDiagnostics(string code, params DiagnosticId[] expected)
        {
            Assert.Equal(expected, GetDiagnostics(code).Select(x => (DiagnosticId) x.Descriptor.Code));
        }

        /// <summary>
        /// Checks the type of the initializer of the variable called "result".
        /// </summary>
        public static void AssertResultType(string code, string expectedType)
        {
            var semanticModel = GetSemanticModel(code);
            var declarator = ((SyntaxNode) semanticModel.SyntaxTree.Root).DescendantNodes()
                .OfType<VariableDeclaratorSyntax>()
                .Single(x => x.Identifier.Text == "result");
            var type = semanticModel.GetExpressionType(((EqualsValueClauseSyntax) declarator.Initializer).Value);
            Assert.Equal(expectedType, type.ToString());
        }
    }
}

using System.Collections.Generic;
using ShaderTools.CodeAnalysis.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes;
using ShaderTools.CodeAnalysis.Hlsl.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;
using ShaderTools.CodeAnalysis.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding
{
    internal sealed class FunctionImplementationChecker : BoundTreeWalker
    {
        private readonly List<Diagnostic> _diagnostics;

        public FunctionImplementationChecker(List<Diagnostic> diagnostics)
        {
            _diagnostics = diagnostics;
        }

        protected override void VisitFunctionInvocationExpression(BoundFunctionInvocationExpression node)
        {
            var sourceFunctionSymbol = GetSourceFunction(node.Symbol, node.DependentType);
            if (sourceFunctionSymbol != null)
            {
                if (sourceFunctionSymbol.DefinitionSyntax == null && !IsInterfaceMethod(sourceFunctionSymbol))
                    _diagnostics.ReportFunctionMissingImplementation(node.Syntax);
            }

            base.VisitFunctionInvocationExpression(node);
        }

        protected override void VisitMethodInvocationExpression(BoundMethodInvocationExpression node)
        {
            var sourceMethodSymbol = GetSourceFunction(node.Symbol, node.DependentType);
            if (sourceMethodSymbol != null)
            {
                if (sourceMethodSymbol.DefinitionSyntax == null && !IsInterfaceMethod(sourceMethodSymbol))
                    _diagnostics.ReportMethodMissingImplementation(node.Syntax);
            }

            base.VisitMethodInvocationExpression(node);
        }

        private static SourceFunctionSymbol GetSourceFunction(FunctionSymbol symbol, TypeSymbol dependentType)
        {
            // For dependent calls, another overload could be used in the end.
            if (dependentType != null)
                return null;

            return symbol?.OriginalDefinition is SourceFunctionSymbol function && !function.HasSpecializations ? function : null;
        }

        private static bool IsInterfaceMethod(SourceFunctionSymbol symbol)
        {
            return symbol.Parent != null && symbol.Parent.Kind == SymbolKind.Interface;
        }
    }
}
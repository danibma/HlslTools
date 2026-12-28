using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using ShaderTools.CodeAnalysis.Hlsl.Binding.Signatures;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes
{
    internal sealed class BoundMethodInvocationExpression : BoundExpression
    {
        public BoundMethodInvocationExpression(MethodInvocationExpressionSyntax syntax, BoundExpression target, ImmutableArray<BoundExpression> arguments, OverloadResolutionResult<FunctionSymbolSignature> result, TypeSymbol dependentType = null)
            : base(BoundNodeKind.MethodInvocationExpression)
        {
            Syntax = syntax;
            Target = target;
            Arguments = arguments;
            Result = result;
            DependentType = dependentType;
        }

        /// <summary>
        /// Set if the function that is called depends on the arguments of a template.
        /// </summary>
        public TypeSymbol DependentType { get; }

        public override TypeSymbol Type => DependentType ?? (Symbol == null ? TypeFacts.Unknown : Symbol.ReturnType.GetUnderlyingType());

        public FunctionSymbol Symbol => Result.Selected?.Signature.Symbol ?? Result.Candidates.FirstOrDefault()?.Signature.Symbol;

        public MethodInvocationExpressionSyntax Syntax { get; }
        public BoundExpression Target { get; }
        public ImmutableArray<BoundExpression> Arguments { get; }

        public OverloadResolutionResult<FunctionSymbolSignature> Result { get; }

        public BoundMethodInvocationExpression Update(IEnumerable<BoundExpression> arguments, OverloadResolutionResult<FunctionSymbolSignature> result)
        {
            var newArguments = arguments.ToImmutableArray();

            if (newArguments == Arguments && result == Result)
                return this;

            return new BoundMethodInvocationExpression(Syntax, Target, newArguments, result, DependentType);
        }

        public override string ToString()
        {
            return $"{Symbol.Name}({string.Join(",", Arguments)})";
        }
    }
}
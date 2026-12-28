using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes;
using ShaderTools.CodeAnalysis.Hlsl.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Syntax;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding
{
    internal partial class Binder
    {
        /// <summary>
        /// Adds the symbol for a template, without binding the body yet if it is a function.
        /// Call the returned function to bind the body.
        /// </summary>
        private Func<BoundNode> DeclareTemplate(TemplateDeclarationSyntax syntax, Symbol parent)
        {
            var binder = new TemplateBinder(_sharedBinderState, this);

            var parameters = syntax.Parameters
                .Select(x => binder.Bind(x, y => binder.BindTemplateParameter(y, binder)))
                .ToImmutableArray();

            var bindDeclaration = binder.DeclareTemplatedDeclaration(syntax.Declaration, parent);

            return () => new BoundTemplateDeclaration(parameters, bindDeclaration());
        }

        private Func<BoundNode> DeclareTemplatedDeclaration(SyntaxNode syntax, Symbol parent)
        {
            Func<BoundNode> bind;
            switch (syntax)
            {
                case TemplateDeclarationSyntax template:
                    bind = DeclareTemplate(template, parent);
                    break;

                case FunctionDefinitionSyntax function:
                    bind = DeclareFunctionDefinition(function, parent);
                    break;

                default:
                    var boundNode = Bind(syntax, x => BindGlobalDeclaration(x, parent));
                    return () => boundNode;
            }

            return () => Bind(syntax, x => bind());
        }

        private BoundTemplateParameter BindTemplateParameter(TemplateParameterSyntax syntax, TemplateBinder binder)
        {
            var parameter = syntax.Type == null
                ? (ITemplateParameterSymbol) new TypeParameterSymbol(syntax)
                : new TemplateValueParameterSymbol(syntax, Bind(syntax.Type, x => BindType(x, null)).TypeSymbol);

            if (syntax.Default != null)
            {
                // The default argument can only use the parameters before this one.
                var argument = BindTemplateArgument(syntax.Default);
                if ((argument.Type != null) == (syntax.Type == null))
                    parameter.Default = argument;
                else
                    Diagnostics.ReportInvalidTemplateArgument(syntax.Default);
            }

            if (!binder.TryAddParameter(parameter))
                Diagnostics.ReportSymbolRedefined(syntax.Name.SourceRange, (Symbol) parameter);

            return new BoundTemplateParameter((Symbol) parameter);
        }

        private ImmutableArray<TemplateArgument>? BindTemplateArguments(TemplateArgumentListSyntax syntax)
        {
            return syntax?.Arguments.Select(BindTemplateArgument).ToImmutableArray();
        }

        private TemplateArgument BindTemplateArgument(ExpressionSyntax syntax)
        {
            var argument = Bind(syntax, BindTypeOrExpression);

            if (argument is BoundType || argument.Type.IsError())
                return TemplateArgument.FromType(argument.Type);

            return TemplateArgument.FromExpression(argument, GetConstantValue, syntax.ToStringIgnoringMacroReferences());
        }

        /// <summary>
        /// Binds something that is allowed to be either a type or a value. Names are always parsed as a type.
        /// </summary>
        private BoundExpression BindTypeOrExpression(ExpressionSyntax syntax)
        {
            switch (syntax)
            {
                case IdentifierNameSyntax name when IsVariableName(name):
                    return BindIdentifierName(name);

                case ArrayTypeSyntax array when array.ElementType is IdentifierNameSyntax arrayName && IsVariableName(arrayName):
                    // This is an element of an array, such as "sizeof(values[0])". Its value and size aren't needed.
                    foreach (var arrayRankSpecifier in array.ArrayRankSpecifiers)
                        if (arrayRankSpecifier.Dimension != null)
                            Bind(arrayRankSpecifier.Dimension, BindExpression);
                    return Bind(arrayName, BindIdentifierName);

                case QualifiedNameSyntax qualifiedName:
                    return BindQualifiedMember(qualifiedName, true, true);

                case TypeSyntax type:
                    return BindType(type, null);

                default:
                    return BindExpression(syntax);
            }
        }

        private bool IsVariableName(IdentifierNameSyntax name)
        {
            return name.TemplateArgumentList == null
                && !LookupTypeSymbol(name.Name).Any()
                && LookupVariable(name.Name).Any();
        }

        private BoundExpression BindSizeofExpression(SizeofExpressionSyntax syntax)
        {
            return new BoundSizeofExpression(Bind(syntax.Operand, BindTypeOrExpression));
        }

        /// <summary>
        /// Gets the value of constants like "static const int Count = 4;".
        /// </summary>
        private long? GetConstantValue(VariableSymbol variable)
        {
            if (!(variable is SourceVariableSymbol))
                return null;

            var declarator = (VariableDeclaratorSyntax) variable.DeclaringSyntaxNodes[0];
            if (!(declarator.Initializer is EqualsValueClauseSyntax initializer)
                || !(declarator.Parent is VariableDeclarationSyntax declaration)
                || !declaration.Modifiers.Any(x => x.Kind == SyntaxKind.ConstKeyword))
                return null;

            // If the initializer isn't bound yet, then the constant uses itself.
            var value = GetBoundNode<BoundExpression>(initializer.Value);
            return value != null ? ConstantEvaluator.Evaluate(value, GetConstantValue) : null;
        }

        /// <summary>
        /// Uses a type with the given template arguments. Returns null if that isn't possible.
        /// </summary>
        private ContainerSymbol BindTemplateArguments(ContainerSymbol symbol, SyntaxToken name, TemplateArgumentListSyntax syntax)
        {
            var arguments = BindTemplateArguments(syntax);

            if (symbol is TypeAliasSymbol alias && arguments == null)
                return alias.GetUnderlyingType();

            if (!(symbol is StructSymbol template) || !template.IsTemplateDefinition)
            {
                if (arguments == null || (symbol is TypeSymbol type && type.IsDependent()))
                    return symbol;

                Diagnostics.ReportNotATemplate(name);
                return null;
            }

            if (arguments == null)
            {
                // Inside a template struct, its name means the struct with its own parameters.
                var enclosingStruct = GetBinderChain()
                    .Select(x => x.EnclosingStruct)
                    .FirstOrDefault(x => x != null && ReferenceEquals(x.Template, template.Template));
                if (enclosingStruct != null)
                    return enclosingStruct;

                arguments = ImmutableArray<TemplateArgument>.Empty;
            }

            template = template.Template;
            var parameters = template.TemplateParameters;

            if (arguments.Value.Length > parameters.Length || parameters.Skip(arguments.Value.Length).Any(x => x.Default == null))
            {
                Diagnostics.ReportWrongTemplateArgumentCount(name);
                return null;
            }

            for (var i = 0; i < arguments.Value.Length; i++)
            {
                var type = arguments.Value[i].Type;
                if (type != null && type.IsError())
                    return null;

                if ((type != null) != (parameters[i] is TypeParameterSymbol) && type != TypeFacts.Dependent)
                {
                    Diagnostics.ReportInvalidTemplateArgument(syntax.Arguments[i]);
                    return null;
                }
            }

            var allArguments = arguments.Value;
            for (var i = allArguments.Length; i < parameters.Length; i++)
                allArguments = allArguments.Add(parameters[i].Default.Substitute(new TemplateMap(parameters, allArguments)));

            return template.Construct(allArguments);
        }

        /// <summary>
        /// Checks if two functions are the same, even if they use different names for their template parameters.
        /// </summary>
        private static bool HaveMatchingSignatures(FunctionSyntax left, FunctionSyntax right)
        {
            if (left.Name.GetUnqualifiedName().Name.Text != right.Name.GetUnqualifiedName().Name.Text)
                return false;

            var leftParameters = GetTemplateParameterNames(left);
            var rightParameters = GetTemplateParameterNames(right);

            if (leftParameters.Count != rightParameters.Count)
                return false;

            if (leftParameters.Count == 0)
                return SyntaxFacts.HaveMatchingSignatures(left, right);

            return SyntaxFacts.HaveMatchingSignatures(left, right, (function, type) =>
            {
                var parameters = function == left ? leftParameters : rightParameters;
                return string.Join(" ", type.DescendantTokens().Select(x =>
                {
                    var index = x.Kind == SyntaxKind.IdentifierToken ? parameters.LastIndexOf(x.Text) : -1;
                    return index >= 0 ? "$" + index : x.Text;
                }));
            });
        }

        /// <summary>
        /// Gets the parameters of all templates that a function is inside of, starting with the outermost one.
        /// </summary>
        private static List<string> GetTemplateParameterNames(FunctionSyntax function)
        {
            var result = new List<string>();
            for (var node = function.Parent; node != null; node = node.Parent)
                if (node is TemplateDeclarationSyntax template)
                    result.InsertRange(0, template.Parameters.Select(x => x.Name?.Text ?? string.Empty));
            return result;
        }

        /// <summary>
        /// Checks for functions like "template&lt;> float Max&lt;float>(float a, float b)".
        /// </summary>
        private bool IsFunctionSpecialization => this is TemplateBinder binder && binder.Parameters.IsEmpty;

        /// <summary>
        /// Creates the symbol for a specialization of a function. It can't be found by name, because calls use the template's symbol.
        /// </summary>
        private void MarkSpecializedFunctions(FunctionSyntax syntax, Binder containerBinder)
        {
            BindTemplateArguments(syntax.Name.GetUnqualifiedName().TemplateArgumentList);

            foreach (var function in containerBinder.LookupSymbols<FunctionSymbol>(syntax.Name.GetUnqualifiedName().Name))
                if (function.OriginalDefinition is SourceFunctionSymbol sourceFunction)
                    sourceFunction.HasSpecializations = true;
        }
    }
}

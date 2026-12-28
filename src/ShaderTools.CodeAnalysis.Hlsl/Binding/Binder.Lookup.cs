using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes;
using ShaderTools.CodeAnalysis.Hlsl.Binding.Signatures;
using ShaderTools.CodeAnalysis.Hlsl.Compilation;
using ShaderTools.CodeAnalysis.Hlsl.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Symbols;
using ShaderTools.CodeAnalysis.Text;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding
{
    internal partial class Binder
    {
        private void AddSymbol(Symbol symbol, SourceRange diagnosticSpan, bool allowDuplicates = false)
        {
            if (DeclarationBinder != this)
            {
                DeclarationBinder.AddSymbol(symbol, diagnosticSpan, allowDuplicates);
                return;
            }

            if (_symbols.Any(x => x.Key == symbol.Name && (!allowDuplicates || x.Value.Any(y => y.Kind != symbol.Kind))))
                Diagnostics.ReportSymbolRedefined(diagnosticSpan, symbol);

            List<Symbol> symbolList;
            if (!_symbols.TryGetValue(symbol.Name, out symbolList))
                _symbols.Add(symbol.Name, symbolList = new List<Symbol>());

            symbolList.Add(symbol);
        }

        protected internal virtual Dictionary<string, List<Symbol>> LocalSymbols => _symbols;

        private IEnumerable<Symbol> LookupSymbol(string name)
        {
            List<Symbol> result;
            if (LocalSymbols.TryGetValue(name, out result))
                return result;
            return Enumerable.Empty<Symbol>();
        }

        private NamespaceSymbol LookupEnclosingNamespace()
        {
            var binder = this;
            while (binder != null)
            {
                var namespaceBinder = binder as NamespaceBinder;
                if (namespaceBinder != null)
                    return namespaceBinder.NamespaceSymbol;
                binder = binder.Parent;
            }

            return null;
        }

        private IEnumerable<T> LookupSymbols<T>(SyntaxToken name)
            where T : Symbol
        {
            return LookupSymbols(name, s => s is T).OfType<T>();
        }

        private IEnumerable<VariableSymbol> LookupVariable(SyntaxToken name)
        {
            return LookupSymbols<VariableSymbol>(name);
        }

        private IEnumerable<FieldSymbol> LookupField(TypeSymbol type, SyntaxToken name)
        {
            return type.LookupMembers<FieldSymbol>(name.Text);
        }

        public IEnumerable<TypeSymbol> LookupTypeSymbol(SyntaxToken name)
        {
            return LookupSymbols<TypeSymbol>(name);
        }

        public TypeSymbol LookupTypeSymbol(StructTypeSyntax structType)
        {
            return LocalSymbols.OfType<StructSymbol>().FirstOrDefault(x => x.Syntax == structType);
        }

        protected virtual IEnumerable<Binder> GetAdditionalParentBinders()
        {
            yield break;
        }

        protected internal IEnumerable<Binder> GetBinderChain()
        {
            var parent = this;
            while (parent != null)
            {
                yield return parent;
                parent = parent.Parent;
            }
        }

        private IEnumerable<Symbol> LookupSymbols(SyntaxToken name, Func<Symbol, bool> filter)
        {
            var text = name.ValueText;

            IEnumerable<Symbol> result = Enumerable.Empty<Symbol>();
            foreach (var binder in GetBinderChain())
            {
                result = LookupSymbolRecursive(binder, text, filter);
                if (result.Any())
                    break;
            }

            return result;
        }

        private static IEnumerable<Symbol> LookupSymbolRecursive(Binder binder, string text, Func<Symbol, bool> filter)
        {
            var result = binder.LookupSymbol(text).Where(filter).ToList();
            if (result.Any())
                return result;

            foreach (var additionalBinder in binder.GetAdditionalParentBinders())
            {
                result = LookupSymbolRecursive(additionalBinder, text, filter).ToList();
                if (result.Any())
                    return result;
            }

            return Enumerable.Empty<Symbol>();
        }

        private IEnumerable<ContainerSymbol> LookupNamespaceOrClass(SyntaxToken name)
        {
            return LookupSymbols<NamespaceSymbol>(name)
                .Cast<ContainerSymbol>()
                .Union(LookupSymbols<StructSymbol>(name));
        }

        private ContainerSymbol LookupContainer(NameSyntax name)
        {
            switch (name.Kind)
            {
                case SyntaxKind.IdentifierName:
                    var identifierName = (IdentifierNameSyntax) name;
                    return LookupContainer(name, identifierName.Name, identifierName.TemplateArgumentList);
                case SyntaxKind.QualifiedName:
                    var qualifiedName = (QualifiedNameSyntax) name;
                    var leftContainer = LookupContainer(qualifiedName.Left);
                    var result = LookupContainerMember(leftContainer, qualifiedName.Right.Name, qualifiedName.Right.TemplateArgumentList);
                    Bind(qualifiedName.Right, x => new BoundName(result));
                    return result;
                default:
                    throw new InvalidOperationException();
            }
        }

        private ContainerSymbol LookupContainer(SyntaxNode syntax, SyntaxToken name, TemplateArgumentListSyntax templateArgumentList)
        {
            var containers = LookupNamespaceOrClass(name).ToImmutableArray();

            // Type parameters and typedefs can have members too.
            if (containers.Length == 0)
                containers = LookupTypeSymbol(name)
                    .Where(x => x.GetUnderlyingType() is StructSymbol || x.IsDependent())
                    .Cast<ContainerSymbol>()
                    .ToImmutableArray();

            if (containers.Length == 0)
            {
                Diagnostics.ReportUndeclaredType(syntax);
                return null;
            }

            if (containers.Length > 1)
                Diagnostics.ReportAmbiguousType(name, containers);

            var result = BindTemplateArguments(containers.First(), name, templateArgumentList);

            Bind(syntax, new BoundName(result ?? containers.First()));

            return result;
        }

        private ContainerSymbol LookupContainerMember(ContainerSymbol container, SyntaxToken name, TemplateArgumentListSyntax templateArgumentList)
        {
            if (container == null)
                return null;

            if (container is TypeSymbol containerType && containerType.IsDependent())
            {
                var type = containerType.LookupMembers<TypeSymbol>(name.Text).FirstOrDefault()
                    ?? TemplateFacts.CreateMemberType(containerType, name.Text);
                return BindTemplateArguments(type, name, templateArgumentList);
            }

            var members = container.LookupMembers<NamespaceSymbol>(name.Text)
                .Cast<ContainerSymbol>()
                .Union(container.LookupMembers<StructSymbol>(name.Text))
                .Union(container.LookupMembers<TypeAliasSymbol>(name.Text).Where(x => x.ValueType.GetUnderlyingType() is StructSymbol))
                .ToImmutableArray();

            if (members.Length == 0)
            {
                Diagnostics.ReportUndeclaredType(name);
                return null;
            }

            if (members.Length > 1)
                Diagnostics.ReportAmbiguousType(name, members);

            return BindTemplateArguments(members.First(), name, templateArgumentList);
        }

        private ContainerSymbol LookupContainer(DeclarationNameSyntax name)
        {
            switch (name.Kind)
            {
                case SyntaxKind.IdentifierDeclarationName:
                    var identifierName = (IdentifierDeclarationNameSyntax) name;
                    return LookupContainer(name, identifierName.Name, identifierName.TemplateArgumentList);
                case SyntaxKind.QualifiedDeclarationName:
                    var qualifiedName = (QualifiedDeclarationNameSyntax) name;
                    var leftContainer = LookupContainer(qualifiedName.Left);
                    var result = LookupContainerMember(leftContainer, qualifiedName.Right.Name, qualifiedName.Right.TemplateArgumentList);
                    Bind(qualifiedName.Right, x => new BoundName(result));
                    return result;
                default:
                    throw new InvalidOperationException();
            }
        }

        private IEnumerable<IndexerSymbol> LookupIndexer(TypeSymbol type)
        {
            return type.LookupMembers<IndexerSymbol>("[]");
        }

        private OverloadResolutionResult<IndexerSymbolSignature> LookupIndexer(TypeSymbol type, ImmutableArray<TypeSymbol> argumentTypes)
        {
            var signatures = from m in LookupIndexer(type)
                             select new IndexerSymbolSignature(m);
            return OverloadResolution.Perform(signatures, argumentTypes);
        }

        private IEnumerable<FunctionSymbol> LookupMethod(TypeSymbol type, SyntaxToken name)
        {
            return type.LookupMembers<FunctionSymbol>(name.Text);
        }

        private OverloadResolutionResult<FunctionSymbolSignature> LookupMethod(TypeSymbol type, SyntaxToken name, ImmutableArray<TemplateArgument>? templateArguments, ImmutableArray<TypeSymbol> argumentTypes)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            return ResolveOverloads(LookupMethod(type, name), templateArguments, argumentTypes);
        }

        private OverloadResolutionResult<FunctionSymbolSignature> LookupFunction(SyntaxToken name, ImmutableArray<TemplateArgument>? templateArguments, ImmutableArray<TypeSymbol> argumentTypes)
        {
            return ResolveOverloads(LookupSymbols<FunctionSymbol>(name).Where(x => x.Name == name.Text), templateArguments, argumentTypes);
        }

        /// <param name="templateArguments">
        /// The arguments between angle brackets, or null if there are no angle brackets.
        /// </param>
        private static OverloadResolutionResult<FunctionSymbolSignature> ResolveOverloads(IEnumerable<FunctionSymbol> functions, ImmutableArray<TemplateArgument>? templateArguments, ImmutableArray<TypeSymbol> argumentTypes)
        {
            var allFunctions = functions.ToList();
            if (templateArguments == null && allFunctions.All(x => x.TemplateParameters.IsEmpty))
                return OverloadResolution.Perform(allFunctions.Select(x => new FunctionSymbolSignature(x)), argumentTypes);

            var candidates = new List<FunctionSymbol>();
            foreach (var function in allFunctions)
            {
                if (function.TemplateParameters.IsEmpty)
                {
                    if (templateArguments == null)
                        candidates.Add(function);
                    continue;
                }

                var constructed = TemplateFacts.TryConstruct(function, templateArguments ?? ImmutableArray<TemplateArgument>.Empty, argumentTypes);
                if (constructed != null)
                    candidates.Add(constructed);
            }

            // If nothing can be called, show the functions as they were declared.
            var result = OverloadResolution.Perform(candidates.Select(x => new FunctionSymbolSignature(x)), argumentTypes);
            if (result.Selected == null)
                return new OverloadResolutionResult<FunctionSymbolSignature>(null, null, allFunctions
                    .Select(x => new OverloadResolutionCandidate<FunctionSymbolSignature>(new FunctionSymbolSignature(x), Enumerable.Empty<Conversion>(), ulong.MaxValue)));

            if (result.Best != null)
                return result;

            // Normal functions are better than templates, and templates for specific types are better than general templates.
            var tied = result.Candidates.Where(x => x.Score == result.Selected.Score).ToList();
            var normalFunctions = tied.Where(x => !IsConstructedTemplate(x.Signature.Symbol)).ToList();
            var best = normalFunctions.Count == 0
                ? tied.Where(x => tied.All(y => x == y || IsMoreSpecific(x.Signature.Symbol, y.Signature.Symbol))).ToList()
                : normalFunctions;

            return best.Count == 1
                ? new OverloadResolutionResult<FunctionSymbolSignature>(best[0], best[0], result.Candidates)
                : result;
        }

        private static bool IsConstructedTemplate(FunctionSymbol function)
        {
            return function is ConstructedFunctionSymbol && !function.TemplateArguments.IsEmpty;
        }

        private static bool IsMoreSpecific(FunctionSymbol function, FunctionSymbol other)
        {
            var original = ((ConstructedFunctionSymbol) function).ConstructedFrom;
            var otherOriginal = ((ConstructedFunctionSymbol) other).ConstructedFrom;
            return TemplateDeduction.IsAtLeastAsGeneral(otherOriginal, original)
                && !TemplateDeduction.IsAtLeastAsGeneral(original, otherOriginal);
        }

        private OverloadResolutionResult<FunctionSymbolSignature> LookupNumericConstructor(TypeSymbol type, ImmutableArray<TypeSymbol> argumentTypes)
        {
            var signatures = IntrinsicNumericConstructors.AllFunctions
                .Where(x => x.ReturnType.Equals(type))
                .Select(x => new FunctionSymbolSignature(x));

            var resolutionResult = OverloadResolution.Perform(signatures, argumentTypes);

            if (type.Kind == SymbolKind.IntrinsicMatrixType && resolutionResult.Selected == null)
            {
                // If no existing signatures for matrix constructor, then as long as we have the correct arguments, create a new function symbol on-the-fly.
                // This is to handle the MANY overloads of matrix constructor functions, which are too many to create and store statically.

                if (argumentTypes.All(x => x is IntrinsicNumericTypeSymbol))
                {
                    var matrixType = (IntrinsicMatrixTypeSymbol) type;

                    var totalScalars = matrixType.Rows * matrixType.Cols;

                    var numericArgumentTypes = argumentTypes
                        .Cast<IntrinsicNumericTypeSymbol>()
                        .ToImmutableArray();

                    var totalScalarsInArgs = numericArgumentTypes
                        .Sum(x => x.GetNumElements());

                    if (totalScalars == totalScalarsInArgs)
                    {
                        signatures = new[]
                        {
                            new FunctionSymbol(matrixType.Name, string.Empty, null, matrixType,
                                f => numericArgumentTypes.Select((t, i) => new ParameterSymbol($"arg{i}", string.Empty, f, t.GetNumericTypeWithScalarType(matrixType.ScalarType))).ToArray(),
                                isNumericConstructor: true)
                        }.Select(x => new FunctionSymbolSignature(x));

                        resolutionResult = OverloadResolution.Perform(signatures, argumentTypes);
                    }
                }
            }

            return resolutionResult;
        }

        private static OverloadResolutionResult<BinaryOperatorSignature> LookupBinaryOperator(BinaryOperatorKind operatorKind, BoundExpression left, BoundExpression right)
        {
            return BinaryOperator.Resolve(operatorKind, left.Type, right.Type);
        }

        private static OverloadResolutionResult<UnaryOperatorSignature> LookupUnaryOperator(UnaryOperatorKind operatorKind, BoundExpression operand)
        {
            return UnaryOperator.Resolve(operatorKind, operand.Type);
        }
    }
}
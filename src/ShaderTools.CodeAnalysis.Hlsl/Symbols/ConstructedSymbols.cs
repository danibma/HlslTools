using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using ShaderTools.CodeAnalysis.Syntax;
using ShaderTools.CodeAnalysis.Text;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    /// <summary>
    /// A template function with specific template arguments, or a method of a template struct with specific arguments.
    /// </summary>
    internal sealed class ConstructedFunctionSymbol : FunctionSymbol
    {
        private readonly FunctionSymbol _original;

        public ConstructedFunctionSymbol(FunctionSymbol original, Symbol parent, TemplateMap map, bool replaceTemplateParameters)
            : base(original.Name, original.Documentation, parent, original.ReturnType.Substitute(map),
                f => original.Parameters.Select(x => new ConstructedParameterSymbol(x, f, x.ValueType.Substitute(map))))
        {
            _original = original;

            if (replaceTemplateParameters)
                TemplateArguments = original.TemplateParameters
                    .Select(x => map.TryGetArgument((Symbol) x, out var argument) ? argument : TemplateArgument.FromParameter(x))
                    .ToImmutableArray();
            else
                TemplateParameters = original.TemplateParameters;
        }

        /// <summary>
        /// The function that this was directly constructed from. It can also be a constructed function,
        /// if it is a template method of a template struct.
        /// </summary>
        public FunctionSymbol ConstructedFrom => _original;

        public override Symbol OriginalDefinition => _original.OriginalDefinition;
        public override SyntaxTreeBase SourceTree => _original.SourceTree;
        public override ImmutableArray<SourceRange> Locations => _original.Locations;
        public override ImmutableArray<SyntaxNodeBase> DeclaringSyntaxNodes => _original.DeclaringSyntaxNodes;
    }

    internal sealed class ConstructedParameterSymbol : ParameterSymbol
    {
        private readonly ParameterSymbol _original;

        public ConstructedParameterSymbol(ParameterSymbol original, Symbol parent, TypeSymbol valueType)
            : base(original.Name, original.Documentation, parent, valueType, original.Direction)
        {
            _original = original;
        }

        public override bool HasDefaultValue => _original.HasDefaultValue;
        public override string DefaultValueText => _original.DefaultValueText;

        public override Symbol OriginalDefinition => _original.OriginalDefinition;
        public override SyntaxTreeBase SourceTree => _original.SourceTree;
        public override ImmutableArray<SourceRange> Locations => _original.Locations;
        public override ImmutableArray<SyntaxNodeBase> DeclaringSyntaxNodes => _original.DeclaringSyntaxNodes;
    }

    internal sealed class ConstructedFieldSymbol : FieldSymbol
    {
        private readonly FieldSymbol _original;

        public ConstructedFieldSymbol(FieldSymbol original, TypeSymbol parent, TypeSymbol valueType)
            : base(original.Name, original.Documentation, parent, valueType)
        {
            _original = original;
        }

        public override Symbol OriginalDefinition => _original.OriginalDefinition;
        public override SyntaxTreeBase SourceTree => _original.SourceTree;
        public override ImmutableArray<SourceRange> Locations => _original.Locations;
        public override ImmutableArray<SyntaxNodeBase> DeclaringSyntaxNodes => _original.DeclaringSyntaxNodes;
    }
}

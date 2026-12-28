using System.Collections.Generic;
using System.Collections.Immutable;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding
{
    /// <summary>
    /// Has the parameters of a template. The template itself is added to the parent binder.
    /// </summary>
    internal sealed class TemplateBinder : Binder
    {
        private readonly Dictionary<string, List<Symbol>> _parameters = new Dictionary<string, List<Symbol>>();

        public TemplateBinder(SharedBinderState sharedBinderState, Binder parent)
            : base(sharedBinderState, parent)
        {
        }

        public ImmutableArray<ITemplateParameterSymbol> Parameters { get; private set; } = ImmutableArray<ITemplateParameterSymbol>.Empty;

        protected internal override Dictionary<string, List<Symbol>> LocalSymbols => _parameters;

        internal override Binder DeclarationBinder => Parent.DeclarationBinder;

        public bool TryAddParameter(ITemplateParameterSymbol parameter)
        {
            Parameters = Parameters.Add(parameter);

            if (parameter.Name.Length == 0)
                return true;

            if (_parameters.ContainsKey(parameter.Name))
                return false;

            _parameters.Add(parameter.Name, new List<Symbol> { (Symbol) parameter });
            return true;
        }
    }
}

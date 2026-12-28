using System.Collections.Generic;
using System.Collections.Immutable;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    /// <summary>
    /// The arguments that replace the parameters of a template.
    /// </summary>
    internal sealed class TemplateMap
    {
        private readonly Dictionary<Symbol, TemplateArgument> _arguments = new Dictionary<Symbol, TemplateArgument>();

        public TemplateMap(int depth = 0)
        {
            Depth = depth;
        }

        public TemplateMap(ImmutableArray<ITemplateParameterSymbol> parameters, ImmutableArray<TemplateArgument> arguments, int depth = 0)
            : this(depth)
        {
            for (var i = 0; i < parameters.Length && i < arguments.Length; i++)
                Set(parameters[i], arguments[i]);
        }

        /// <summary>
        /// How many templates were constructed to get here. This stops templates that never end, such as
        /// "template&lt;int N> struct A : A&lt;N + 1> { };".
        /// </summary>
        public int Depth { get; }

        public void Set(ITemplateParameterSymbol parameter, TemplateArgument argument)
        {
            _arguments[(Symbol) parameter] = argument;
        }

        public bool Contains(ITemplateParameterSymbol parameter) => _arguments.ContainsKey((Symbol) parameter);

        public bool TryGetArgument(Symbol parameter, out TemplateArgument argument) => _arguments.TryGetValue(parameter, out argument);
    }
}

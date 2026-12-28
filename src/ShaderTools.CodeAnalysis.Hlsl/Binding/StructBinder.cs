using System.Collections.Generic;
using System.Linq;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding
{
    /// <summary>
    /// Binds the declarations inside a struct.
    /// </summary>
    internal sealed class StructBinder : Binder
    {
        public StructBinder(SharedBinderState sharedBinderState, Binder parent)
            : base(sharedBinderState, parent)
        {
        }

        public StructSymbol Struct { get; set; }

        internal override StructSymbol EnclosingStruct => Struct;
    }

    /// <summary>
    /// Finds the members of a template struct that is used with specific arguments.
    /// </summary>
    internal sealed class ConstructedStructBinder : Binder
    {
        private readonly StructSymbol _struct;

        public ConstructedStructBinder(SharedBinderState sharedBinderState, Binder parent, StructSymbol structSymbol)
            : base(sharedBinderState, parent)
        {
            _struct = structSymbol;
        }

        internal override StructSymbol EnclosingStruct => _struct;

        protected internal override Dictionary<string, List<Symbol>> LocalSymbols =>
            _struct.Members.GroupBy(x => x.Name).ToDictionary(x => x.Key, x => x.ToList());
    }
}

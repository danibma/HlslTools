using ShaderTools.CodeAnalysis.Hlsl.Symbols;
using System;
using System.Collections.Generic;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding
{
    internal class ContainedFunctionBinder : FunctionBinder
    {
        private readonly Binder _containerBinder;

        public ContainedFunctionBinder(SharedBinderState sharedBinderState, Binder parent, Binder containerBinder, FunctionSymbol functionSymbol)
            : base(sharedBinderState, parent, functionSymbol)
        {
            if (containerBinder == null)
                throw new ArgumentNullException(nameof(containerBinder));
            _containerBinder = containerBinder;
        }

        protected override IEnumerable<Binder> GetAdditionalParentBinders()
        {
            // The definition has its own names for the parameters of the container's template,
            // so look for those first and ignore the container's.
            for (var binder = Parent; binder != null; binder = binder.Parent)
                if (binder is TemplateBinder)
                    yield return binder;

            foreach (var binder in _containerBinder.GetBinderChain())
                if (!(binder is TemplateBinder))
                    yield return binder;
        }
    }
}
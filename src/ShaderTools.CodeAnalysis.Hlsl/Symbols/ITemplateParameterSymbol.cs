namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    internal interface ITemplateParameterSymbol
    {
        string Name { get; }

        /// <summary>
        /// The default argument, or null. It can refer to the parameters before this one.
        /// </summary>
        TemplateArgument Default { get; set; }
    }
}

using System.Collections.Generic;

namespace ShaderTools.CodeAnalysis.Hlsl.Syntax
{
    public sealed partial class StructTypeSyntax : TypeDefinitionSyntax
    {
        public bool IsClass => Kind == SyntaxKind.ClassType;

        /// <summary>
        /// True for "template&lt;typename T&gt; struct Name;", which has no members and no braces.
        /// </summary>
        public bool IsForwardDeclaration => OpenBraceToken == null;

        public StructTypeSyntax(SyntaxToken structKeyword, SyntaxToken name, TemplateArgumentListSyntax templateArgumentList, BaseListSyntax baseList, SyntaxToken openBraceToken, List<SyntaxNode> members, SyntaxToken closeBraceToken)
            : this(structKeyword.Kind == SyntaxKind.ClassKeyword ? SyntaxKind.ClassType : SyntaxKind.StructType,
                   structKeyword, name, templateArgumentList, baseList, openBraceToken, members, closeBraceToken)
        {
        }
    }
}
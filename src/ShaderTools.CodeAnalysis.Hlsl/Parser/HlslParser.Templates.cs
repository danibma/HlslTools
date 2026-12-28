using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.Text;
using ShaderTools.CodeAnalysis.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Syntax;
using ShaderTools.CodeAnalysis.Text;

namespace ShaderTools.CodeAnalysis.Hlsl.Parser
{
    internal partial class HlslParser
    {
        // Like C++, HLSL needs to know which names are templates to tell "a < b > (c)" from "Max<int>(c)".
        // These are the names of the templates that were declared so far, plus the built-in template methods.
        private readonly HashSet<string> _templateNames = new HashSet<string> { "Load", "Store" };

        // The names of the type parameters of the template declarations that are currently being parsed.
        private readonly List<string> _typeParameterNames = new List<string>();

        // Set to true when parsing a template declaration, where "struct Name;" is allowed.
        private bool _allowStructForwardDeclaration;

        // The index of a ">>" token of which only the first ">" was scanned, or -1.
        private int _halfScannedShiftTokenIndex = -1; // Resettable

        private TemplateDeclarationSyntax ParseTemplateDeclaration()
        {
            var templateKeyword = Match(SyntaxKind.TemplateKeyword);
            var lessThan = Match(SyntaxKind.LessThanToken);

            var typeParameterCount = _typeParameterNames.Count;
            var oldAllowStructForwardDeclaration = _allowStructForwardDeclaration;

            try
            {
                var parameters = new List<SyntaxNodeBase>();
                if (IsPossibleTemplateParameter())
                {
                    parameters.Add(ParseTemplateParameter());
                    while (Current.Kind == SyntaxKind.CommaToken)
                    {
                        parameters.Add(Match(SyntaxKind.CommaToken));
                        parameters.Add(ParseTemplateParameter());
                    }
                }

                var greaterThan = MatchGreaterThanToken();

                _allowStructForwardDeclaration = true;
                AddTemplateName();

                SyntaxNode declaration;
                if (Current.Kind == SyntaxKind.TemplateKeyword)
                    declaration = ParseTemplateDeclaration();
                else if (IsPossibleFunctionDeclaration())
                    declaration = ParseFunctionDefinitionOrDeclaration(false);
                else
                    declaration = ParseDeclarationStatement();

                return new TemplateDeclarationSyntax(templateKeyword, lessThan,
                    new SeparatedSyntaxList<TemplateParameterSyntax>(parameters),
                    greaterThan, declaration);
            }
            finally
            {
                _allowStructForwardDeclaration = oldAllowStructForwardDeclaration;
                _typeParameterNames.RemoveRange(typeParameterCount, _typeParameterNames.Count - typeParameterCount);
            }
        }

        private bool IsPossibleTemplateParameter()
        {
            return Current.Kind == SyntaxKind.TypenameKeyword
                || Current.Kind == SyntaxKind.ClassKeyword
                || Current.Kind == SyntaxKind.IdentifierToken
                || SyntaxFacts.IsPredefinedType(Current);
        }

        private TemplateParameterSyntax ParseTemplateParameter()
        {
            SyntaxToken typeKeyword = null;
            TypeSyntax type = null;
            if (Current.Kind == SyntaxKind.TypenameKeyword || Current.Kind == SyntaxKind.ClassKeyword)
                typeKeyword = NextToken();
            else
                type = ParseType(false);

            // Parameters that aren't used don't need a name.
            var name = NextTokenIf(SyntaxKind.IdentifierToken);

            if (typeKeyword != null && name != null)
                _typeParameterNames.Add(name.Text);

            var equals = NextTokenIf(SyntaxKind.EqualsToken);
            ExpressionSyntax defaultValue = null;
            if (equals != null)
                defaultValue = ParseTemplateArgument();

            return new TemplateParameterSyntax(typeKeyword, type, name, equals, defaultValue);
        }

        /// <summary>
        /// Remembers the name of the template that is about to be parsed. This happens before parsing it,
        /// because a template can use itself.
        /// </summary>
        private void AddTemplateName()
        {
            var resetPoint = GetResetPoint();
            try
            {
                ParseAttributes();
                ParseDeclarationModifiers(new List<SyntaxToken>());

                if (Current.Kind == SyntaxKind.StructKeyword || Current.Kind == SyntaxKind.ClassKeyword)
                    NextToken();
                else if (ScanType() == ScanTypeFlags.NotType)
                    return;

                while (Current.Kind == SyntaxKind.IdentifierToken)
                {
                    var name = NextToken();

                    if (Current.Kind == SyntaxKind.LessThanToken)
                        ScanTemplateArgumentList(true, out _);

                    if (Current.Kind != SyntaxKind.ColonColonToken)
                    {
                        _templateNames.Add(name.Text);
                        break;
                    }

                    NextToken();
                }
            }
            finally
            {
                Reset(ref resetPoint);
            }
        }

        private TemplateArgumentListSyntax ParseTemplateArgumentList()
        {
            var lessThan = Match(SyntaxKind.LessThanToken);

            var arguments = new List<SyntaxNodeBase>();
            if (!IsGreaterThanTokenOrShift())
            {
                arguments.Add(ParseTemplateArgument());
                while (Current.Kind == SyntaxKind.CommaToken)
                {
                    arguments.Add(Match(SyntaxKind.CommaToken));
                    arguments.Add(ParseTemplateArgument());
                }
            }

            return new TemplateArgumentListSyntax(lessThan,
                new SeparatedSyntaxList<ExpressionSyntax>(arguments),
                MatchGreaterThanToken());
        }

        /// <summary>
        /// Parses a type or a value. Names are always parsed as a type, because only the binder can tell what they are.
        /// </summary>
        private ExpressionSyntax ParseTemplateArgument()
        {
            var resetPoint = GetResetPoint();
            var modifiers = new List<SyntaxToken>();
            ParseDeclarationModifiers(modifiers);
            var isType = ScanNonArrayType(out _) != ScanTypeFlags.NotType && ScanArrayRankSpecifiers() && IsEndOfTemplateArgument();
            Reset(ref resetPoint);

            if (!isType)
                return ParseTemplateValueArgument();

            return ParseArrayType(modifiers.Count > 0 ? ParseModifiedType() : ParseType(false));
        }

        private bool ScanArrayRankSpecifiers()
        {
            ParseArrayRankSpecifiers(new List<ArrayRankSpecifierSyntax>(), true);
            return true;
        }

        private ExpressionSyntax ParseTemplateValueArgument()
        {
            var oldGreaterThanTokenIsNotOperator = _greaterThanTokenIsNotOperator;
            try
            {
                CommaIsSeparatorStack.Push(true);
                _greaterThanTokenIsNotOperator = true;
                return ParseExpression();
            }
            finally
            {
                _greaterThanTokenIsNotOperator = oldGreaterThanTokenIsNotOperator;
                CommaIsSeparatorStack.Pop();
            }
        }

        private bool IsGreaterThanTokenOrShift()
        {
            return Current.Kind == SyntaxKind.GreaterThanToken || Current.Kind == SyntaxKind.GreaterThanGreaterThanToken;
        }

        private bool IsEndOfTemplateArgument()
        {
            return Current.Kind == SyntaxKind.CommaToken || IsGreaterThanTokenOrShift();
        }

        /// <summary>
        /// Matches the ">" at the end of a template argument list. If there is a ">>" instead,
        /// as in "Foo&lt;Bar&lt;int>>", splits it into two tokens.
        /// </summary>
        private SyntaxToken MatchGreaterThanToken()
        {
            var token = Current;
            if (token.Kind != SyntaxKind.GreaterThanGreaterThanToken)
                return Match(SyntaxKind.GreaterThanToken);

            // Tokens from a macro all have the span of the whole macro reference.
            var isFromMacro = token.MacroReference != null;

            var firstRange = isFromMacro ? token.SourceRange : new SourceRange(token.SourceRange.Start, 1);
            var firstSpan = isFromMacro ? token.FileSpan : new SourceFileSpan(token.FileSpan.File, new TextSpan(token.FileSpan.Span.Start, 1));
            var secondRange = isFromMacro ? token.SourceRange : new SourceRange(token.SourceRange.Start + 1, 1);
            var secondSpan = isFromMacro ? token.FileSpan : new SourceFileSpan(token.FileSpan.File, new TextSpan(token.FileSpan.Span.Start + 1, 1));

            var first = new SyntaxToken(SyntaxKind.GreaterThanToken, SyntaxKind.BadToken, false, firstRange, firstSpan, ">", null,
                token.LeadingTrivia, Enumerable.Empty<SyntaxNode>(), token.Diagnostics, token.MacroReference, token.IsFirstTokenInMacroExpansion);
            var second = new SyntaxToken(SyntaxKind.GreaterThanToken, SyntaxKind.BadToken, false, secondRange, secondSpan, ">", null,
                Enumerable.Empty<SyntaxNode>(), token.TrailingTrivia, Enumerable.Empty<Diagnostic>(), token.MacroReference, false);

            _tokens[_tokenIndex] = first;
            _tokens.Insert(_tokenIndex + 1, second);

            return NextToken();
        }

        /// <summary>
        /// Checks if the current "&lt;" starts a template argument list that is part of a type, and if so, moves past it.
        /// Otherwise the position doesn't change.
        /// </summary>
        private bool TryScanTypeArgumentList(SyntaxToken name)
        {
            if (Current.Kind != SyntaxKind.LessThanToken)
                return false;

            var resetPoint = GetResetPoint();
            if (ScanTemplateArgumentList(_templateNames.Contains(name.Text), out _))
            {
                var tokenIndex = _tokenIndex;
                var halfScannedShiftTokenIndex = _halfScannedShiftTokenIndex;
                Reset(ref resetPoint);
                _tokenIndex = tokenIndex;
                _halfScannedShiftTokenIndex = halfScannedShiftTokenIndex;
                return true;
            }

            Reset(ref resetPoint);
            return false;
        }

        private bool IsTypeArgumentList(SyntaxToken name)
        {
            var resetPoint = GetResetPoint();
            try
            {
                return TryScanTypeArgumentList(name);
            }
            finally
            {
                Reset(ref resetPoint);
            }
        }

        /// <summary>
        /// Checks if the current "&lt;", which follows a name in an expression, starts a template argument list
        /// instead of being a less-than operator.
        /// </summary>
        private bool IsTemplateArgumentListInExpression(SyntaxToken name)
        {
            if (Current.Kind != SyntaxKind.LessThanToken)
                return false;

            var isTemplateName = _templateNames.Contains(name.Text);

            var resetPoint = GetResetPoint();
            try
            {
                if (!ScanTemplateArgumentList(isTemplateName, out var hasTypeArgument))
                    return false;

                if (Current.Kind == SyntaxKind.ColonColonToken)
                    return true;

                // "a < b > (c)" could be two comparisons, but "a < float > (c)" and "a < b > ()" can't.
                return Current.Kind == SyntaxKind.OpenParenToken
                    && (isTemplateName || hasTypeArgument || Lookahead.Kind == SyntaxKind.CloseParenToken);
            }
            finally
            {
                Reset(ref resetPoint);
            }
        }

        /// <param name="allowExpressions">
        /// If false, only names, types and literals are allowed as arguments.
        /// </param>
        /// <param name="hasTypeArgument">
        /// Whether any of the arguments can only be a type.
        /// </param>
        private bool ScanTemplateArgumentList(bool allowExpressions, out bool hasTypeArgument)
        {
            hasTypeArgument = false;

            NextToken();

            if (!IsGreaterThanTokenOrShift())
            {
                while (true)
                {
                    if (!ScanTemplateArgument(allowExpressions, ref hasTypeArgument))
                        return false;

                    if (Current.Kind != SyntaxKind.CommaToken)
                        break;

                    NextToken();
                }
            }

            if (Current.Kind == SyntaxKind.GreaterThanGreaterThanToken && _halfScannedShiftTokenIndex != _tokenIndex)
            {
                // Leave the second ">" for the template argument list that contains this one.
                _halfScannedShiftTokenIndex = _tokenIndex;
                return true;
            }

            NextToken();
            return true;
        }

        private bool ScanTemplateArgument(bool allowExpressions, ref bool hasTypeArgument)
        {
            var resetPoint = GetResetPoint();

            ParseDeclarationModifiers(new List<SyntaxToken>());

            var firstToken = Current;
            var type = ScanNonArrayType(out var lastToken);
            if (type == ScanTypeFlags.MustBeType || (type != ScanTypeFlags.NotType && allowExpressions))
                ScanArrayRankSpecifiers();
            if (type != ScanTypeFlags.NotType && IsEndOfTemplateArgument())
            {
                if (type == ScanTypeFlags.MustBeType || (firstToken == lastToken && _typeParameterNames.Contains(firstToken.Text)))
                    hasTypeArgument = true;

                // Keep the position.
                _scanStack.Pop();
                return true;
            }

            Reset(ref resetPoint);

            if (allowExpressions)
            {
                ParseTemplateValueArgument();
                return IsEndOfTemplateArgument();
            }

            if (Current.Kind == SyntaxKind.MinusToken)
                NextToken();

            if (!Current.Kind.IsLiteral() && Current.Kind != SyntaxKind.TrueKeyword && Current.Kind != SyntaxKind.FalseKeyword)
                return false;

            NextToken();
            return IsEndOfTemplateArgument();
        }

        private SizeofExpressionSyntax ParseSizeofExpression()
        {
            var sizeofKeyword = Match(SyntaxKind.SizeofKeyword);
            var openParen = Match(SyntaxKind.OpenParenToken);

            var resetPoint = GetResetPoint();
            var isType = ScanNonArrayType(out _) != ScanTypeFlags.NotType && ScanArrayRankSpecifiers() && Current.Kind == SyntaxKind.CloseParenToken;
            Reset(ref resetPoint);

            var operand = isType ? ParseArrayType(ParseType(false)) : ParseExpression();

            return new SizeofExpressionSyntax(sizeofKeyword, openParen, operand, Match(SyntaxKind.CloseParenToken));
        }
    }
}

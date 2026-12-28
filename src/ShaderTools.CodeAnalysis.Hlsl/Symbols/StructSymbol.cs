using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using ShaderTools.CodeAnalysis.Hlsl.Binding;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;
using ShaderTools.CodeAnalysis.Symbols;
using ShaderTools.CodeAnalysis.Syntax;
using ShaderTools.CodeAnalysis.Text;

namespace ShaderTools.CodeAnalysis.Hlsl.Symbols
{
    public sealed class StructSymbol : TypeSymbol, INamedTypeSymbol
    {
        // Limits for templates that never end. Each level can also make the names much longer.
        private const int MaxConstructionDepth = 64;
        private const int MaxNameLength = 1000;

        private readonly StructSymbol _definition;
        private TypeSymbol _declaredBaseType;
        private readonly int _depth;

        private List<StructSymbol> _constructedStructs;
        private List<StructSymbol> _specializations;
        private IReadOnlyList<Symbol> _constructedMembers;
        private int _constructedMemberCount;
        private bool _isConstructingMembers;

        public StructSymbol BaseType
        {
            get
            {
                var result = GetBaseTypeCore();

                // Templates can end up as their own base, for example with "struct A<T, U> : A<U, T>".
                if (Template != null)
                {
                    var baseType = result;
                    for (var i = 0; baseType != null && i <= MaxConstructionDepth; i++)
                    {
                        if (ReferenceEquals(baseType, this))
                            return null;
                        baseType = baseType.GetBaseTypeCore();
                    }
                }

                return result;
            }
        }

        private StructSymbol GetBaseTypeCore()
        {
            if (_definition == null)
                return _declaredBaseType as StructSymbol;

            var source = GetSource(out var map);
            return source._declaredBaseType?.Substitute(map) as StructSymbol;
        }

        /// <summary>
        /// The base type of a template is set later, because it can use the template itself.
        /// </summary>
        internal void SetBaseType(TypeSymbol baseType, ImmutableArray<InterfaceSymbol> baseInterfaces)
        {
            _declaredBaseType = baseType;
            BaseInterfaces = baseInterfaces;
        }

        public ImmutableArray<InterfaceSymbol> BaseInterfaces { get; private set; }

        public StructTypeSyntax Syntax { get; }

        public bool IsAnonymous { get; }

        /// <summary>
        /// The parameters if this is a template or a partial specialization of one.
        /// </summary>
        internal ImmutableArray<ITemplateParameterSymbol> TemplateParameters { get; } = ImmutableArray<ITemplateParameterSymbol>.Empty;

        /// <summary>
        /// The arguments if this is a template that is used with specific arguments, such as "Foo&lt;float>", or a specialization.
        /// </summary>
        internal ImmutableArray<TemplateArgument> TemplateArguments { get; } = ImmutableArray<TemplateArgument>.Empty;

        /// <summary>
        /// The template that this specializes, or null.
        /// </summary>
        private readonly StructSymbol _specializedTemplate;

        /// <summary>
        /// Set if this is only a forward declaration, once the struct is declared completely.
        /// </summary>
        private StructSymbol _completeDeclaration;

        internal bool IsTemplateDefinition => _definition == null && _specializedTemplate == null && TemplateParameters.Length > 0;

        /// <summary>
        /// The template that this is, specializes, or was constructed from, or null if this has nothing to do with templates.
        /// </summary>
        internal StructSymbol Template
        {
            get
            {
                var template = _definition ?? _specializedTemplate ?? (TemplateParameters.Length > 0 ? this : null);
                return template?._completeDeclaration ?? template;
            }
        }

        internal ImmutableArray<TemplateArgument> TemplateArgumentsOrParameters => IsTemplateDefinition
            ? TemplateParameters.Select(TemplateArgument.FromParameter).ToImmutableArray()
            : TemplateArguments;

        internal bool IsDependentCore
        {
            get
            {
                if (_definition != null)
                    return TemplateArguments.Any(x => x.IsDependent);

                return TemplateParameters.Length > 0
                    || (Parent as StructSymbol)?.IsDependentCore == true
                    || _declaredBaseType?.IsDependent() == true;
            }
        }

        public override Symbol OriginalDefinition => _definition != null ? GetSource(out _) : _completeDeclaration ?? this;

        public override SyntaxTreeBase SourceTree => Syntax.SyntaxTree;
        public override ImmutableArray<SourceRange> Locations => _definition != null ? OriginalDefinition.Locations : GetLocations(Syntax);
        public override ImmutableArray<SyntaxNodeBase> DeclaringSyntaxNodes => _definition != null
            ? OriginalDefinition.DeclaringSyntaxNodes
            : ImmutableArray.Create((SyntaxNodeBase) Syntax);

        internal StructSymbol(StructTypeSyntax syntax, Symbol parent, TypeSymbol baseType, ImmutableArray<InterfaceSymbol> baseInterfaces, Binder binder,
            ImmutableArray<ITemplateParameterSymbol> templateParameters, StructSymbol specializedTemplate, ImmutableArray<TemplateArgument> templateArguments)
            : base(syntax.IsClass ? SymbolKind.Class : SymbolKind.Struct, GetName(syntax, templateArguments), string.Empty, parent)
        {
            Syntax = syntax;
            _declaredBaseType = baseType;
            BaseInterfaces = baseInterfaces;
            Binder = binder;
            TemplateParameters = templateParameters;
            TemplateArguments = templateArguments;

            if (specializedTemplate != null)
            {
                _specializedTemplate = specializedTemplate;
                (specializedTemplate._specializations ?? (specializedTemplate._specializations = new List<StructSymbol>())).Add(this);
            }

            IsAnonymous = syntax.Name == null;
        }

        private StructSymbol(StructSymbol definition, ImmutableArray<TemplateArgument> templateArguments, int depth)
            : base(definition.Kind, GetName(definition.Syntax, templateArguments), string.Empty, definition.Parent)
        {
            _definition = definition;
            _depth = depth;
            Syntax = definition.Syntax;
            BaseInterfaces = definition.BaseInterfaces;
            TemplateArguments = templateArguments;
            Binder = definition.Binder.CreateConstructedStructBinder(this);
        }

        private static string GetName(StructTypeSyntax syntax, ImmutableArray<TemplateArgument> templateArguments)
        {
            if (syntax.Name == null)
                return "<anonymous struct>";

            return templateArguments.Length > 0
                ? $"{syntax.Name.Text}<{string.Join(", ", templateArguments)}>"
                : syntax.Name.Text;
        }

        private static ImmutableArray<SourceRange> GetLocations(StructTypeSyntax syntax)
        {
            return syntax.Name != null
                ? ImmutableArray.Create(syntax.Name.SourceRange)
                : ImmutableArray<SourceRange>.Empty;
        }

        /// <summary>
        /// Called when a template that was only declared ("template&lt;typename T> struct Foo;") gets its members.
        /// </summary>
        internal void SetCompleteDeclaration(StructSymbol declaration)
        {
            _completeDeclaration = declaration;

            if (_specializations != null)
                declaration._specializations = _specializations;

            // Default arguments are usually only on the first declaration.
            var arguments = declaration.TemplateArgumentsOrParameters;
            var map = new TemplateMap(TemplateParameters, arguments);
            for (var i = 0; i < TemplateParameters.Length && i < declaration.TemplateParameters.Length; i++)
                if (declaration.TemplateParameters[i].Default == null)
                    declaration.TemplateParameters[i].Default = TemplateParameters[i].Default?.Substitute(map);
        }

        /// <summary>
        /// Uses this template with specific arguments.
        /// </summary>
        internal TypeSymbol Construct(ImmutableArray<TemplateArgument> arguments, int depth = 0)
        {
            if (_completeDeclaration != null)
                return _completeDeclaration.Construct(arguments, depth);

            // "Foo<T>" inside Foo itself.
            if (arguments.SequenceEqual(TemplateArgumentsOrParameters))
                return this;

            if (depth > MaxConstructionDepth || arguments.Sum(x => x.Name.Length) > MaxNameLength)
                return TypeFacts.Dependent;

            if (_constructedStructs == null)
                _constructedStructs = new List<StructSymbol>();

            var result = _constructedStructs.FirstOrDefault(x => x.TemplateArguments.SequenceEqual(arguments));
            if (result == null)
            {
                result = new StructSymbol(this, arguments, depth);
                _constructedStructs.Add(result);
            }
            return result;
        }

        internal TypeSymbol SubstituteCore(TemplateMap map)
        {
            if (_definition != null)
            {
                var arguments = TemplateArguments.Select(x => x.Substitute(map)).ToImmutableArray();
                return arguments.SequenceEqual(TemplateArguments) ? this : _definition.Construct(arguments, map.Depth);
            }

            if (TemplateParameters.Any(map.Contains))
            {
                var template = Template;
                var arguments = TemplateArgumentsOrParameters.Select(x => x.Substitute(map)).ToImmutableArray();
                return template.Construct(arguments, map.Depth);
            }

            // The members of structs that are nested in a template aren't substituted.
            return IsDependentCore ? TypeFacts.Dependent : this;
        }

        /// <summary>
        /// Gets the template or specialization that has the members for the current arguments.
        /// </summary>
        private StructSymbol GetSource(out TemplateMap map)
        {
            var template = Template;

            StructSymbol result = null;
            map = null;
            foreach (var specialization in template._specializations ?? Enumerable.Empty<StructSymbol>())
            {
                // Specializations with fewer parameters are for more specific arguments.
                if (result != null && result.TemplateParameters.Length <= specialization.TemplateParameters.Length)
                    continue;

                var specializationMap = TemplateDeduction.Match(specialization.TemplateParameters, specialization.TemplateArguments, TemplateArguments, _depth + 1);
                if (specializationMap == null)
                    continue;

                result = specialization;
                map = specializationMap;
            }

            if (result != null)
                return result;

            map = new TemplateMap(template.TemplateParameters, TemplateArguments, _depth + 1);
            return template;
        }

        /// <summary>
        /// Gets the specialization or template that a method defined as "Foo&lt;...>::Method" belongs to.
        /// </summary>
        internal StructSymbol GetMethodOwner() => _definition != null ? GetSource(out _) : this;

        private protected override IReadOnlyList<Symbol> GetMemberList()
        {
            if (_definition == null)
                return base.GetMemberList();

            // Members that are needed to find out what those same members are.
            if (_isConstructingMembers)
                return ImmutableArray<Symbol>.Empty;

            // More members can be added later if the template uses itself.
            var source = GetSource(out var map);
            var members = source.Members;
            if (_constructedMembers != null && _constructedMemberCount == members.Length)
                return _constructedMembers;

            _isConstructingMembers = true;
            try
            {
                _constructedMembers = members.Select(x => ConstructMember(x, map)).ToList();
                _constructedMemberCount = members.Length;
            }
            finally
            {
                _isConstructingMembers = false;
            }

            return _constructedMembers;
        }

        private Symbol ConstructMember(Symbol member, TemplateMap map)
        {
            switch (member)
            {
                case FieldSymbol field:
                    return new ConstructedFieldSymbol(field, this, field.ValueType.Substitute(map));
                case FunctionSymbol method:
                    return new ConstructedFunctionSymbol(method, this, map, false);
                case TypeAliasSymbol alias:
                    return new TypeAliasSymbol(alias, alias.ValueType.Substitute(map));
                default:
                    return member;
            }
        }

        public override IEnumerable<T> LookupMembers<T>(string name)
        {
            var result = base.LookupMembers<T>(name);

            var baseType = BaseType;
            if (baseType != null)
                result = result.Concat(baseType.LookupMembers<T>(name));

            foreach (var baseInterface in BaseInterfaces)
                result = result.Concat(baseInterface.LookupMembers<T>(name));

            return result;
        }

        private bool Equals(StructSymbol other)
        {
            if (Template != null || other.Template != null)
                return ReferenceEquals(Template, other.Template)
                    && TemplateArgumentsOrParameters.SequenceEqual(other.TemplateArgumentsOrParameters);

            return base.Equals(other)
                   && Equals(BaseType, other.BaseType)
                   && BaseInterfaces.Length == other.BaseInterfaces.Length
                   && BaseInterfaces.Zip(other.BaseInterfaces, (x, y) => x.Equals(y)).All(x => x);
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            return obj.GetType() == GetType() && Equals((StructSymbol)obj);
        }

        public override int GetHashCode()
        {
            if (Template != null)
                return (Syntax.Name?.Text ?? string.Empty).GetHashCode();

            unchecked
            {
                int hashCode = base.GetHashCode();
                hashCode = (hashCode * 397) ^ (BaseType?.GetHashCode() ?? 0);
                hashCode = (hashCode * 397) ^ BaseInterfaces.GetHashCode();
                return hashCode;
            }
        }
    }
}

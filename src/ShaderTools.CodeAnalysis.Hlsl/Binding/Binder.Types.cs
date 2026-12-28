using System;
using System.Collections.Immutable;
using System.Linq;
using ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes;
using ShaderTools.CodeAnalysis.Hlsl.Diagnostics;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;
using ShaderTools.CodeAnalysis.Hlsl.Syntax;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding
{
    internal partial class Binder
    {
        private BoundType BindType(TypeSyntax syntax, Symbol parent)
        {
            switch (syntax.Kind)
            {
                case SyntaxKind.PredefinedScalarType:
                    return BindScalarType((ScalarTypeSyntax) syntax);
                case SyntaxKind.PredefinedVectorType:
                    return BindVectorType((VectorTypeSyntax) syntax);
                case SyntaxKind.PredefinedGenericVectorType:
                    return BindGenericVectorType((GenericVectorTypeSyntax) syntax);
                case SyntaxKind.PredefinedMatrixType:
                    return BindMatrixType((MatrixTypeSyntax) syntax);
                case SyntaxKind.PredefinedGenericMatrixType:
                    return BindGenericMatrixType((GenericMatrixTypeSyntax) syntax);
                case SyntaxKind.PredefinedObjectType:
                    return new BoundObjectType(BindObjectType((PredefinedObjectTypeSyntax) syntax));
                case SyntaxKind.StructType:
                case SyntaxKind.ClassType:
                    {
                        // Inline struct.
                        return BindStructDeclaration((StructTypeSyntax) syntax, parent);
                    }
                case SyntaxKind.IdentifierName:
                    {
                        var identifierName = (IdentifierNameSyntax) syntax;
                        var symbols = LookupTypeSymbol(identifierName.Name).ToImmutableArray();
                        if (symbols.Length == 0)
                        {
                            Diagnostics.ReportUndeclaredType(syntax);
                            return new BoundUnknownType();
                        }

                        if (symbols.Length > 1)
                            Diagnostics.ReportAmbiguousType(identifierName.Name, symbols);

                        var symbol = symbols.First();
                        var type = BindTemplateArguments(symbol, identifierName.Name, identifierName.TemplateArgumentList);
                        if (type == null)
                            return new BoundUnknownType();

                        // Keep typedef names.
                        return new BoundName(symbol is TypeAliasSymbol && identifierName.TemplateArgumentList == null ? symbol : type);
                    }
                case SyntaxKind.QualifiedName:
                    {
                        var qualifiedName = (QualifiedNameSyntax) syntax;
                        return (BoundType) BindQualifiedMember(qualifiedName, true, false);
                    }
                case SyntaxKind.ArrayType:
                    {
                        var arrayType = (ArrayTypeSyntax) syntax;
                        var elementType = Bind(arrayType.ElementType, x => BindType(x, parent)).TypeSymbol;
                        var type = BindArrayRankSpecifiers(arrayType.ArrayRankSpecifiers, elementType);
                        return elementType.IsError() ? new BoundUnknownType() : (BoundType) new BoundName(type);
                    }
                case SyntaxKind.ModifiedType:
                    {
                        var modifiedType = (ModifiedTypeSyntax) syntax;
                        return Bind(modifiedType.Type, x => BindType(x, parent));
                    }
                default:
                    throw new InvalidOperationException(syntax.Kind.ToString());
            }
        }

        /// <summary>
        /// Binds names like "Namespace::Struct" and "Struct::StaticField".
        /// </summary>
        private BoundExpression BindQualifiedMember(QualifiedNameSyntax qualifiedName, bool allowTypes, bool allowVariables)
        {
            var container = LookupContainer(qualifiedName.Left);

            var error = allowTypes ? new BoundUnknownType() : (BoundExpression) new BoundErrorExpression();

            if (container == null)
                return error;

            var name = qualifiedName.Right.Name;

            var symbols = container.Members
                .Where(x => x.Name == name.Text && ((allowTypes && x is TypeSymbol) || (allowVariables && x is VariableSymbol)))
                .ToImmutableArray();

            if (symbols.Length == 0)
            {
                if (container is TypeSymbol containerType && containerType.IsDependent())
                {
                    if (!allowTypes)
                        return Bind(qualifiedName.Right, x => new BoundErrorExpression(TypeFacts.Dependent));

                    var memberType = BindTemplateArguments(TemplateFacts.CreateMemberType(containerType, name.Text), name, qualifiedName.Right.TemplateArgumentList);
                    return Bind(qualifiedName.Right, x => new BoundName(memberType));
                }

                if (allowTypes)
                    Diagnostics.ReportUndeclaredType(qualifiedName);
                else
                    Diagnostics.ReportVariableNotDeclared(name);
                return error;
            }

            if (symbols[0] is VariableSymbol variable)
            {
                if (symbols.Length > 1)
                    Diagnostics.ReportAmbiguousName(name, symbols.OfType<VariableSymbol>().ToImmutableArray());

                return Bind(qualifiedName.Right, x => new BoundVariableExpression(variable));
            }

            if (symbols.Length > 1)
                Diagnostics.ReportAmbiguousType(name, symbols.OfType<TypeSymbol>().ToImmutableArray());

            var type = BindTemplateArguments((TypeSymbol) symbols[0], name, qualifiedName.Right.TemplateArgumentList);
            if (type == null)
                return error;

            var symbol = symbols[0] is TypeAliasSymbol && qualifiedName.Right.TemplateArgumentList == null ? symbols[0] : type;

            Bind(qualifiedName.Right, x => new BoundName(symbol));

            return new BoundName(symbol);
        }

        private BoundScalarType BindScalarType(ScalarTypeSyntax node)
        {
            var scalarType = TypeFacts.GetScalarType(node);
            switch (scalarType)
            {
                case ScalarType.Void:
                    return new BoundScalarType(IntrinsicTypes.Void);
                case ScalarType.Bool:
                    return new BoundScalarType(IntrinsicTypes.Bool);
                case ScalarType.Int:
                    return new BoundScalarType(IntrinsicTypes.Int);
                case ScalarType.Uint:
                    return new BoundScalarType(IntrinsicTypes.Uint);
                case ScalarType.Int64_t:
                    return new BoundScalarType(IntrinsicTypes.Int64_t);
                case ScalarType.Uint64_t:
                    return new BoundScalarType(IntrinsicTypes.Uint64_t);
                case ScalarType.Int16_t:
                    return new BoundScalarType(IntrinsicTypes.Int16_t);
                case ScalarType.Uint16_t:
                    return new BoundScalarType(IntrinsicTypes.Uint16_t);
                case ScalarType.Float16_t:
					return new BoundScalarType(IntrinsicTypes.Float16_t);
				case ScalarType.Half:
                    return new BoundScalarType(IntrinsicTypes.Half);
                case ScalarType.Float:
                    return new BoundScalarType(IntrinsicTypes.Float);
                case ScalarType.Double:
                    return new BoundScalarType(IntrinsicTypes.Double);
                case ScalarType.Min16Float:
                    return new BoundScalarType(IntrinsicTypes.Min16Float);
                case ScalarType.Min10Float:
                    return new BoundScalarType(IntrinsicTypes.Min10Float);
                case ScalarType.Min16Int:
                    return new BoundScalarType(IntrinsicTypes.Min16Int);
                case ScalarType.Min12Int:
                    return new BoundScalarType(IntrinsicTypes.Min12Int);
                case ScalarType.Min16Uint:
                    return new BoundScalarType(IntrinsicTypes.Min16Uint);
                case ScalarType.String:
                    return new BoundScalarType(IntrinsicTypes.String);
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private BoundVectorType BindVectorType(VectorTypeSyntax node)
        {
            var vectorType = TypeFacts.GetVectorType(node.TypeToken.Kind);
            var scalarType = vectorType.Item1;
            var numComponents = vectorType.Item2;

            return new BoundVectorType(IntrinsicTypes.GetVectorType(scalarType, numComponents));
        }

        private BoundGenericVectorType BindGenericVectorType(GenericVectorTypeSyntax node)
        {
            var scalarType = Bind(node.ScalarType, x => BindType(x, null));

            return new BoundGenericVectorType(
                BindNumericType(node, scalarType, x => TemplateFacts.CreateVectorType(x, BindTemplateArgument(node.Size))),
                scalarType);
        }

        /// <summary>
        /// Checks the first argument of "vector&lt;...>" and "matrix&lt;...>".
        /// </summary>
        private TypeSymbol BindNumericType(TypeSyntax node, BoundType scalarType, Func<TemplateArgument, TypeSymbol> createType)
        {
            var type = scalarType.TypeSymbol.GetUnderlyingType();
            var result = createType(TemplateArgument.FromType(type));

            if (type.IsError() || type.IsDependent() || type is IntrinsicScalarTypeSymbol)
                return result;

            Diagnostics.ReportInvalidType(node);
            return TypeFacts.Unknown;
        }

        private BoundMatrixType BindMatrixType(MatrixTypeSyntax node)
        {
            var matrixType = TypeFacts.GetMatrixType(node.TypeToken.Kind);
            var scalarType = matrixType.Item1;
            var numRows = matrixType.Item2;
            var numCols = matrixType.Item3;

            return new BoundMatrixType(IntrinsicTypes.GetMatrixType(scalarType, numRows, numCols));
        }

        private BoundGenericMatrixType BindGenericMatrixType(GenericMatrixTypeSyntax node)
        {
            var scalarType = Bind(node.ScalarType, x => BindType(x, null));

            return new BoundGenericMatrixType(
                BindNumericType(node, scalarType, x => TemplateFacts.CreateMatrixType(x, BindTemplateArgument(node.Rows), BindTemplateArgument(node.Cols))),
                scalarType);
        }

        private IntrinsicObjectTypeSymbol BindObjectType(PredefinedObjectTypeSyntax node)
        {
            if (node.ObjectTypeToken.ContextualKind == SyntaxKind.ConstantBufferKeyword)
            {
                return IntrinsicTypes.CreateObjectType(PredefinedObjectType.ConstantBuffer, BindValueType(node));
            }

            var predefinedObjectType = SyntaxFacts.GetPredefinedObjectType(node.ObjectTypeToken.Kind);
            switch (predefinedObjectType)
            {
                case PredefinedObjectType.Buffer:
                case PredefinedObjectType.Texture1D:
                case PredefinedObjectType.Texture1DArray:
                case PredefinedObjectType.Texture2D:
                case PredefinedObjectType.Texture2DArray:
                case PredefinedObjectType.Texture3D:
                case PredefinedObjectType.TextureCube:
                case PredefinedObjectType.TextureCubeArray:
                case PredefinedObjectType.Texture2DMS:
                case PredefinedObjectType.Texture2DMSArray:
                case PredefinedObjectType.RWBuffer:
                case PredefinedObjectType.RasterizerOrderedBuffer:
                case PredefinedObjectType.RWTexture1D:
                case PredefinedObjectType.RWTexture1DArray:
                case PredefinedObjectType.RWTexture2D:
                case PredefinedObjectType.RWTexture2DArray:
                case PredefinedObjectType.RWTexture3D:
                case PredefinedObjectType.RasterizerOrderedTexture1D:
                case PredefinedObjectType.RasterizerOrderedTexture1DArray:
                case PredefinedObjectType.RasterizerOrderedTexture2D:
                case PredefinedObjectType.RasterizerOrderedTexture2DArray:
                case PredefinedObjectType.RasterizerOrderedTexture3D:
                    return IntrinsicTypes.CreateObjectType(predefinedObjectType, BindTextureValueType(node));
                case PredefinedObjectType.AppendStructuredBuffer:
                case PredefinedObjectType.ConsumeStructuredBuffer:
                case PredefinedObjectType.StructuredBuffer:
                case PredefinedObjectType.RWStructuredBuffer:
                case PredefinedObjectType.RasterizerOrderedStructuredBuffer:
                case PredefinedObjectType.InputPatch:
                case PredefinedObjectType.OutputPatch:
                case PredefinedObjectType.PointStream:
                case PredefinedObjectType.LineStream:
                case PredefinedObjectType.TriangleStream:
                    return IntrinsicTypes.CreateObjectType(predefinedObjectType, BindValueType(node));
                case PredefinedObjectType.ByteAddressBuffer:
                    return IntrinsicTypes.ByteAddressBuffer;
                case PredefinedObjectType.RayQuery:
                    // RayQuery<RAY_FLAGS> - the template argument is a constant flags expression rather
                    // than a type, and does not affect the available members, so it is intentionally
                    // not bound here. The single RayQuery symbol carries all of its methods.
                    return IntrinsicTypes.RayQuery;
                case PredefinedObjectType.BlendState:
                    return IntrinsicTypes.BlendState;
                case PredefinedObjectType.DepthStencilState:
                    return IntrinsicTypes.DepthStencilState;
                case PredefinedObjectType.RasterizerState:
                    return IntrinsicTypes.RasterizerState;
                case PredefinedObjectType.RasterizerOrderedByteAddressBuffer:
                    return IntrinsicTypes.RasterizerOrderedByteAddressBuffer;
                case PredefinedObjectType.RWByteAddressBuffer:
                    return IntrinsicTypes.RWByteAddressBuffer;
                case PredefinedObjectType.Sampler:
                    return IntrinsicTypes.Sampler;
                case PredefinedObjectType.Sampler1D:
                    return IntrinsicTypes.Sampler1D;
                case PredefinedObjectType.Sampler2D:
                    return IntrinsicTypes.Sampler2D;
                case PredefinedObjectType.Sampler3D:
                    return IntrinsicTypes.Sampler3D;
                case PredefinedObjectType.SamplerCube:
                    return IntrinsicTypes.SamplerCube;
                case PredefinedObjectType.SamplerState:
                    return IntrinsicTypes.SamplerState;
                case PredefinedObjectType.SamplerComparisonState:
                    return IntrinsicTypes.SamplerComparisonState;
                case PredefinedObjectType.Texture:
                    return IntrinsicTypes.LegacyTexture;
                case PredefinedObjectType.GeometryShader:
                    return IntrinsicTypes.GeometryShader;
                case PredefinedObjectType.PixelShader:
                    return IntrinsicTypes.PixelShader;
                case PredefinedObjectType.VertexShader:
                    return IntrinsicTypes.VertexShader;
                default:
                    throw new InvalidOperationException(predefinedObjectType.ToString());
            }
        }

        private TypeSymbol BindTextureValueType(PredefinedObjectTypeSyntax node)
        {
            if (node.TemplateArgumentList == null)
                return IntrinsicTypes.Float4;

            var valueType = BindValueType(node);

            if (!(valueType is IntrinsicScalarTypeSymbol)
                && !(valueType is IntrinsicVectorTypeSymbol)
                && !valueType.IsError()
                && !valueType.IsDependent()
                && node.TemplateArgumentList.Arguments[0] is TypeSyntax valueTypeSyntax)
                Diagnostics.ReportInvalidType(valueTypeSyntax);

            return valueType;
        }

        /// <summary>
        /// Binds the type in "StructuredBuffer&lt;Type>".
        /// </summary>
        private TypeSymbol BindValueType(PredefinedObjectTypeSyntax node)
        {
            if (!(node.TemplateArgumentList?.Arguments.FirstOrDefault() is TypeSyntax valueTypeSyntax))
                return TypeFacts.Unknown;

            // Modifiers such as "snorm" don't change the type.
            if (valueTypeSyntax is ModifiedTypeSyntax modifiedType)
                valueTypeSyntax = modifiedType.Type;

            return Bind(valueTypeSyntax, x => BindType(x, null)).TypeSymbol.GetUnderlyingType();
        }
    }
}
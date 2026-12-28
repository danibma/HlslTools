using System;
using ShaderTools.CodeAnalysis.Hlsl.Binding.BoundNodes;
using ShaderTools.CodeAnalysis.Hlsl.Symbols;

namespace ShaderTools.CodeAnalysis.Hlsl.Binding
{
    /// <summary>
    /// Calculates the integer and boolean expressions that can be used as template arguments.
    /// </summary>
    internal static class ConstantEvaluator
    {
        /// <summary>
        /// Returns null if the value isn't known.
        /// </summary>
        public static long? Evaluate(BoundExpression expression, Func<VariableSymbol, long?> getConstant)
        {
            switch (expression)
            {
                case BoundLiteralExpression literal:
                    switch (literal.Value)
                    {
                        case bool value:
                            return value ? 1 : 0;
                        case int value:
                            return value;
                        case uint value:
                            return value;
                        case long value:
                            return value;
                        default:
                            return null;
                    }

                case BoundVariableExpression variable:
                    return variable.Symbol != null ? getConstant?.Invoke(variable.Symbol) : null;

                case BoundConversionExpression conversion:
                    return conversion.Type is IntrinsicScalarTypeSymbol scalarType && !scalarType.ScalarType.IsFloat() && scalarType.ScalarType != ScalarType.Bool
                        ? Evaluate(conversion.Expression, getConstant)
                        : null;

                case BoundConditionalExpression conditional:
                    var condition = Evaluate(conditional.Condition, getConstant);
                    if (condition == null)
                        return null;
                    return Evaluate(condition != 0 ? conditional.Consequence : conditional.Alternative, getConstant);

                case BoundUnaryExpression unary:
                    var operand = Evaluate(unary.Expression, getConstant);
                    if (operand == null)
                        return null;
                    switch (unary.OperatorKind)
                    {
                        case UnaryOperatorKind.Plus:
                            return operand;
                        case UnaryOperatorKind.Minus:
                            return unchecked(-operand);
                        case UnaryOperatorKind.LogicalNot:
                            return operand == 0 ? 1 : 0;
                        case UnaryOperatorKind.BitwiseNot:
                            return ~operand;
                        default:
                            return null;
                    }

                case BoundBinaryExpression binary:
                    var left = Evaluate(binary.Left, getConstant);
                    var right = Evaluate(binary.Right, getConstant);
                    return left != null && right != null
                        ? Evaluate(binary.OperatorKind, left.Value, right.Value)
                        : null;

                default:
                    return null;
            }
        }

        private static long? Evaluate(BinaryOperatorKind operatorKind, long left, long right)
        {
            unchecked
            {
                switch (operatorKind)
                {
                    case BinaryOperatorKind.Multiply:
                        return left * right;
                    case BinaryOperatorKind.Divide:
                        return right != 0 && right != -1 ? left / right : (long?) null;
                    case BinaryOperatorKind.Modulo:
                        return right != 0 && right != -1 ? left % right : (long?) null;
                    case BinaryOperatorKind.Add:
                        return left + right;
                    case BinaryOperatorKind.Subtract:
                        return left - right;
                    case BinaryOperatorKind.LeftShift:
                        return left << (int) right;
                    case BinaryOperatorKind.RightShift:
                        return left >> (int) right;
                    case BinaryOperatorKind.Less:
                        return left < right ? 1 : 0;
                    case BinaryOperatorKind.Greater:
                        return left > right ? 1 : 0;
                    case BinaryOperatorKind.LessEqual:
                        return left <= right ? 1 : 0;
                    case BinaryOperatorKind.GreaterEqual:
                        return left >= right ? 1 : 0;
                    case BinaryOperatorKind.Equal:
                        return left == right ? 1 : 0;
                    case BinaryOperatorKind.NotEqual:
                        return left != right ? 1 : 0;
                    case BinaryOperatorKind.BitwiseAnd:
                        return left & right;
                    case BinaryOperatorKind.BitwiseXor:
                        return left ^ right;
                    case BinaryOperatorKind.BitwiseOr:
                        return left | right;
                    case BinaryOperatorKind.LogicalAnd:
                        return left != 0 && right != 0 ? 1 : 0;
                    case BinaryOperatorKind.LogicalOr:
                        return left != 0 || right != 0 ? 1 : 0;
                    default:
                        return null;
                }
            }
        }
    }
}

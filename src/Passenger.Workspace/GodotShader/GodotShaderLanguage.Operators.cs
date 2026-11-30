namespace Passenger.Workspace.GodotShader;

/// <summary>Godot's checks of an operator's operands and the type it gives (shader_language.cpp's _validate_operator, MIT), and
/// its working out of an operator on constants, as Godot folds them.</summary>
public sealed partial class GodotShaderLanguage
{
    private bool ValidateOperator(BlockNode? pBlock, FunctionInfo pFunctionInfo, OperatorNode pOp, bool setsStructName = false)
    {
        bool valid = false;
        DataType retType = DataType.Void;
        int retSize = 0;
        string retStructName = "";

        switch (pOp.Op)
        {
            case Operator.Equal:
            case Operator.NotEqual:
                {
                    if (HoldsArray(pOp, 2))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    DataType nb = pOp.Arguments[1].GetDatatype();
                    valid = na == nb;
                    retType = DataType.Bool;
                }
                break;
            case Operator.Less:
            case Operator.LessEqual:
            case Operator.Greater:
            case Operator.GreaterEqual:
                {
                    if (HoldsArray(pOp, 2))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    DataType nb = pOp.Arguments[1].GetDatatype();

                    valid = na == nb && (na == DataType.Uint || na == DataType.Int || na == DataType.Float);
                    retType = DataType.Bool;

                }
                break;
            case Operator.And:
            case Operator.Or:
                {
                    if (HoldsArray(pOp, 2))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    DataType nb = pOp.Arguments[1].GetDatatype();

                    valid = na == nb && na == DataType.Bool;
                    retType = DataType.Bool;

                }
                break;
            case Operator.Not:
                {
                    if (HoldsArray(pOp, 1))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    valid = na == DataType.Bool;
                    retType = DataType.Bool;

                }
                break;
            case Operator.Increment:
            case Operator.Decrement:
            case Operator.PostIncrement:
            case Operator.PostDecrement:
            case Operator.Negate:
                {
                    if (HoldsArray(pOp, 1))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    valid = na > DataType.Bvec4 && na < DataType.Mat2;
                    retType = na;
                }
                break;
            case Operator.Add:
            case Operator.Sub:
            case Operator.Mul:
            case Operator.Div:
                {
                    if (HoldsArray(pOp, 2))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    DataType nb = pOp.Arguments[1].GetDatatype();

                    if (na > nb)
                    {
                        //make things easier;
                        (na, nb) = (nb, na);
                    }

                    if (na == nb)
                    {
                        valid = IsArithmetic(na);
                        retType = na;
                    }
                    else if (AppliesToEach(na, nb))
                    {
                        valid = true;
                        retType = nb;
                    }
                    else if (pOp.Op == Operator.Mul && VectorByMatrix(na, nb))
                    {
                        valid = true;
                        retType = na;
                    }
                }
                break;
            case Operator.AssignMod:
            case Operator.Mod:
            case Operator.AssignShiftLeft:
            case Operator.AssignShiftRight:
            case Operator.ShiftLeft:
            case Operator.ShiftRight:
                {
                    if (HoldsArray(pOp, 2))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    if (IntegerOperands(na, pOp.Arguments[1].GetDatatype()))
                    {
                        valid = true;
                        retType = na;
                    }
                }
                break;
            case Operator.Assign:
                {
                    int sa = ArraySize(pOp.Arguments[0]);
                    if (sa != ArraySize(pOp.Arguments[1]))
                    {
                        break; // don't accept arrays if their sizes are not equal
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    DataType nb = pOp.Arguments[1].GetDatatype();
                    if (na == DataType.Struct || nb == DataType.Struct)
                    {
                        valid = pOp.Arguments[0].GetDatatypeName() == pOp.Arguments[1].GetDatatypeName();
                    }
                    else
                    {
                        valid = na == nb;
                    }
                    retType = na;
                    retSize = sa;
                }
                break;
            case Operator.AssignAdd:
            case Operator.AssignSub:
            case Operator.AssignMul:
            case Operator.AssignDiv:
                {
                    if (HoldsArray(pOp, 2))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    DataType nb = pOp.Arguments[1].GetDatatype();

                    if (na == nb)
                    {
                        valid = IsArithmetic(na);
                        retType = na;
                    }
                    else if (AppliesToEach(nb, na) || (pOp.Op == Operator.AssignMul && VectorByMatrix(na, nb)))
                    {
                        valid = true;
                        retType = na;
                    }
                }
                break;
            case Operator.AssignBitAnd:
            case Operator.AssignBitOr:
            case Operator.AssignBitXor:
            case Operator.BitAnd:
            case Operator.BitOr:
            case Operator.BitXor:
                {
                    if (HoldsArray(pOp, 2))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    DataType nb = pOp.Arguments[1].GetDatatype();

                    if (na > nb && pOp.Op >= Operator.BitAnd)
                    {
                        //can swap for non assign
                        (na, nb) = (nb, na);
                    }

                    if (IntegerOperands(na, nb))
                    {
                        valid = true;
                        retType = na;
                    }
                }
                break;
            case Operator.BitInvert:
                { //unaries
                    if (HoldsArray(pOp, 1))
                    {
                        break;
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    valid = na >= DataType.Int && na < DataType.Float;
                    retType = na;
                }
                break;
            case Operator.SelectIf:
                {
                    int sa = ArraySize(pOp.Arguments[1]);
                    if (sa != ArraySize(pOp.Arguments[2]))
                    {
                        break; // don't accept arrays if their sizes are not equal
                    }

                    DataType na = pOp.Arguments[0].GetDatatype();
                    DataType nb = pOp.Arguments[1].GetDatatype();
                    DataType nc = pOp.Arguments[2].GetDatatype();

                    bool isSame = false;
                    if (nb == nc)
                    {
                        isSame = true;

                        if (nb == DataType.Struct)
                        {
                            string tb = pOp.Arguments[1].GetDatatypeName();
                            string tc = pOp.Arguments[2].GetDatatypeName();

                            if (tb != tc)
                            {
                                break;
                            }

                            retStructName = tb;
                        }
                    }

                    valid = na == DataType.Bool && isSame && !IsSamplerType(nb);
                    retType = nb;
                    retSize = sa;
                }
                break;
            default:
                {
                    return false;
                }
        }

        pOp.ReturnCache = retType;
        pOp.ReturnArraySize = retSize;
        if (setsStructName)
        {
            pOp.StructName = retStructName;
        }

        if (valid)
        {
            if (pOp.Arguments[0].GetDatatype() == DataType.Struct)
            {
                return true; // Only applies on ==/!= operators for structs.
            }

            if (pBlock == null || pBlock.UseOpEval)
            {
                // Need to be placed here and not in the `reduceExpression` because otherwise expressions like `1 + 2 / 2` will not work correctly.
                valid = EvalOperator(pBlock, pFunctionInfo, pOp);
            }
        }

        return valid;
    }

    /// <summary>An operand's array size, 0 for a value that is no array or an element of one.</summary>
    private static int ArraySize(Node operand) => operand.IsIndexed() ? 0 : operand.GetArraySize();

    /// <summary>Whether any of an operator's first operands is an array, which no operator but assignment and selection takes.</summary>
    private static bool HoldsArray(OperatorNode op, int operands)
    {
        for (int i = 0; i < operands; i++)
        {
            if (ArraySize(op.Arguments[i]) > 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether arithmetic takes a type with itself: a number, vector or matrix, but no boolean.</summary>
    private static bool IsArithmetic(DataType type) => type > DataType.Bvec4 && type <= DataType.Mat4;

    /// <summary>Whether a scalar is applied to each part of a vector or matrix of its kind.</summary>
    private static bool AppliesToEach(DataType scalar, DataType whole) => scalar switch
    {
        DataType.Int => whole is DataType.Ivec2 or DataType.Ivec3 or DataType.Ivec4,
        DataType.Uint => whole is DataType.Uvec2 or DataType.Uvec3 or DataType.Uvec4,
        DataType.Float => whole is DataType.Vec2 or DataType.Vec3 or DataType.Vec4 or DataType.Mat2 or DataType.Mat3 or DataType.Mat4,
        _ => false,
    };

    /// <summary>Whether a vector and a matrix are of one size, so the vector multiplied by it is one again.</summary>
    private static bool VectorByMatrix(DataType vector, DataType matrix) =>
        (vector, matrix) is (DataType.Vec2, DataType.Mat2) or (DataType.Vec3, DataType.Mat3) or (DataType.Vec4, DataType.Mat4);

    /// <summary>Whether an integer operator (%, shifts, bitwise) takes two operands, giving the first's type: integers of one
    /// signedness, a scalar applied to each part of a vector, vectors of one size.</summary>
    private static bool IntegerOperands(DataType na, DataType nb) => na is >= DataType.Int and <= DataType.Uvec4 && (nb == na || AppliesToEach(nb, na));

    private List<Scalar> GetNodeValues(BlockNode? pBlock, FunctionInfo pFunctionInfo, Node pNode)
    {
        List<Scalar> result = [];

        switch (pNode.Type)
        {
            case NodeType.Variable:
                {
                    IdentifierFound found = new() { WantsValues = true };
                    if (FindIdentifier(pBlock, false, pFunctionInfo, ((VariableNode)pNode).Name, found) && found.ConstantValues != null)
                    {
                        result = found.ConstantValues;
                    }
                }
                break;
            default:
                {
                    result = pNode.GetValues();
                }
                break;
        }

        return result;
    }

    private bool EvalOperator(BlockNode? pBlock, FunctionInfo pFunctionInfo, OperatorNode pOp)
    {
        bool isValid = true;

        switch (pOp.Op)
        {
            case Operator.Equal:
            case Operator.NotEqual:
            case Operator.Less:
            case Operator.LessEqual:
            case Operator.Greater:
            case Operator.GreaterEqual:
            case Operator.And:
            case Operator.Or:
            case Operator.Add:
            case Operator.Sub:
            case Operator.Mul:
            case Operator.Div:
            case Operator.Mod:
            case Operator.ShiftLeft:
            case Operator.ShiftRight:
            case Operator.BitAnd:
            case Operator.BitOr:
            case Operator.BitXor:
                {
                    DataType a = pOp.Arguments[0].GetDatatype();
                    DataType b = pOp.Arguments[1].GetDatatype();

                    bool isOpVecTransform = false;
                    if (pOp.Op == Operator.Mul)
                    {
                        DataType ta = a;
                        DataType tb = b;

                        if (ta > tb)
                        {
                            (ta, tb) = (tb, ta);
                        }
                        if (ta == DataType.Vec2 && tb == DataType.Mat2)
                        {
                            isOpVecTransform = true;
                        }
                        else if (ta == DataType.Vec3 && tb == DataType.Mat3)
                        {
                            isOpVecTransform = true;
                        }
                        else if (ta == DataType.Vec4 && tb == DataType.Mat4)
                        {
                            isOpVecTransform = true;
                        }
                    }

                    List<Scalar> va = GetNodeValues(pBlock, pFunctionInfo, pOp.Arguments[0]);
                    List<Scalar> vb = GetNodeValues(pBlock, pFunctionInfo, pOp.Arguments[1]);

                    if (isOpVecTransform)
                    {
                        pOp.Values = EvalVectorTransform(va, vb, a, b, pOp.GetDatatype());
                    }
                    else
                    {
                        pOp.Values = EvalVector(va, vb, a, b, pOp.GetDatatype(), pOp.Op, ref isValid);
                    }
                }
                break;
            case Operator.Not:
            case Operator.Negate:
            case Operator.BitInvert:
                {
                    pOp.Values = EvalUnaryVector(GetNodeValues(pBlock, pFunctionInfo, pOp.Arguments[0]), pOp.GetDatatype(), pOp.Op);
                }
                break;
            default:
                {
                }
                break;
        }

        return isValid;
    }

    private static Scalar EvalUnaryScalar(Scalar pA, Operator pOp, DataType pRetType)
    {
        Scalar scalar = default;

        switch (pOp)
        {
            case Operator.Not:
                {
                    scalar.Boolean = !pA.Boolean;
                }
                break;
            case Operator.Negate:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = -pA.Sint;
                    }
                    else if (pRetType >= DataType.Uint && pRetType <= DataType.Uvec4)
                    {
                        // Intentionally wrap the unsigned int value, because GLSL does.
                        scalar.Uint = 0 - pA.Uint;
                    }
                    else
                    { // float types
                        scalar.Real = -scalar.Real;
                    }
                }
                break;
            case Operator.BitInvert:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = ~pA.Sint;
                    }
                    else
                    { // uint types
                        scalar.Uint = ~pA.Uint;
                    }
                }
                break;
            default:
                {
                }
                break;
        }

        return scalar;
    }

    private Scalar EvalScalar(Scalar pA, Scalar pB, Operator pOp, DataType pRetType, ref bool rIsValid)
    {
        Scalar scalar = default;

        switch (pOp)
        {
            case Operator.Equal:
                {
                    scalar.Boolean = pA.Boolean == pB.Boolean;
                }
                break;
            case Operator.NotEqual:
                {
                    scalar.Boolean = pA.Boolean != pB.Boolean;
                }
                break;
            case Operator.Less:
                {
                    if (pRetType == DataType.Int)
                    {
                        scalar.Boolean = pA.Sint < pB.Sint;
                    }
                    else if (pRetType == DataType.Uint)
                    {
                        scalar.Boolean = pA.Uint < pB.Uint;
                    }
                    else
                    { // float type
                        scalar.Boolean = pA.Real < pB.Real;
                    }
                }
                break;
            case Operator.LessEqual:
                {
                    if (pRetType == DataType.Int)
                    {
                        scalar.Boolean = pA.Sint <= pB.Sint;
                    }
                    else if (pRetType == DataType.Uint)
                    {
                        scalar.Boolean = pA.Uint <= pB.Uint;
                    }
                    else
                    { // float type
                        scalar.Boolean = pA.Real <= pB.Real;
                    }
                }
                break;
            case Operator.Greater:
                {
                    if (pRetType == DataType.Int)
                    {
                        scalar.Boolean = pA.Sint > pB.Sint;
                    }
                    else if (pRetType == DataType.Uint)
                    {
                        scalar.Boolean = pA.Uint > pB.Uint;
                    }
                    else
                    { // float type
                        scalar.Boolean = pA.Real > pB.Real;
                    }
                }
                break;
            case Operator.GreaterEqual:
                {
                    if (pRetType == DataType.Int)
                    {
                        scalar.Boolean = pA.Sint >= pB.Sint;
                    }
                    else if (pRetType == DataType.Uint)
                    {
                        scalar.Boolean = pA.Uint >= pB.Uint;
                    }
                    else
                    { // float type
                        scalar.Boolean = pA.Real >= pB.Real;
                    }
                }
                break;
            case Operator.And:
                {
                    scalar.Boolean = pA.Boolean && pB.Boolean;
                }
                break;
            case Operator.Or:
                {
                    scalar.Boolean = pA.Boolean || pB.Boolean;
                }
                break;
            case Operator.Add:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = pA.Sint + pB.Sint;
                    }
                    else if (pRetType >= DataType.Uint && pRetType <= DataType.Uvec4)
                    {
                        scalar.Uint = pA.Uint + pB.Uint;
                    }
                    else
                    { // float + matrix types
                        scalar.Real = pA.Real + pB.Real;
                    }
                }
                break;
            case Operator.Sub:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = pA.Sint - pB.Sint;
                    }
                    else if (pRetType >= DataType.Uint && pRetType <= DataType.Uvec4)
                    {
                        scalar.Uint = pA.Uint - pB.Uint;
                    }
                    else
                    { // float + matrix types
                        scalar.Real = pA.Real - pB.Real;
                    }
                }
                break;
            case Operator.Mul:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = pA.Sint * pB.Sint;
                    }
                    else if (pRetType >= DataType.Uint && pRetType <= DataType.Uvec4)
                    {
                        scalar.Uint = pA.Uint * pB.Uint;
                    }
                    else
                    { // float + matrix types
                        scalar.Real = pA.Real * pB.Real;
                    }
                }
                break;
            case Operator.Div:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        if (pB.Sint == 0)
                        {
                            SetError(("Division by zero error."));
                            rIsValid = false;
                            break;
                        }
                        scalar.Sint = pA.Sint / pB.Sint;
                    }
                    else if (pRetType == DataType.Uint && pRetType <= DataType.Uvec4)
                    {
                        if (pB.Uint == 0U)
                        {
                            SetError(("Division by zero error."));
                            rIsValid = false;
                            break;
                        }
                        scalar.Uint = pA.Uint / pB.Uint;
                    }
                    else
                    { // float + matrix types
                        scalar.Real = pA.Real / pB.Real;
                    }
                }
                break;
            case Operator.Mod:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        if (pB.Sint == 0)
                        {
                            SetError(("Modulo by zero error."));
                            rIsValid = false;
                            break;
                        }
                        scalar.Sint = pA.Sint % pB.Sint;
                    }
                    else
                    { // uint types
                        if (pB.Uint == 0U)
                        {
                            SetError(("Modulo by zero error."));
                            rIsValid = false;
                            break;
                        }
                        scalar.Uint = pA.Uint % pB.Uint;
                    }
                }
                break;
            case Operator.ShiftLeft:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = pA.Sint << pB.Sint;
                    }
                    else
                    { // uint types
                        scalar.Uint = pA.Uint << (int)pB.Uint;
                    }
                }
                break;
            case Operator.ShiftRight:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = pA.Sint >> pB.Sint;
                    }
                    else
                    { // uint types
                        scalar.Uint = pA.Uint >> (int)pB.Uint;
                    }
                }
                break;
            case Operator.BitAnd:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = pA.Sint & pB.Sint;
                    }
                    else
                    { // uint types
                        scalar.Uint = pA.Uint & pB.Uint;
                    }
                }
                break;
            case Operator.BitOr:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = pA.Sint | pB.Sint;
                    }
                    else
                    { // uint types
                        scalar.Uint = pA.Uint | pB.Uint;
                    }
                }
                break;
            case Operator.BitXor:
                {
                    if (pRetType >= DataType.Int && pRetType <= DataType.Ivec4)
                    {
                        scalar.Sint = pA.Sint ^ pB.Sint;
                    }
                    else
                    { // uint types
                        scalar.Uint = pA.Uint ^ pB.Uint;
                    }
                }
                break;
            default:
                {
                }
                break;
        }

        return scalar;
    }

    private static List<Scalar> EvalUnaryVector(List<Scalar> pVa, DataType pRetType, Operator pOp)
    {
        int size = (int)GetDatatypeComponentCount(pRetType);
        // Godot compares the count with the type's number, so only a few types' values are worked out.
        if (pVa.Count != (int)pRetType)
        {
            return []; // Non-evaluable values should not be parsed further.
        }
        List<Scalar> value = new(size);
        for (int i = 0; i < size; i++)
        {
            value.Add(EvalUnaryScalar(pVa[i], pOp, pRetType));
        }
        return value;
    }

    private List<Scalar> EvalVector(List<Scalar> pVa, List<Scalar> pVb, DataType pLeftType, DataType pRightType, DataType pRetType, Operator pOp, ref bool rIsValid)
    {
        if (!Evaluable(pVa, pVb, pLeftType, pRightType, out int leftSize, out int rightSize))
        {
            return []; // Non-evaluable values should not be parsed further.
        }

        int retSize = (int)GetDatatypeComponentCount(pRetType);
        List<Scalar> value = [.. new Scalar[retSize]];
        for (int i = 0; i < retSize; i++)
        {
            value[i] = EvalScalar(pVa[Math.Min(i, leftSize - 1)], pVb[Math.Min(i, rightSize - 1)], pOp, pRetType, ref rIsValid);
            if (!rIsValid)
            {
                return value;
            }
        }
        return value;
    }

    private static List<Scalar> EvalVectorTransform(List<Scalar> pVa, List<Scalar> pVb, DataType pLeftType, DataType pRightType, DataType pRetType)
    {
        if (!Evaluable(pVa, pVb, pLeftType, pRightType, out int leftSize, out _))
        {
            return []; // Non-evaluable values should not be parsed further.
        }

        int retSize = (int)GetDatatypeComponentCount(pRetType);
        float[] w = new float[retSize];
        float[] a = [.. pVa.Select(s => s.Real)];
        float[] b = [.. pVb.Select(s => s.Real)];
        if (pRetType is DataType.Vec2 or DataType.Vec3 or DataType.Vec4)
        {
            // A vector times a matrix takes each column of the matrix in turn, a matrix times a vector each row.
            bool vectorFirst = leftSize == retSize;
            for (int i = 0; i < retSize; i++)
            {
                w[i] = vectorFirst ? b[i * retSize] * a[0] : a[i] * b[0];
                for (int j = 1; j < retSize; j++)
                {
                    w[i] += vectorFirst ? b[i * retSize + j] * a[j] : a[j * retSize + i] * b[j];
                }
            }
        }

        return [.. w.Select(real => new Scalar { Real = real })];
    }

    /// <summary>How many parts two operands' types have; false where a value's parts are not all known, so it is worked
    /// out no further.</summary>
    private static bool Evaluable(List<Scalar> pVa, List<Scalar> pVb, DataType pLeftType, DataType pRightType, out int leftSize, out int rightSize)
    {
        leftSize = (int)GetDatatypeComponentCount(pLeftType);
        rightSize = (int)GetDatatypeComponentCount(pRightType);
        return pVa.Count == leftSize && pVb.Count == rightSize;
    }

    private static bool IsOperatorAssign(Operator pOp)
    {
        switch (pOp)
        {
            case Operator.Assign:

            case Operator.AssignAdd:
            case Operator.AssignSub:
            case Operator.AssignMul:
            case Operator.AssignDiv:
            case Operator.AssignMod:
            case Operator.AssignShiftLeft:
            case Operator.AssignShiftRight:
            case Operator.AssignBitAnd:
            case Operator.AssignBitOr:
            case Operator.AssignBitXor:
                return true;
            default:
                return false;
        }
    }
}

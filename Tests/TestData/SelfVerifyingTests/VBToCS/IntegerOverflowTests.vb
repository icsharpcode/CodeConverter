Imports System
Imports Xunit

Public Class IntegerOverflowTests
    Private Enum ByteEnum As Byte
        A = 1
    End Enum

    Private Shared Function One(i As Integer) As Byte
        Return 1
    End Function

    Private Shared Function Invoke(f As Func(Of Byte)) As Byte
        Return f()
    End Function

    Private Shared Sub AssertThrows(action As Action)
        Assert.Throws(GetType(OverflowException), action)
    End Sub

    <Fact>
    Public Sub IntegerArithmeticThrows()
        Dim i = Integer.MaxValue
        Dim j = Integer.MinValue
        AssertThrows(Sub() i = i + 1)
        AssertThrows(Sub() i = j - 1)
        AssertThrows(Sub() i = i * 2)
        AssertThrows(Sub() i = -j)
        AssertThrows(Sub() i += 1)
    End Sub

    <Fact>
    Public Sub SmallIntegerArithmeticThrowsAtTheOperatorThatOverflows()
        Dim a As Byte = 200
        Dim b As Byte = 100
        Dim r As Integer
        AssertThrows(Sub() r = a + b)
        AssertThrows(Sub() r = a + b - b)
        AssertThrows(Sub() r = (a * b) And b)
        AssertThrows(Sub() a += b)
    End Sub

    <Fact>
    Public Sub NarrowingConversionThrows()
        Dim i = -1
        Dim r As Object = Nothing
        AssertThrows(Sub() r = CByte(i))
        AssertThrows(Sub() r = CULng(i))
        AssertThrows(Sub() r = CType(i, ByteEnum))
    End Sub

    <Fact>
    Public Sub CaseThatDoesNotFitTheSelectedTypeThrows()
        Dim i = 5
        Dim u As ULong = 7
        Dim e = ByteEnum.A
        AssertThrows(Sub()
                         Select Case u
                             Case Is = -i
                         End Select
                     End Sub)
        AssertThrows(Sub()
                         Select Case e
                             Case i * 100
                         End Select
                     End Sub)
    End Sub

    <Fact>
    Public Sub NotAndShiftDropBitsWithoutThrowing()
        Dim b As Byte = 200
        Dim s As Short = 30000
        Const c As Byte = 200
        Assert.Equal(CByte(55), Not b)
        Assert.Equal(CByte(55), Not c)
        Assert.Equal(CByte(144), b << 1)
        Assert.Equal(CByte(144), c << 1)
        Assert.Equal(-5536S, s << 1)
        Assert.Equal(CByte(16), b << 1 And CByte(48))
        Assert.Equal(CByte(48), Not b And Not CByte(7))
        Assert.Equal(51400US, CUShort(b) << 8 Or b)
        b <<= 1
        Assert.Equal(CByte(144), b)
    End Sub

    <Fact>
    Public Sub OperandOfNotOrShiftStillThrows()
        Dim b As Byte = 200
        Dim i = Integer.MaxValue
        Dim r As Integer
        AssertThrows(Sub() r = Not (b + b))
        AssertThrows(Sub() r = One(i + 1) << 1)
        AssertThrows(Sub() b <<= i + 1)
        Dim n As Integer? = 300
        AssertThrows(Sub() r = Not CByte(n))
        AssertThrows(Sub() r = Not Invoke(Function()
                                              i += 1
                                              Return b
                                          End Function))
    End Sub
End Class

using System;
using System.Threading.Tasks;
using ICSharpCode.CodeConverter.Common;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.CSharp.StatementTests;

/// <summary>
/// For generic loop related tests. Also see ExitableMethodExecutableStatementTests for tests of Exit Do, Exit For, etc.
/// </summary>
public class LoopStatementTests : ConverterTestBase
{

    [Fact]
    public async Task UntilStatementAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(rand As Random)
        Dim charIndex As Integer
        ' allow only digits and letters
        Do
            charIndex = rand.Next(48, 123)
        Loop Until (charIndex >= 48 AndAlso charIndex <= 57) OrElse (charIndex >= 65 AndAlso charIndex <= 90) OrElse (charIndex >= 97 AndAlso charIndex <= 122)
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private void TestMethod(Random rand)
    {
        int charIndex;
        // allow only digits and letters
        do
            charIndex = rand.Next(48, 123);
        while ((charIndex < 48 || charIndex > 57) && (charIndex < 65 || charIndex > 90) && (charIndex < 97 || charIndex > 122));
    }
}");
    }

    [Fact]
    public async Task NullableComparisonInWhileConditionIssue1300Async()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Imports System

Class TestClass
    Sub TestMethod(startDate As Date?, endDate As Date?)
        Dim currentDate = startDate
        While currentDate <= endDate
            currentDate = currentDate.Value.AddMinutes(1)
        End While
        While (currentDate <= endDate)
            currentDate = currentDate.Value.AddMinutes(1)
        End While
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    public void TestMethod(DateTime? startDate, DateTime? endDate)
    {
        var currentDate = startDate;
        while (currentDate <= endDate)
            currentDate = currentDate.Value.AddMinutes(1d);
        while (currentDate <= endDate)
            currentDate = currentDate.Value.AddMinutes(1d);
    }
}");
    }

    [Fact]
    public async Task NullableLoopConditionsTreatNothingAsFalseAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(x As Integer?, y As Integer?, b As Boolean?, i As Integer)
        While x = y : End While
        While b : End While
        While Not b : End While
        Do While x <> y : Loop
        Do While b AndAlso x > y : Loop
        Do Until x < y : Loop
        Do Until x = y : Loop
        Do Until b : Loop
        Do Until b OrElse x > 2 : Loop
        Do : Loop While x >= y
        Do : Loop While b
        Do : Loop Until x > y
        Do : Loop Until Not b
        Do Until b = True : Loop
        Do Until x > y AndAlso i < 3 : Loop
    End Sub
End Class", @"
internal partial class TestClass
{
    private void TestMethod(int? x, int? y, bool? b, int i)
    {
        while (x.HasValue && y.HasValue && x.Value == y.Value)
        {
        }
        while (b == true)
        {
        }
        while (b == false)
        {
        }
        while (x.HasValue && y.HasValue && x.Value != y.Value)
        {
        }
        while ((!b.HasValue || b.Value) && x > y && b.HasValue)
        {
        }
        while (!(x < y))
        {
        }
        while (!x.HasValue || !y.HasValue || x.Value != y.Value)
        {
        }
        while (b != true)
        {
        }
        while (!b.GetValueOrDefault() && !(x > 2))
        {
        }
        do
        {
        }
        while (x >= y);
        do
        {
        }
        while (b == true);
        do
        {
        }
        while (!(x > y));
        do
        {
        }
        while (b != false);
        while (b != true)
        {
        }
        while (!(x > y) || i >= 3)
        {
        }
    }
}");
    }

    [Fact]
    public async Task OptionStrictOffNonBooleanConditionsTreatNothingAsFalseAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Option Strict Off

Class TestClass
    Private Sub TestMethod(x As Integer?, o As Object)
        If x Then Return
        While x : End While
        Do Until x : Loop
        While o : End While
        Do Until o : Loop
        Do Until o > 1 : Loop
    End Sub
End Class", @"using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

internal partial class TestClass
{
    private void TestMethod(int? x, object o)
    {
        if (Conversions.ToBoolean(x.GetValueOrDefault()))
            return;
        while (Conversions.ToBoolean(x.GetValueOrDefault()))
        {
        }
        while (!Conversions.ToBoolean(x.GetValueOrDefault()))
        {
        }
        while (Conversions.ToBoolean(o))
        {
        }
        while (!Conversions.ToBoolean(o))
        {
        }
        while (!Conversions.ToBoolean(Operators.ConditionalCompareObjectGreater(o, 1, false)))
        {
        }
    }
}", incompatibleWithAutomatedCommentTesting: true); // Option statement comments are lost
    }

    [Fact]
    public async Task NullableStructureWithWideningToBooleanConditionsTreatNothingAsFalseAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Structure S
    Public Shared Widening Operator CType(s As S) As Boolean
        Return True
    End Operator
End Structure

Class TestClass
    Private Function GetS() As S?
        Return Nothing
    End Function

    Private Sub TestMethod(s As S?)
        If s Then Return
        While (s) : End While
        Do Until s : Loop
        Do : Loop While GetS()
        If If(s, GetS()) Then Return
        Do Until If(s.HasValue, s, GetS()) : Loop
    End Sub
End Class", @"
internal partial struct S
{
    public static implicit operator bool(S s)
    {
        return true;
    }
}

internal partial class TestClass
{
    private S? GetS()
    {
        return default;
    }

    private void TestMethod(S? s)
    {
        if (s.HasValue && (bool)s.Value)
            return;
        while (s.HasValue && (bool)s.Value)
        {
        }
        while (!s.HasValue || !(bool)s.Value)
        {
        }
        do
        {
        }
        while (GetS() is { } arg1 && (bool)arg1);
        if ((s ?? GetS()) is { } arg2 && (bool)arg2)
            return;
        while (!((s.HasValue ? s : GetS()) is { } arg3) || !(bool)arg3)
        {
        }
    }
}");
    }

    /// <summary>
    /// VB doesn't lift a CType returning Boolean? (a Nothing operand throws, so .Value), but treats a Nothing result as False
    /// </summary>
    [Fact]
    public async Task StructureWithWideningToNullableBooleanConditionsCompareResultWithTrueAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Structure S
    Public Shared Widening Operator CType(s As S) As Boolean?
        Return Nothing
    End Operator
End Structure

Class TestClass
    Private Sub TestMethod(s As S?, ns As S)
        If s Then Return
        Do Until s : Loop
        While ns : End While
    End Sub
End Class", @"
internal partial struct S
{
    public static implicit operator bool?(S s)
    {
        return default;
    }
}

internal partial class TestClass
{
    private void TestMethod(S? s, S ns)
    {
        if ((bool?)s.Value == true)
            return;
        while ((bool?)s.Value != true)
        {
        }
        while ((bool?)ns == true)
        {
        }
    }
}");
    }

    [Fact]
    public async Task OptionStrictOffNullableToBooleanOutsideConditionsKeepsValueAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Option Strict Off

Structure S
    Public Shared Widening Operator CType(s As S) As Boolean
        Return True
    End Operator
End Structure

Class TestClass
    Private Function IsTrue(b As Boolean) As Boolean
        Return b
    End Function

    Private Sub TestMethod(x As Integer?, s As S?)
        Dim b As Boolean = x
        If IsTrue(x) Then Return
        If CBool(x) Then Return
        Do Until s : Loop
    End Sub
End Class", @"using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

internal partial struct S
{
    public static implicit operator bool(S s)
    {
        return true;
    }
}

internal partial class TestClass
{
    private bool IsTrue(bool b)
    {
        return b;
    }

    private void TestMethod(int? x, S? s)
    {
        bool b = Conversions.ToBoolean(x.Value);
        if (IsTrue(Conversions.ToBoolean(x.Value)))
            return;
        if (Conversions.ToBoolean(x.Value))
            return;
        while (!s.HasValue || !(bool)s.Value)
        {
        }
    }
}", incompatibleWithAutomatedCommentTesting: true); // Option statement comments are lost
    }

    [Fact]
    public async Task NotOfNullableOrderingComparisonFlipsLiftedOperatorAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Enum Size
    Small
End Enum

Class TestClass
    Private Sub TestMethod(x As Integer?, y As Integer?, d As Decimal?, s As Size?)
        While Not (x < y) : End While
        Do Until Not (x < y) : Loop
        Do While Not x >= y AndAlso Not (d > 1) : Loop
        If Not (x <= y) Then Return
        If Not (s > Size.Small) Then Return
    End Sub
End Class", @"
internal enum Size
{
    Small
}

internal partial class TestClass
{
    private void TestMethod(int? x, int? y, decimal? d, Size? s)
    {
        while (x >= y)
        {
        }
        while (!(x >= y))
        {
        }
        while (x < y && d <= 1)
        {
        }
        if (x > y)
            return;
        if (s <= Size.Small)
            return;
    }
}");
    }

    /// <summary>
    /// Flipping the operator is wrong for NaN, and for = and &lt;&gt; when both operands are Nothing
    /// </summary>
    [Fact]
    public async Task NotOfFloatingPointOrEqualityNullableComparisonIsNotFlippedAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(x As Integer?, y As Integer?, a As Double?, b As Single?)
        While Not (a < 1.0) : End While
        If Not (b >= 1) Then Return
        If Not (x = y) Then Return
        If Not (x <> y) Then Return
    End Sub
End Class", @"
internal partial class TestClass
{
    private void TestMethod(int? x, int? y, double? a, float? b)
    {
        while ((a.HasValue ? a.Value < 1.0d : null) == false)
        {
        }
        if ((b.HasValue ? b.Value >= 1 : null) == false)
            return;
        if ((x.HasValue && y.HasValue ? x.Value == y.Value : null) == false)
            return;
        if ((x.HasValue && y.HasValue ? x.Value != y.Value : null) == false)
            return;
    }
}");
    }

    [Fact]
    public async Task NonNullableUntilConditionsAreInvertedAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(i As Integer, b As Boolean)
        Do Until i < 1 : Loop
        Do Until Not b : Loop
        Do : Loop Until i = 1 OrElse b
    End Sub
End Class", @"
internal partial class TestClass
{
    private void TestMethod(int i, bool b)
    {
        while (i >= 1)
        {
        }
        while (b)
        {
        }
        do
        {
        }
        while (i != 1 && !b);
    }
}");
    }

    [Fact]
    public async Task TwoForEachStatementsWithImplicitVariableCreationAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Friend Class Program
    Public Shared Sub Main(ByVal args As String())
        For idx = 0 To 10
        Next

        For idx = 0 To 10
        Next
    End Sub
End Class", @"
internal partial class Program
{
    public static void Main(string[] args)
    {
        for (int idx = 0; idx <= 10; idx++)
        {
        }

        for (int idx = 0; idx <= 10; idx++)
        {
        }
    }
}");
    }

    [Fact]
    public async Task Int16ForLoopAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"    Sub DummyMethod()
        Dim someArray = New Integer() { 1, 2, 3}
        For index As Int16 = 0 To someArray.Length - 1
            Console.WriteLine(index)
        Next
    End Sub", @"public void DummyMethod()
{
    int[] someArray = new int[] { 1, 2, 3 };
    for (short index = 0, loopTo = (short)(someArray.Length - 1); index <= loopTo; index++)
        Console.WriteLine(index);
}");
    }

    [Fact]
    public async Task ExternallyDeclaredLoopVariableAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Sub Main()
    Dim foo As Single = 3.5
    Dim index As Integer
    For index = Int(foo) To Int(foo * 3)
        Console.WriteLine(index)
    Next
End Sub", @"public void Main()
{
    float foo = 3.5f;
    int index;
    index = Convert.ToInt32(Conversion.Int(foo));
    var loopTo = Convert.ToInt32(Conversion.Int(foo * 3f));
    for (; index <= loopTo; index++)
        Console.WriteLine(index);
}");
    }

    [Fact]
    public async Task ForEndIsOnlyExtractedWhereTheLoopCouldChangeItAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Sub M(n As Integer, arr As Integer(), list As List(Of Integer))
    For i = 0 To arr.Length - 1
        Console.WriteLine(arr(i))
    Next
    For i = 0 To arr.Length - 1
        ReDim Preserve arr(i) ' Must not change when the loop ends
    Next
    For i = 0 To list.Count - 1
        list.Add(i) ' Must not change when the loop ends
    Next
    For i = 1 To n
        n -= 1 ' Must not change when the loop ends
    Next
End Sub

Sub HandlerChangesEnd(n As Integer)
    On Error GoTo Failed
    For i = 1 To n
        Console.WriteLine(i)
    Next
    Exit Sub
Failed:
    n = 1 ' Must not change when the loop ends
    Resume Next
End Sub", @"
internal partial class SurroundingClass
{
    public void M(int n, int[] arr, List<int> list)
    {
        for (int i = 0; i < arr.Length; i++)
            Console.WriteLine(arr[i]);
        for (int i = 0, loopTo = arr.Length - 1; i <= loopTo; i++)
            Array.Resize(ref arr, i + 1); // Must not change when the loop ends
        for (int i = 0, loopTo1 = list.Count - 1; i <= loopTo1; i++)
            list.Add(i); // Must not change when the loop ends
        for (int i = 1, loopTo2 = n; i <= loopTo2; i++)
            n -= 1; // Must not change when the loop ends
    }

    public void HandlerChangesEnd(int n)
    {

        void Failed() { n = 1; } // Must not change when the loop ends
        for (int i = 1, loopTo = n; i <= loopTo; i++)
        {
            try
            {
                Console.WriteLine(i);
            }
            catch
            {
                Failed();
            }
        }
        return;
    }
}", incompatibleWithAutomatedCommentTesting: true); // The handler moves above the loop
    }

    [Fact]
    public async Task ForEndIsExtractedWhereAnObjectOrConstructorCouldChangeItAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class Box
    Public V As Integer
    Sub New(ByRef x As Integer)
        x = 1
    End Sub
    Shared Widening Operator CType(b As Box) As Integer
        Return b.V
    End Operator

    Sub M(n As Integer, b As Box)
        For i = 1 To n
            Dim c As New Box(n) ' Must not change when the loop ends
        Next
        For i As Integer = 1 To b
            b.V = 1 ' Must not change when the loop ends
        Next
        For i As Object = 1 To n ' Must be typed, as Object has no C# operators
        Next
    End Sub
End Class", @"
internal partial class Box
{
    public int V;
    public Box(ref int x)
    {
        x = 1;
    }
    public static implicit operator int(Box b)
    {
        return b.V;
    }

    public void M(int n, Box b)
    {
        for (int i = 1, loopTo = n; i <= loopTo; i++)
        {
            var c = new Box(ref n); // Must not change when the loop ends
        }
        for (int i = 1, loopTo1 = b; i <= loopTo1; i++)
            b.V = 1; // Must not change when the loop ends
        for (int i = 1, loopTo2 = n; i <= loopTo2; i++) // Must be typed, as Object has no C# operators
        {
        }
    }
}");
    }

    [Fact]
    public async Task ForNonNegativeStepAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Friend Class Issue453
    Sub PrintLoop(startIndex As Integer, endIndex As Integer)
      For i As Integer = startIndex To endIndex Step -0
        Debug.WriteLine(i)
  Next
End Sub
End Class", @"using System.Diagnostics;

internal partial class Issue453
{
    public void PrintLoop(int startIndex, int endIndex)
    {
        for (int i = startIndex; i <= endIndex; i += -0)
            Debug.WriteLine(i);
    }
}");
    }

    [Fact]
    public async Task ForNegativeStepAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Friend Class Issue453
    Sub PrintLoop(startIndex As Integer, endIndex As Integer)
      For i As Integer = startIndex To endIndex Step -5
        Debug.WriteLine(i)
  Next
End Sub
End Class", @"using System.Diagnostics;

internal partial class Issue453
{
    public void PrintLoop(int startIndex, int endIndex)
    {
        for (int i = startIndex; i >= endIndex; i -= 5)
            Debug.WriteLine(i);
    }
}");
    }

    [Fact]
    public async Task ForVariableStepAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Friend Class Issue453
    Sub PrintLoop(startIndex As Integer, endIndex As Integer, [step] As Integer)
      For i As Integer = startIndex To endIndex Step [step]
        Debug.WriteLine(i)
  Next
End Sub
End Class", @"using System.Diagnostics;

internal partial class Issue453
{
    public void PrintLoop(int startIndex, int endIndex, int step)
    {
        for (int i = startIndex; step >= 0 ? i <= endIndex : i >= endIndex; i += step)
            Debug.WriteLine(i);
    }
}");
    }

    [Fact]
    public async Task ForEnumAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Friend Enum MyEnum
    Zero
    One
End Enum

Friend Class ForEnumAsync
    Sub PrintLoop(startIndex As MyEnum, endIndex As MyEnum, [step] As MyEnum)
      For i = startIndex To endIndex Step [step]
        Debug.WriteLine(i)
      Next
      For i2 As MyEnum = startIndex To endIndex Step [step]
        Debug.WriteLine(i2)
      Next
      For i3 As MyEnum = startIndex To endIndex Step 3
        Debug.WriteLine(i3)
      Next
      For i4 As MyEnum = startIndex To 4
        Debug.WriteLine(i4)
      Next
    End Sub
End Class", @"using System.Diagnostics;

internal enum MyEnum
{
    Zero,
    One
}

internal partial class ForEnumAsync
{
    public void PrintLoop(MyEnum startIndex, MyEnum endIndex, MyEnum step)
    {
        for (MyEnum i = startIndex; (int)step >= 0 ? i <= endIndex : i >= endIndex; i += (int)step)
            Debug.WriteLine(i);
        for (MyEnum i2 = startIndex; (int)step >= 0 ? i2 <= endIndex : i2 >= endIndex; i2 += (int)step)
            Debug.WriteLine(i2);
        for (MyEnum i3 = startIndex; i3 <= endIndex; i3 += 3)
            Debug.WriteLine(i3);
        for (MyEnum i4 = startIndex; i4 <= (MyEnum)4; i4++)
            Debug.WriteLine(i4);
    }
}");
    }

    [Fact]
    public async Task ForeachWithObjectCollectionAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Friend Class Program
    Public Shared Sub Main(ByVal args As String())
        Dim zs As Object = { 1, 2, 3 }
        For Each z in zs
            Console.WriteLine(z)
        Next
    End Sub
End Class", @"using System;
using System.Collections;

internal partial class Program
{
    public static void Main(string[] args)
    {
        object zs = new[] { 1, 2, 3 };
        foreach (var z in (IEnumerable)zs)
            Console.WriteLine(z);
    }
}");
    }


    [Fact]
    public async Task ForWithSingleStatementAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(end As Integer)
        Dim b, s As Integer()
        For i = 0 To [end]
            b(i) = s(i)
        Next
    End Sub
End Class", @"
internal partial class TestClass
{
    private void TestMethod(int end)
    {
        int[] b = default, s = default;
        for (int i = 0; i <= end; i++)
            b[i] = s[i];
    }
}
1 source compilation errors:
BC30183: Keyword is not valid as an identifier.");
    }

    [Fact]
    public async Task ForNextMutatingFieldAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Public Class Class1
    Private Index As Integer

    Sub Foo()
        For Me.Index = 0 To 10

        Next
    End Sub
End Class", @"
public partial class Class1
{
    private int Index;

    public void Foo()
    {
        for (Index = 0; Index <= 10; Index++)
        {

        }
    }
}");
    }

    [Fact]
    public async Task ForRequiringExtraVariableAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        Dim stringValue AS string = ""42""
        For i As Integer = 1 To 10 - stringValue.Length
           stringValue = stringValue & "" "" + Cstr(i)
           Console.WriteLine(stringValue)
        Next
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private void TestMethod()
    {
        string stringValue = ""42"";
        for (int i = 1, loopTo = 10 - stringValue.Length; i <= loopTo; i++)
        {
            stringValue = stringValue + "" "" + i.ToString();
            Console.WriteLine(stringValue);
        }
    }
}");
    }

    [Fact]
    public async Task ForWithBlockAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod([end] As Integer)
        Dim b, s As Integer()
        For i = 0 To [end] - 1
            b(i) = s(i)
        Next
    End Sub
End Class", @"
internal partial class TestClass
{
    private void TestMethod(int end)
    {
        int[] b = default, s = default;
        for (int i = 0; i <= end - 1; i++)
            b[i] = s[i];
    }
}");
    }

    [Fact]
    public async Task NullInitValueForHoistedVariableIssue913Async()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Public Class VisualBasicClass
Private Shared Sub ProblemsWithPullingVariablesOut()
      ' example 1
      For Each a In New List(Of String)
          Dim b As Long
          If a = """" Then
              b = 1
          End If
          DoSomeImportantStuff(b)
      Next

      ' example 2
      Dim c As String
      Do While True
          Dim d As Long
          If c = """" Then
              d = 1
          End If

         DoSomeImportantStuff(d)
         Exit Do
     Loop
 End Sub

Private Shared Sub ProblemsWithPullingVariablesOut_AlwaysWriteBeforeRead()
      ' example 1
      For Each a In New List(Of String)
          Dim b As Long
          If a = """" Then
              b = 1
          End If
          DoSomeImportantStuff()
      Next

      ' example 2
      Dim c As String
      Do While True
          Dim d As Long
          If c = """" Then
              d = 1
          End If

         DoSomeImportantStuff()
         Exit Do
     Loop
 End Sub
 Private Shared Sub DoSomeImportantStuff()
     Debug.Print(""very important"")
 End Sub
 Private Shared Sub DoSomeImportantStuff(b as Long)
     Debug.Print(""very important"")
 End Sub
End Class", @"using System.Collections.Generic;
using System.Diagnostics;

public partial class VisualBasicClass
{
    private static void ProblemsWithPullingVariablesOut()
    {
        // example 1
        var b = default(long);
        foreach (var a in new List<string>())
        {
            if (string.IsNullOrEmpty(a))
            {
                b = 1L;
            }
            DoSomeImportantStuff(b);
        }

        // example 2
        var c = default(string);
        var d = default(long);
        while (true)
        {
            if (string.IsNullOrEmpty(c))
            {
                d = 1L;
            }

            DoSomeImportantStuff(d);
            break;
        }
    }

    private static void ProblemsWithPullingVariablesOut_AlwaysWriteBeforeRead()
    {
        // example 1
        foreach (var a in new List<string>())
        {
            long b;
            if (string.IsNullOrEmpty(a))
            {
                b = 1L;
            }
            DoSomeImportantStuff();
        }

        // example 2
        var c = default(string);
        while (true)
        {
            long d;
            if (string.IsNullOrEmpty(c))
            {
                d = 1L;
            }

            DoSomeImportantStuff();
            break;
        }
    }
    private static void DoSomeImportantStuff()
    {
        Debug.Print(""very important"");
    }
    private static void DoSomeImportantStuff(long b)
    {
        Debug.Print(""very important"");
    }
}");
    }

    [Fact]
    public async Task LabeledAndForStatementAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class GotoTest1
    Private Shared Sub Main()
        Dim x As Integer = 200, y As Integer = 4
        Dim count As Integer = 0
        Dim array As String(,) = New String(x - 1, y - 1) {}

        For i As Integer = 0 To x - 1

            For j As Integer = 0 To y - 1
                array(i, j) = (System.Threading.Interlocked.Increment(count)).ToString()
            Next
        Next

        Console.Write(""Enter the number to search for: "")
        Dim myNumber As String = Console.ReadLine()

        For i As Integer = 0 To x - 1

            For j As Integer = 0 To y - 1

                If array(i, j).Equals(myNumber) Then
                    GoTo Found
                End If
            Next
        Next

        Console.WriteLine(""The number {0} was not found."", myNumber)
        GoTo Finish
Found:
        Console.WriteLine(""The number {0} is found."", myNumber)
Finish:
        Console.WriteLine(""End of search."")
        Console.WriteLine(""Press any key to exit."")
        Console.ReadKey()
    End Sub
End Class", @"using System;

internal partial class GotoTest1
{
    private static void Main()
    {
        int x = 200;
        int y = 4;
        int count = 0;
        string[,] array = new string[x, y];

        for (int i = 0; i <= x - 1; i++)
        {

            for (int j = 0; j <= y - 1; j++)
                array[i, j] = System.Threading.Interlocked.Increment(ref count).ToString();
        }

        Console.Write(""Enter the number to search for: "");
        string myNumber = Console.ReadLine();

        for (int i = 0; i <= x - 1; i++)
        {

            for (int j = 0; j <= y - 1; j++)
            {

                if (array[i, j].Equals(myNumber))
                {
                    goto Found;
                }
            }
        }

        Console.WriteLine(""The number {0} was not found."", myNumber);
        goto Finish;
    Found:
        ;

        Console.WriteLine(""The number {0} is found."", myNumber);
    Finish:
        ;

        Console.WriteLine(""End of search."");
        Console.WriteLine(""Press any key to exit."");
        Console.ReadKey();
    }
}");
    }

    [Fact]
    public async Task LocalIsDeclaredBeforeLabelJumpedBackToIssue910Async()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Again:
Dim number As Integer
number += 1
If number = 1 Then GoTo Again", @"{
    var number = default(int);
Again:
    ;
    number += 1;
    if (number == 1)
        goto Again;
}");
    }

    [Fact]
    public async Task LocalIsDeclaredBeforeGoToThatSkipsTheLabelJumpedBackToAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Dim tries = 0
If tries = 0 Then GoTo Check ' Skips Retry, so number must be declared before this
Retry:
tries += 1
Check:
Dim number As Integer
number += 1
If number < 3 Then GoTo Retry", @"{
    int tries = 0;
    var number = default(int);
    if (tries == 0)
        goto Check; // Skips Retry, so number must be declared before this
    Retry:
    ;

    tries += 1;
Check:
    ;
    number += 1;
    if (number < 3)
        goto Retry;
}");
    }

    [Fact]
    public async Task LoopWithVariableDeclarationInitializedWithDefault_ShouldNotBePulledOutOfTheLoopAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        For i = 1 To 2
            Dim a As Boolean? = Nothing
            Console.WriteLine(a)
        Next
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private void TestMethod()
    {
        for (int i = 1; i <= 2; i++)
        {
            bool? a = default;
            Console.WriteLine(a);
        }
    }
}");
    }

    [Fact]
    public async Task LoopWithMultipleVariableDeclarationsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        For i = 1 To 2
            Dim a, b as Integer, c, d as Integer, e, f as Long, g = Sub() System.Console.WriteLine(1)
            a = 1
            b += 1
            
            c += 1
            d = 1

            e += 1
            f = 1

            g()
        Next
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private void TestMethod()
    {
        var b = default(int);
        var c = default(int);
        var e = default(long);
        for (int i = 1; i <= 2; i++)
        {
            int a;
            int d;
            long f;
            void g() => Console.WriteLine(1);
            a = 1;
            b += 1;

            c += 1;
            d = 1;

            e += 1L;
            f = 1L;

            g();
        }
    }
}");
    }

    [Fact]
    public async Task LoopWithVariableDeclarationInitializedWithAsNewClause_ShouldNotBePulledOutOfTheLoopAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        For i = 1 To 2
            Dim a As New Integer()
            Console.WriteLine(a)
        Next
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private void TestMethod()
    {
        for (int i = 1; i <= 2; i++)
        {
            int a = new int();
            Console.WriteLine(a);
        }
    }
}");
    }
    
    [Fact]
    public async Task ForWithVariableDeclarationIssue897Async()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        For i = 1 To 2
            Dim b As Boolean
            Console.WriteLine(b)
            b = True
        Next
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private void TestMethod()
    {
        var b = default(bool);
        for (int i = 1; i <= 2; i++)
        {
            Console.WriteLine(b);
            b = true;
        }
    }
}");
    }

    [Fact]
    public async Task NestedLoopsWithVariableDeclarationIssue897Async()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        Dim i=1
        Do
            Dim b As Integer
            b  +=1
            Console.WriteLine(""b={0}"", b)
            For j = 1 To 3
                Dim c As Integer
                c  +=1
                Console.WriteLine(""c={0}"", c)
            Next
            For j = 1 To 3
                Dim c As Integer
                c +=1
                Console.WriteLine(""c1={0}"", c)
            Next
            Dim k=1
            Do while k <= 3
                Dim c As Integer
                c +=1
                Console.WriteLine(""c2={0}"", c)
                k+=1
            Loop
        i += 1
        Loop Until i > 3
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private void TestMethod()
    {
        int i = 1;
        var b = default(int);
        var c = default(int);
        var c1 = default(int);
        var c2 = default(int);
        do
        {
            b += 1;
            Console.WriteLine(""b={0}"", b);
            for (int j = 1; j <= 3; j++)
            {
                c += 1;
                Console.WriteLine(""c={0}"", c);
            }
            for (int j = 1; j <= 3; j++)
            {
                c1 += 1;
                Console.WriteLine(""c1={0}"", c1);
            }
            int k = 1;
            while (k <= 3)
            {
                c2 += 1;
                Console.WriteLine(""c2={0}"", c2);
                k += 1;
            }
            i += 1;
        }
        while (i <= 3);
    }
}");
    }

    [Fact]
    public async Task ForWithVariableDeclarationIssue1000Async()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        For i = 1 To 2
            Dim b As Boolean
            Console.WriteLine(b)
            b = True
        Next
        For i = 1 To 2
            Dim b As Boolean
            Console.WriteLine(b)
            b = True
        Next
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private void TestMethod()
    {
        var b = default(bool);
        for (int i = 1; i <= 2; i++)
        {
            Console.WriteLine(b);
            b = true;
        }
        var b1 = default(bool);
        for (int i = 1; i <= 2; i++)
        {
            Console.WriteLine(b1);
            b1 = true;
        }
    }
}");
    }

    [Fact]
    public async Task ForWithVariableDeclarationIssue998Async()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(someCondition As Boolean)
        For j = 1 To 2
            If someCondition Then
                Dim b As Boolean
                Console.WriteLine(b)
                b = True
            End If
        Next
    End Sub
End Class", @"using System;

internal partial class TestClass
{
    private void TestMethod(bool someCondition)
    {
        var b = default(bool);
        for (int j = 1; j <= 2; j++)
        {
            if (someCondition)
            {
                Console.WriteLine(b);
                b = true;
            }
        }
    }
}");
    }

    [Fact]
    public async Task SiblingBlocksInLoopKeepTheirOwnLocalsIssue916Async()
    {
        await TestConversionVisualBasicToCSharpAsync(@"For i = 1 To 2
    If i = 1 Then
        Dim Length As Integer
        Length += 1
    Else
        Dim Length As Integer
        ' Only the local is renamed
        Length += ""a"".Length
    End If
Next", @"{
    var Length = default(int);
    var Length1 = default(int);
    for (int i = 1; i <= 2; i++)
    {
        if (i == 1)
        {
            Length += 1;
        }
        else
        {
            // Only the local is renamed
            Length1 += ""a"".Length;
        }
    }
}");
    }

    [Fact]
    public async Task LocalDeclaredBeforeLoopAvoidsNamesOfOtherLocalsAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Dim a1 = 1
For i = 1 To 2
    Dim a As Integer
    a += 1
    Console.WriteLine(NameOf(a)) ' Still writes a
    Console.WriteLine((a, i).a) ' The element is still named a
Next
If a1 = 1 Then
    Dim a = 5
End If
For Each type In {1}
Next
For i = 1 To 2
    Dim type As Integer
    type += 1
Next", @"{
    int a1 = 1;
    var a2 = default(int);
    for (int i = 1; i <= 2; i++)
    {
        a2 += 1;
        Console.WriteLine(""a""); // Still writes a
        Console.WriteLine((a: a2, i).a); // The element is still named a
    }

    if (a1 == 1)
    {
        int a = 5;
    }

    foreach (var type in new[] { 1 })
    {
    }

    var type1 = default(int);
    for (int i = 1; i <= 2; i++)
        type1 += 1;
}");
    }

    [Fact]
    public async Task WhileWithLoneLocalDeclarationKeepsBracesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(a As Boolean)
        While a
            Dim z = F()
        End While
    End Sub

    Private Function F() As Integer
        Return 1
    End Function
End Class", @"
internal partial class TestClass
{
    private void TestMethod(bool a)
    {
        while (a)
        {
            int z = F();
        }
    }

    private int F()
    {
        return 1;
    }
}");
    }

    [Fact]
    public async Task DoWhileWithLoneLocalDeclarationKeepsBracesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(a As Boolean)
        Do While a
            Dim z = F()
        Loop
    End Sub

    Private Function F() As Integer
        Return 1
    End Function
End Class", @"
internal partial class TestClass
{
    private void TestMethod(bool a)
    {
        while (a)
        {
            int z = F();
        }
    }

    private int F()
    {
        return 1;
    }
}");
    }

    [Fact]
    public async Task DoUntilWithLoneLocalDeclarationKeepsBracesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(a As Boolean)
        Do Until a
            Dim z = F()
        Loop
    End Sub

    Private Function F() As Integer
        Return 1
    End Function
End Class", @"
internal partial class TestClass
{
    private void TestMethod(bool a)
    {
        while (!a)
        {
            int z = F();
        }
    }

    private int F()
    {
        return 1;
    }
}");
    }

    [Fact]
    public async Task DoLoopWhileWithLoneLocalDeclarationKeepsBracesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(a As Boolean)
        Do
            Dim z = F()
        Loop While a
    End Sub

    Private Function F() As Integer
        Return 1
    End Function
End Class", @"
internal partial class TestClass
{
    private void TestMethod(bool a)
    {
        do
        {
            int z = F();
        }
        while (a);
    }

    private int F()
    {
        return 1;
    }
}");
    }

    [Fact]
    public async Task ForWithLoneLocalDeclarationKeepsBracesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod()
        For i = 1 To 2
            Dim z = F()
        Next
    End Sub

    Private Function F() As Integer
        Return 1
    End Function
End Class", @"
internal partial class TestClass
{
    private void TestMethod()
    {
        for (int i = 1; i <= 2; i++)
        {
            int z = F();
        }
    }

    private int F()
    {
        return 1;
    }
}");
    }

    [Fact]
    public async Task ForEachWithLoneLocalDeclarationKeepsBracesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(xs As Integer())
        For Each x In xs
            Dim z = F()
        Next
    End Sub

    Private Function F() As Integer
        Return 1
    End Function
End Class", @"
internal partial class TestClass
{
    private void TestMethod(int[] xs)
    {
        foreach (var x in xs)
        {
            int z = F();
        }
    }

    private int F()
    {
        return 1;
    }
}");
    }

    [Fact]
    public async Task WhileWithLoneLabelKeepsBracesAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class TestClass
    Private Sub TestMethod(a As Boolean)
        While a
lbl:
        End While
    End Sub

    Private Function F() As Integer
        Return 1
    End Function
End Class", @"
internal partial class TestClass
{
    private void TestMethod(bool a)
    {
        while (a)
        {
        lbl:
            ;

        }
    }

    private int F()
    {
        return 1;
    }
}");
    }
    [Fact]
    public async Task ForEvaluatesFromToAndStepOnceInOrderAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Enum Col
    A
    E = 4
End Enum
Class C
    Private stepField As Integer = 1
    Function L(v As Integer) As Integer
        Return v
    End Function
    Sub M()
        For e As Col = Col.A To Col.E Step L(2)
        Next
        Dim i As Integer
        For i = L(3) To 9 Step stepField
        Next
        For i = 1 To 9 Step i
        Next
    End Sub
End Class", @"
internal enum Col
{
    A,
    E = 4
}

internal partial class C
{
    private int stepField = 1;
    public int L(int v)
    {
        return v;
    }
    public void M()
    {
        var loopStep = L(2);
        for (Col e = Col.A; loopStep >= 0 ? e <= Col.E : e >= Col.E; e += loopStep)
        {
        }
        int i;
        i = L(3);
        var loopStep1 = stepField;
        for (; loopStep1 >= 0 ? i <= 9 : i >= 9; i += loopStep1)
        {
        }
        var loopStep2 = i;
        for (i = 1; loopStep2 >= 0 ? i <= 9 : i >= 9; i += loopStep2)
        {
        }
    }
}");
    }
    [Fact]
    public async Task ForStepLocalIsOnlyExtractedWhereTheLoopMayChangeItAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class C
    Sub M(n As Integer)
        Dim s = 2
        For i = 1 To 9 Step s
        Next
        For i = 1 To 9 Step s
            s += 1
        Next
        For i = 1 To 9 Step n
            Bump(n)
        Next
    End Sub
    Sub Bump(ByRef x As Integer)
    End Sub
End Class", @"
internal partial class C
{
    public void M(int n)
    {
        int s = 2;
        for (int i = 1; s >= 0 ? i <= 9 : i >= 9; i += s)
        {
        }
        for (int i = 1, loopStep = s; loopStep >= 0 ? i <= 9 : i >= 9; i += loopStep)
            s += 1;
        for (int i = 1, loopStep1 = n; loopStep1 >= 0 ? i <= 9 : i >= 9; i += loopStep1)
            Bump(ref n);
    }
    public void Bump(ref int x)
    {
    }
}");
    }
    [Fact]
    public async Task ForFromIsOnlyExtractedWhereToOrStepCouldChangeOrReadItAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class C
    Function F() As Integer
        Return 1
    End Function
    Sub M(start As Integer, lst As System.Collections.Generic.List(Of Integer), ByRef s As Integer, conv As String)
        Dim i As Integer
        For i = start To lst.Count - 1
        Next
        For i = F() To F()
        Next
        For i = F() To i + 2
        Next
        For j = 1 To 9 Step s
        Next
        For j As Integer = 1 To 9 Step conv
        Next
    End Sub
End Class", @"using System.Collections.Generic;
using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

internal partial class C
{
    public int F()
    {
        return 1;
    }
    public void M(int start, List<int> lst, ref int s, string conv)
    {
        int i;
        var loopTo = lst.Count - 1;
        for (i = start; i <= loopTo; i++)
        {
        }
        i = F();
        var loopTo1 = F();
        for (; i <= loopTo1; i++)
        {
        }
        var loopFrom = F();
        var loopTo2 = i + 2;
        for (i = loopFrom; i <= loopTo2; i++)
        {
        }
        for (int j = 1, loopStep = s; loopStep >= 0 ? j <= 9 : j >= 9; j += loopStep)
        {
        }
        for (int j = 1, loopStep1 = Conversions.ToInteger(conv); loopStep1 >= 0 ? j <= 9 : j >= 9; j += loopStep1)
        {
        }
    }
}");
    }
    [Fact]
    public async Task ForFromIsKeptApartWhereToMayThrowAndTheControlVariableIsReadAfterAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class C
    Function F() As Integer
        Return 1
    End Function
    Function M(f2 As String) As Integer
        Dim i As Integer
        Try
            For i = F() To F()
            Next
        Catch
        End Try
        For i = f2 To i + F()
        Next
        Return i
    End Function
End Class", @"using Microsoft.VisualBasic.CompilerServices; // Install-Package Microsoft.VisualBasic

internal partial class C
{
    public int F()
    {
        return 1;
    }
    public int M(string f2)
    {
        var i = default(int);
        try
        {
            var loopFrom = F();
            var loopTo = F();
            for (i = loopFrom; i <= loopTo; i++)
            {
            }
        }
        catch
        {
        }
        var loopFrom1 = Conversions.ToInteger(f2);
        var loopTo1 = i + F();
        for (i = loopFrom1; i <= loopTo1; i++)
        {
        }
        return i;
    }
}");
    }
    [Fact]
    public async Task ForStepCastIsLeftInPlaceOnlyWhereItCantThrowAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class C
    Private arr As Integer() = {0, 0}
    Sub M(b As Byte, l As Long, n As Integer?)
        For i As Integer = 1 To 9 Step b
        Next
        For i As Integer = 1 To 9 Step CInt(l)
        Next
        For i As Integer = 1 To 9 Step n
        Next
        For arr(1) = 1 To 5 Step CInt(l)
        Next
    End Sub
End Class", @"
internal partial class C
{
    private int[] arr = new[] { 0, 0 };
    public void M(byte b, long l, int? n)
    {
        for (int i = 1; b >= 0 ? i <= 9 : i >= 9; i += b)
        {
        }
        for (int i = 1, loopStep = (int)l; loopStep >= 0 ? i <= 9 : i >= 9; i += loopStep)
        {
        }
        for (int i = 1, loopStep1 = (int)n; loopStep1 >= 0 ? i <= 9 : i >= 9; i += loopStep1)
        {
        }
        var loopStep2 = (int)l;
        for (arr[1] = 1; loopStep2 >= 0 ? arr[1] <= 5 : arr[1] >= 5; arr[1] += loopStep2)
        {
        }
    }
}");
    }
    [Fact]
    public async Task ForFromIsAssignedFirstWhereNoHandlerCanSeeTheControlVariableAsync()
    {
        await TestConversionVisualBasicToCSharpAsync(@"Class C
    Function M(a As Integer()) As Long
        Dim i As Long
        For i = LBound(a) To UBound(a)
        Next
        For i = LBound(a) To UBound(a)
        Next
        Return i
    End Function
End Class", @"using Microsoft.VisualBasic; // Install-Package Microsoft.VisualBasic

internal partial class C
{
    public long M(int[] a)
    {
        long i;
        i = Information.LBound(a);
        var loopTo = (long)Information.UBound(a);
        for (; i <= loopTo; i++)
        {
        }
        i = Information.LBound(a);
        var loopTo1 = (long)Information.UBound(a);
        for (; i <= loopTo1; i++)
        {
        }
        return i;
    }
}");
    }
}

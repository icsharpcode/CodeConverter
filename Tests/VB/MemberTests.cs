using System.Threading.Tasks;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using ICSharpCode.CodeConverter.VB;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.VB;

public class MemberTests : ConverterTestBase
{
    [Fact]
    public async Task TestPropertyWithModifierAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    public string Text { get; private set; }
}", @"Friend Class TestClass
    Private _Text As String
    Public Property Text As String
        Get
            Return _Text
        End Get
        Private Set(value As String)
            _Text = value
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task TestTriviaBeforePropertyWithModifierStaysWithPropertyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass {
    public int First { get; private set; }
#if !UNDEFINED_SYMBOL
    void TestMethod() { Console.WriteLine(); }
#endif
    // comment for second
    public int Second { get; private set; }

    /// <summary>Doc</summary>
    [Obsolete]
    public static int Third { get; private set; }
    #region Fourth
    public int Fourth { get; protected set; }
    #endregion
    // comment for plain
    public int Plain { get; set; }
}", @"Imports System

Friend Class TestClass
    Private Shared _Third As Integer
    Private _First As Integer, _Second As Integer, _Fourth As Integer
    Public Property First As Integer
        Get
            Return _First
        End Get
        Private Set(value As Integer)
            _First = value
        End Set
    End Property
#If Not UNDEFINED_SYMBOL
    Private Sub TestMethod()
        Console.WriteLine()
    End Sub
#End If
    ' comment for second
    Public Property Second As Integer
        Get
            Return _Second
        End Get
        Private Set(value As Integer)
            _Second = value
        End Set
    End Property

    ''' <summary>Doc</summary>
    <Obsolete>
    Public Shared Property Third As Integer
        Get
            Return _Third
        End Get
        Private Set(value As Integer)
            _Third = value
        End Set
    End Property
#Region ""Fourth""
    Public Property Fourth As Integer
        Get
            Return _Fourth
        End Get
        Protected Set(value As Integer)
            _Fourth = value
        End Set
    End Property
#End Region
    ' comment for plain
    Public Property Plain As Integer
End Class", hasLineCommentConversionIssue: true); // Comments after #endif and #endregion are lost
    }

    [Fact]
    public async Task TestTriviaBeforePropertyWithModifierInStructStaysWithPropertyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

struct TestStruct {
#if !UNDEFINED_SYMBOL
    void TestMethod() { Console.WriteLine(); }
#endif
    public int Value { get; private set; }
}", @"Imports System

Friend Structure TestStruct
    Private _Value As Integer
#If Not UNDEFINED_SYMBOL
    Private Sub TestMethod()
        Console.WriteLine()
    End Sub
#End If
    Public Property Value As Integer
        Get
            Return _Value
        End Get
        Private Set(value As Integer)
            _Value = value
        End Set
    End Property
End Structure", hasLineCommentConversionIssue: true); // Comments after #endif are lost
    }

    [Fact]
    public async Task TestTriviaBeforePropertyWithModifierInModuleStaysWithPropertyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

static class TestModule {
    static void TestMethod() { Console.WriteLine(); }
    // module comment
    public static int Value { get; private set; }
}", @"Imports System

Friend Module TestModule
    Private _Value As Integer
    Private Sub TestMethod()
        Console.WriteLine()
    End Sub
    ' module comment
    Public Property Value As Integer
        Get
            Return _Value
        End Get
        Private Set(value As Integer)
            _Value = value
        End Set
    End Property
End Module");
    }

    [Fact]
    public async Task TestInferredPropertyInnerClassAsync(){
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    class InnerClass {
        public string Text { get; private set; }
    }
}",
            @"Friend Class TestClass
    Private Class InnerClass
        Private _Text As String
        Public Property Text As String
            Get
                Return _Text
            End Get
            Private Set(value As String)
                _Text = value
            End Set
        End Property
    End Class
End Class");
    }

    [Fact]
    public async Task TestProperty_StaticInferredAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    public static string Text { get; private set; };
    public int Count { get; private set; };
}",
            @"Friend Class TestClass
    Private Shared _Text As String
    Private _Count As Integer
    Public Shared Property Text As String
        Get
            Return _Text
        End Get
        Private Set(value As String)
            _Text = value
        End Set
    End Property
    Public Property Count As Integer
        Get
            Return _Count
        End Get
        Private Set(value As Integer)
            _Count = value
        End Set
    End Property
End Class

1 source compilation errors:
CS1597: Semicolon after method or accessor block is not valid");
    }

    [Fact]
    public async Task TestProperty_StaticInferredInModuleAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"static class TestClass {
    public static string Text { get; private set; }
}",
            @"Friend Module TestClass
    Private _Text As String
    Public Property Text As String
        Get
            Return _Text
        End Get
        Private Set(value As String)
            _Text = value
        End Set
    End Property
End Module");
    }

    [Fact]
    public async Task TestFieldAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    const int answer = 42;
    int value = 10;
    readonly int v = 15;
}", @"Friend Class TestClass
    Const answer As Integer = 42
    Private value As Integer = 10
    Private ReadOnly v As Integer = 15
End Class");
    }
    [Fact]
    public async Task DoNotSimplifyArrayTypeInFieldDeclarationsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    int[] answer = { 1, 2 };
}",
            @"Friend Class TestClass
    Private answer As Integer() = {1, 2}
End Class");
    }

    [Fact]
    public async Task TestMethodWithCommentsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    public void TestMethod<T, T2, T3>(out T argument, ref T2 argument2, T3 argument3) where T : class, new where T2 : struct
    {
        argument = null; //1
        argument2 = default(T2); //2
        argument3 = default(T3); //3
    }
}", @"Imports System.Runtime.InteropServices

Friend Class TestClass
    Public Sub TestMethod(Of T As {Class, New}, T2 As Structure, T3)(<Out> ByRef argument As T, ByRef argument2 As T2, argument3 As T3)
        argument = Nothing '1
        argument2 = Nothing '2
        argument3 = Nothing '3
    End Sub
End Class

2 source compilation errors:
CS1003: Syntax error, '(' expected
CS1026: ) expected");
    }

    [Fact]
    public async Task TestMethodWithReturnTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    public int TestMethod<T, T2, T3>(out T argument, ref T2 argument2, T3 argument3) where T : class, new where T2 : struct
    {
        return 0;
    }
}", @"Imports System.Runtime.InteropServices

Friend Class TestClass
    Public Function TestMethod(Of T As {Class, New}, T2 As Structure, T3)(<Out> ByRef argument As T, ByRef argument2 As T2, argument3 As T3) As Integer
        Return 0
    End Function
End Class

3 source compilation errors:
CS1003: Syntax error, '(' expected
CS1026: ) expected
CS0177: The out parameter 'argument' must be assigned to before control leaves the current method");
    }

    [Fact]
    public async Task TestStaticMethodAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    public static void TestMethod<T, T2, T3>(out T argument, ref T2 argument2, T3 argument3) where T : class, new where T2 : struct
    {
        argument = null;
        argument2 = default(T2);
        argument3 = default(T3);
    }
}", @"Imports System.Runtime.InteropServices

Friend Class TestClass
    Public Shared Sub TestMethod(Of T As {Class, New}, T2 As Structure, T3)(<Out> ByRef argument As T, ByRef argument2 As T2, argument3 As T3)
        argument = Nothing
        argument2 = Nothing
        argument3 = Nothing
    End Sub
End Class

2 source compilation errors:
CS1003: Syntax error, '(' expected
CS1026: ) expected");
    }

    [Fact]
    public async Task TestPrivateMainMethodIsAccessibleEntryPointAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"static class Program
{
    static void Main(string[] args)
    {
    }

    static void Helper()
    {
    }
}

class ClassProgram
{
    private static int Main()
    {
        return 0;
    }

    void Main(int notAnEntryPoint)
    {
    }

    class Nested
    {
        static void Main()
        {
        }
    }
}

struct StructProgram
{
    static int Main(string[] args)
    {
        return 0;
    }
}", @"Friend Module Program
    Friend Sub Main(args As String())
    End Sub

    Private Sub Helper()
    End Sub
End Module

Friend Class ClassProgram
    Friend Shared Function Main() As Integer
        Return 0
    End Function

    Private Sub Main(notAnEntryPoint As Integer)
    End Sub

    Friend Class Nested
        Friend Shared Sub Main()
        End Sub
    End Class
End Class

Friend Structure StructProgram
    Friend Shared Function Main(args As String()) As Integer
        Return 0
    End Function
End Structure");
    }

    [Fact]
    public async Task TestPrivateNestedTypeOfEntryPointIsAccessibleAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class Program
{
    private class Nested
    {
        struct Inner
        {
            public static void Main() { }
        }
    }

    class NoEntryPoint
    {
        static void Main(int notAnEntryPoint) { }
    }
}", @"Friend Class Program
    Friend Class Nested
        Friend Structure Inner
            Public Shared Sub Main()
            End Sub
        End Structure
    End Class

    Private Class NoEntryPoint
        Private Shared Sub Main(notAnEntryPoint As Integer)
        End Sub
    End Class
End Class");
    }

    [Fact]
    public async Task TestMainMethodsThatAreNotPrivateEntryPointsKeepTheirAccessibilityAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Threading.Tasks;

class Visible
{
    internal static void Main() { }
}

class Inherited
{
    protected static void Main() { }
}

class GenericMethod
{
    static void Main<T>() { }
}

class GenericType<T>
{
    static void Main() { }
}

class OtherSignatures
{
    static void Main(string arg) { }
    static long Main(int arg) { return 0; }
    static void main() { }
}

class AsyncProgram
{
    static async Task Main() { await Task.Delay(1); }
}

partial class PartialProgram
{
    static partial void Main(string[] args);
}

partial class PartialProgram
{
    static partial void Main(string[] args) { }
}

class RefArgs
{
    static void Main(ref string[] args) { }
}", @"Imports System.Threading.Tasks

Friend Class Visible
    Friend Shared Sub Main()
    End Sub
End Class

Friend Class Inherited
    Protected Shared Sub Main()
    End Sub
End Class

Friend Class GenericMethod
    Private Shared Sub Main(Of T)()
    End Sub
End Class

Friend Class GenericType(Of T)
    Private Shared Sub Main()
    End Sub
End Class

Friend Class OtherSignatures
    Private Shared Sub Main(arg As String)
    End Sub
    Private Shared Function Main(arg As Integer) As Long
        Return 0
    End Function
    Private Shared Sub main()
    End Sub
End Class

Friend Class AsyncProgram
    Private Shared Async Function Main() As Task
        Await Task.Delay(1)
    End Function
End Class

Partial Class PartialProgram
    Private Shared Partial Sub Main(args As String())
    End Sub
End Class

Partial Class PartialProgram
    Private Shared Partial Sub Main(args As String())
    End Sub
End Class

Friend Class RefArgs
    Private Shared Sub Main(ByRef args As String())
    End Sub
End Class

1 target compilation errors:
BC31433: Method 'Main' cannot be declared 'Partial' because only one method 'Main' can be marked 'Partial'.");
    }

    [Fact]
    public async Task TestPrivateMainMethodInInterfaceKeepsItsAccessibilityAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"interface IProgram
{
    private static void Main() { }
}", @"Friend Interface IProgram
    Private Shared Sub Main()
    End Sub
End Interface

2 target compilation errors:
BC30270: 'Private' is not valid on an interface method declaration.
BC30603: Statement cannot appear within an interface body.");
    }

    [Fact]
    public async Task InheritedDefaultIsNotRepeatedWhereItCouldChangeWhichMethodOrValueACallUsesAsync()
    {
        var convertedCode = await ConvertAsync<CSToVBConversion>(@"using System.Runtime.InteropServices;
public interface ILog {
    void Write(string text, int level = 1);
    void Close(int code = 2);
}
public class Log : ILog {
    public void Write(object value) { }
    // Write(""a"") must not start calling this overload
    public void Write(string text, int level) { }
    // Close() must not start passing 2
    public void Close([Optional] int code) { }
}");

        Assert.Contains("Sub Write(text As String, level As Integer) Implements ILog.Write", convertedCode);
        Assert.DoesNotContain("Optional code As Integer = 2) Implements", convertedCode);
    }

    [Fact]
    public async Task ImplementingAndOverridingMembersRepeatOptionalParameterDefaultsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
public enum Mode { Fast = 1, Safe = 2, Error = 3 }
public interface IDocument {
    void Close(bool force = true, Mode mode = Mode.Safe, string reason = null, int? timeout = 5);
    void Limits(decimal d = 1.5m, ulong u = ulong.MaxValue, double nan = double.NaN, Mode? nullableMode = Mode.Error);
    int this[int i, Mode m = Mode.Fast] { get; }
}
public class Base {
    public virtual void Size(double width = 1.5, Mode mode = (Mode)4) { }
    public virtual void When([Optional, DateTimeConstant(630822816000000000)] System.DateTime d) { }
}
public class Document : Base, IDocument {
    public void Close(bool force, Mode mode, string reason, int? timeout) { }
    public void Limits(decimal d, ulong u, double nan, Mode? nullableMode) { }
    public int this[int i, Mode m] { get { return i; } }
    public override void Size(double width, Mode mode) { }
    public override void When(System.DateTime d) { }
}
public class Sealed : Document {
    public sealed override void Size(double width, Mode mode) { }
}
public class ExplicitDocument : IDocument {
    void IDocument.Close(bool force, Mode mode, string reason, int? timeout) { }
    void IDocument.Limits(decimal d, ulong u, double nan, Mode? nullableMode) { }
    int IDocument.this[int i, Mode m] { get { return i; } }
}", @"Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices

Public Enum Mode
    Fast = 1
    Safe = 2
    [Error] = 3
End Enum

Public Interface IDocument
    Sub Close(Optional force As Boolean = True, Optional mode As Mode = Mode.Safe, Optional reason As String = Nothing, Optional timeout As Integer? = 5)
    Sub Limits(Optional d As Decimal = 1.5D, Optional u As ULong = ULong.MaxValue, Optional nan As Double = Double.NaN, Optional nullableMode As Mode? = Mode.Error)
    Default ReadOnly Property Item(i As Integer, Optional m As Mode = Mode.Fast) As Integer
End Interface

Public Class Base
    Public Overridable Sub Size(Optional width As Double = 1.5, Optional mode As Mode = 4)
    End Sub
    Public Overridable Sub [When](
<[Optional], DateTimeConstant(630822816000000000)> d As Date)
    End Sub
End Class

Public Class Document
    Inherits Base
    Implements IDocument
    Public Sub Close(Optional force As Boolean = True, Optional mode As Mode = Mode.Safe, Optional reason As String = Nothing, Optional timeout As Integer? = 5) Implements IDocument.Close
    End Sub
    Public Sub Limits(Optional d As Decimal = 1.5D, Optional u As ULong = ULong.MaxValue, Optional nan As Double = Double.NaN, Optional nullableMode As Mode? = Mode.Error) Implements IDocument.Limits
    End Sub
    Default Public ReadOnly Property Item(i As Integer, Optional m As Mode = Mode.Fast) As Integer Implements IDocument.Item
        Get
            Return i
        End Get
    End Property
    Public Overrides Sub Size(Optional width As Double = 1.5R, Optional mode As Mode = 4)
    End Sub
    Public Overrides Sub [When](d As Date)
    End Sub
End Class

Public Class Sealed
    Inherits Document
    Public NotOverridable Overrides Sub Size(Optional width As Double = 1.5R, Optional mode As Mode = 4)
    End Sub
End Class

Public Class ExplicitDocument
    Implements IDocument
    Private Sub Close(Optional force As Boolean = True, Optional mode As Mode = Mode.Safe, Optional reason As String = Nothing, Optional timeout As Integer? = 5) Implements IDocument.Close
    End Sub
    Private Sub Limits(Optional d As Decimal = 1.5D, Optional u As ULong = ULong.MaxValue, Optional nan As Double = Double.NaN, Optional nullableMode As Mode? = Mode.Error) Implements IDocument.Limits
    End Sub
    Private ReadOnly Property Item(i As Integer, Optional m As Mode = Mode.Fast) As Integer Implements IDocument.Item
        Get
            Return i
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestAbstractMethodAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"abstract class TestClass
{
    public abstract void TestMethod();
}", @"Friend MustInherit Class TestClass
    Public MustOverride Sub TestMethod()
End Class");
    }

    [Fact]
    public async Task TestNewMethodIsOverloadsNotShadowsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    public void TestMethod()
    {
    }

    public void TestMethod(int i)
    {
    }
}

class TestSubclass : TestClass
{
    public new void TestMethod()
    {
        TestMethod(3);
        System.Console.WriteLine(""Shadowed implementation"");
    }
}", @"Friend Class TestClass
    Public Sub TestMethod()
    End Sub

    Public Sub TestMethod(i As Integer)
    End Sub
End Class

Friend Class TestSubclass
    Inherits TestClass
    Public Overloads Sub TestMethod()
        TestMethod(3)
        System.Console.WriteLine(""Shadowed implementation"")
    End Sub
End Class", conversionOptions: EmptyNamespaceOptionStrictOff);
    }

    [Fact]
    public async Task NewModifierBecomesShadowsWhereOverloadsIsInvalidAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class B {
    public int Field;
    public const int Constant = 1;
    public class Nested { }
    public delegate void Handler();
    public enum Kind { A }
    public event EventHandler Changed;
    public event EventHandler Custom { add { } remove { } }
    public interface INested { }
    public struct S { }
    public void M() { }
    public int P { get { return 0; } }
    public int this[int i] { get { return i; } }
}
public class D : B {
    public new int Field;
    public new const int Constant = 2;
    public new class Nested { }
    public new delegate void Handler();
    public new enum Kind { B }
    public new event EventHandler Changed;
    public new event EventHandler Custom { add { } remove { } }
    public new interface INested { }
    public new struct S { }
    public new void M() { }
    public new int P { get { return 1; } }
    public new int this[int i] { get { return -i; } }
}",
            @"Imports System

Public Class B
    Public Field As Integer
    Public Const Constant As Integer = 1
    Public Class Nested
    End Class
    Public Delegate Sub Handler()
    Public Enum Kind
        A
    End Enum
    Public Event Changed As EventHandler
    Public Custom Event Custom As EventHandler
        AddHandler(value As EventHandler)
        End AddHandler
        RemoveHandler(value As EventHandler)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
    Public Interface INested
    End Interface
    Public Structure S
    End Structure
    Public Sub M()
    End Sub
    Public ReadOnly Property P As Integer
        Get
            Return 0
        End Get
    End Property
    Default Public ReadOnly Property Item(i As Integer) As Integer
        Get
            Return i
        End Get
    End Property
End Class

Public Class D
    Inherits B
    Public Shadows Field As Integer
    Public Shadows Const Constant As Integer = 2
    Public Shadows Class Nested
    End Class
    Public Shadows Delegate Sub Handler()
    Public Shadows Enum Kind
        B
    End Enum
    Public Shadows Event Changed As EventHandler
    Public Shadows Custom Event Custom As EventHandler
        AddHandler(value As EventHandler)
        End AddHandler
        RemoveHandler(value As EventHandler)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
    Public Shadows Interface INested
    End Interface
    Public Shadows Structure S
    End Structure
    Public Overloads Sub M()
    End Sub
    Public Overloads ReadOnly Property P As Integer
        Get
            Return 1
        End Get
    End Property
    Default Public Overloads ReadOnly Property Item(i As Integer) As Integer
        Get
            Return -i
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task NewModifierInModuleIsDroppedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public static class C {
    public static new string ToString = """";
    public static new bool Equals(object a, object b) { return false; }
}",
            @"Public Module C
    Public ToString As String = """"
    Public Function Equals(a As Object, b As Object) As Boolean
        Return False
    End Function
End Module");
    }

    [Fact]
    public async Task TestMethodOverloadingInheritedMethodIsOverloadsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class BaseClass
{
    public static void SomeAction()
    {
    }
}

class DerivedClass : BaseClass
{
    public static void SomeAction(string t)
    {
        SomeAction();
    }
}", @"Friend Class BaseClass
    Public Shared Sub SomeAction()
    End Sub
End Class

Friend Class DerivedClass
    Inherits BaseClass
    Public Shared Overloads Sub SomeAction(t As String)
        SomeAction()
    End Sub
End Class");
    }

    [Fact]
    public async Task TestMethodOverloadingObjectMethodIsOverloadsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Collections.Generic;

public class Item
{
    public string Name;
}

public class Comparer : IEqualityComparer<Item>
{
    public bool Equals(Item x, Item y)
    {
        return x.Name == y.Name;
    }

    public int GetHashCode(Item obj)
    {
        return obj.Name.GetHashCode();
    }
}", @"Imports System.Collections.Generic

Public Class Item
    Public Name As String
End Class

Public Class Comparer
    Implements IEqualityComparer(Of Item)
    Public Overloads Function Equals(x As Item, y As Item) As Boolean Implements IEqualityComparer(Of Item).Equals
        Return Equals(x.Name, y.Name)
    End Function

    Public Overloads Function GetHashCode(obj As Item) As Integer Implements IEqualityComparer(Of Item).GetHashCode
        Return obj.Name.GetHashCode()
    End Function
End Class");
    }

    [Fact]
    public async Task TestMembersOverloadingInheritedMembersAreOverloadsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

public struct Point : IEquatable<Point>
{
    public int X;
    public bool Equals(Point other) { return X == other.X; }
    public string ToString(string format) { return X.ToString(format); }
}

public class BaseList
{
    public string this[string key] { get { return key; } }
    public virtual void Add(object item) { }
    public void Remove<T>(T item) { }
}

public class DerivedList : BaseList
{
    public int this[int index] { get { return index + this[""a""].Length; } }
    public void Add(int item) { Add((object)item); }
    public void Remove(int item) { Remove<object>(item); }
    public void remove(string item) { }
}

public interface IBase
{
    void Run(int i);
}

public interface IDerived : IBase
{
    void Run(string s);
}

public static class User
{
    public static void Use(IDerived d) { d.Run(1); d.Run(""s""); }
}",
            @"Imports System

Public Structure Point
    Implements IEquatable(Of Point)
    Public X As Integer
    Public Overloads Function Equals(other As Point) As Boolean Implements IEquatable(Of Point).Equals
        Return X = other.X
    End Function
    Public Overloads Function ToString(format As String) As String
        Return X.ToString(format)
    End Function
End Structure

Public Class BaseList
    Default Public ReadOnly Property Item(key As String) As String
        Get
            Return key
        End Get
    End Property
    Public Overridable Sub Add(item As Object)
    End Sub
    Public Sub Remove(Of T)(item As T)
    End Sub
End Class

Public Class DerivedList
    Inherits BaseList
    Default Public Overloads ReadOnly Property Item(index As Integer) As Integer
        Get
            Return index + Me(""a"").Length
        End Get
    End Property
    Public Overloads Sub Add(item As Integer)
        Add(CObj(item))
    End Sub
    Public Overloads Sub Remove(item As Integer)
        Remove(Of Object)(item)
    End Sub
    Public Overloads Sub remove(item As String)
    End Sub
End Class

Public Interface IBase
    Sub Run(i As Integer)
End Interface

Public Interface IDerived
    Inherits IBase
    Overloads Sub Run(s As String)
End Interface

Public Module User
    Public Sub Use(d As IDerived)
        d.Run(1)
        d.Run(""s"")
    End Sub
End Module");
    }

    [Fact]
    public async Task TestNestedStaticClassMethodOverloadingObjectMethodIsOverloadsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class Outer
{
    public static class Helpers
    {
        public static bool Equals(int a, int b)
        {
            return a == b;
        }
    }
}", @"Friend Class Outer
    Public NotInheritable Class Helpers
        Public Shared Overloads Function Equals(a As Integer, b As Integer) As Boolean
            Return a = b
        End Function
    End Class
End Class");
    }

    [Fact]
    public async Task TestIndexerWithIndexerNameAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

public class BaseText
{
    [IndexerName(""Chars"")]
    public char this[string key] { get { return key[0]; } }
}

public class DerivedText : BaseText
{
    [IndexerName(""Chars"")]
    public char this[int index] { get { return this[""a""]; } }
}", @"Imports System.Runtime.CompilerServices

Public Class BaseText
    <IndexerName(""Chars"")>
    Default Public ReadOnly Property Chars(key As String) As Char
        Get
            Return key(0)
        End Get
    End Property
End Class

Public Class DerivedText
    Inherits BaseText
    <IndexerName(""Chars"")>
    Default Public Overloads ReadOnly Property Chars(index As Integer) As Char
        Get
            Return Me(""a"")
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestIndexerNamedLikeKeywordAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

public class Log
{
    [IndexerName(""Error"")]
    public string this[int i] { get { return """"; } }
}", @"Imports System.Runtime.CompilerServices

Public Class Log
    <IndexerName(""Error"")>
    Default Public ReadOnly Property [Error](i As Integer) As String
        Get
            Return """"
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestNamedIndexerImplementingInterfaceIndexerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

public interface IByKey
{
    int this[string key] { get; }
}

public class Sheet : IByKey
{
    [IndexerName(""Cell"")]
    public int this[string key] { get { return 1; } }
}

public class BaseGrid
{
    [IndexerName(""Cell"")]
    public virtual int this[int i] { get { return i; } }
}

public class DerivedGrid : BaseGrid, IByKey
{
    public override int this[int i] { get { return 0; } }

    public int this[string key] { get { return 2; } }
}", @"Imports System.Runtime.CompilerServices

Public Interface IByKey
    Default ReadOnly Property Item(key As String) As Integer
End Interface

Public Class Sheet
    Implements IByKey
    <IndexerName(""Cell"")>
    Default Public ReadOnly Property Cell(key As String) As Integer Implements IByKey.Item
        Get
            Return 1
        End Get
    End Property
End Class

Public Class BaseGrid
    <IndexerName(""Cell"")>
    Default Public Overridable ReadOnly Property Cell(i As Integer) As Integer
        Get
            Return i
        End Get
    End Property
End Class

Public Class DerivedGrid
    Inherits BaseGrid
    Implements IByKey
    Default Public Overrides ReadOnly Property Cell(i As Integer) As Integer
        Get
            Return 0
        End Get
    End Property

    Default Public Overloads ReadOnly Property Cell(key As String) As Integer Implements IByKey.Item
        Get
            Return 2
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestOverridingIndexerWithNothingToOverrideAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class NothingToOverride
{
    public override int this[int i] { get { return 0; } }
}", @"Public Class NothingToOverride
    Default Public Overrides ReadOnly Property Item(i As Integer) As Integer
        Get
            Return 0
        End Get
    End Property
End Class

1 source compilation errors:
CS0115: 'NothingToOverride.this[int]': no suitable method found to override
1 target compilation errors:
BC30284: property 'Item' cannot be declared 'Overrides' because it does not override a property in a base class.");
    }

    [Fact]
    public async Task TestOverridingIndexerOfUnresolvedBaseAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class UnresolvedBase : Missing
{
    public override int this[int i] { get { return 0; } }
}", @"Public Class UnresolvedBase
    Inherits Missing
    Default Public Overrides ReadOnly Property Item(i As Integer) As Integer
        Get
            Return 0
        End Get
    End Property
End Class

1 source compilation errors:
CS0246: The type or namespace name 'Missing' could not be found (are you missing a using directive or an assembly reference?)
2 target compilation errors:
BC30299: 'UnresolvedBase' cannot inherit from class 'Missing' because 'Missing' is declared 'NotInheritable'.
BC30284: property 'Item' cannot be declared 'Overrides' because it does not override a property in a base class.");
    }

    [Fact]
    public async Task TestIndexerOverridingNamedIndexerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

public class BaseGrid
{
    [IndexerName(""Cell"")]
    public virtual int this[int i] { get { return i; } }
}

public class DerivedGrid : BaseGrid
{
    public override int this[int i] { get { return 0; } }

    public int this[string key] { get { return this[key.Length]; } }
}

public abstract class GridWithSealedOverride : DerivedGrid
{
    public sealed override int this[int i] { get { return base[i]; } }
}", @"Imports System.Runtime.CompilerServices

Public Class BaseGrid
    <IndexerName(""Cell"")>
    Default Public Overridable ReadOnly Property Cell(i As Integer) As Integer
        Get
            Return i
        End Get
    End Property
End Class

Public Class DerivedGrid
    Inherits BaseGrid
    Default Public Overrides ReadOnly Property Cell(i As Integer) As Integer
        Get
            Return 0
        End Get
    End Property

    Default Public Overloads ReadOnly Property Cell(key As String) As Integer
        Get
            Return Me(key.Length)
        End Get
    End Property
End Class

Public MustInherit Class GridWithSealedOverride
    Inherits DerivedGrid
    Default Public NotOverridable Overrides ReadOnly Property Cell(i As Integer) As Integer
        Get
            Return MyBase.Cell(i)
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestAccessToInheritedIndexerWithAnotherNameAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

public class Grid
{
    [IndexerName(""Cell"")]
    public int this[string key] { get { return key.Length; } set { } }
}

public class Leaf : Grid
{
    public int this[double d] { get { return 0; } set { } }

    public int M(Leaf x)
    {
        this[""a""] = 5;
        this[""a""] += 2;
        this[""a""]++;
        x[""b""] = base[""a""];
        return this[""a""] + (x?[""b""] ?? 0) + this[1.5];
    }
}

public class RowLeaf : Grid
{
    [IndexerName(""Row"")]
    public int this[double d] { get { return 0; } set { } }

    public int M() { return this[""a""] + this[1.5]; }
}", @"Imports System.Runtime.CompilerServices

Public Class Grid
    <IndexerName(""Cell"")>
    Default Public Property Cell(key As String) As Integer
        Get
            Return key.Length
        End Get
        Set(value As Integer)
        End Set
    End Property
End Class

Public Class Leaf
    Inherits Grid
    Default Public Shadows Property Item(d As Double) As Integer
        Get
            Return 0
        End Get
        Set(value As Integer)
        End Set
    End Property

    Public Function M(x As Leaf) As Integer
        Cell(""a"") = 5
        Cell(""a"") += 2
        Cell(""a"") += 1
        x.Cell(""b"") = Cell(""a"")
        Return Cell(""a"") + If(x?.Cell(""b""), 0) + Me(1.5)
    End Function
End Class

Public Class RowLeaf
    Inherits Grid
    <IndexerName(""Row"")>
    Default Public Shadows Property Row(d As Double) As Integer
        Get
            Return 0
        End Get
        Set(value As Integer)
        End Set
    End Property

    Public Function M() As Integer
        Return Cell(""a"") + Me(1.5)
    End Function
End Class");
    }

    [Fact]
    public async Task TestDefaultPropertyWithAnotherNameThanInheritedOneAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

public interface IByKey
{
    [IndexerName(""Cell"")]
    int this[string key] { get; }
}

public interface IByKeyAndNumber : IByKey
{
    int this[double d] { get; }
}

public class Grid
{
    [IndexerName(""Cell"")]
    public virtual int this[string key] { get { return 1; } }
}

public class GridWithItemMethod : Grid
{
    public int Item() { return 2; }
}

public class NumberedAfterItemMethod : GridWithItemMethod
{
    public int this[double d] { get { return 3; } }
}

public class OverridingAndNumbered : Grid
{
    public override int this[string key] { get { return 4; } }

    public int this[double d] { get { return 5; } }
}", @"Imports System.Runtime.CompilerServices

Public Interface IByKey
    <IndexerName(""Cell"")>
    Default ReadOnly Property Cell(key As String) As Integer
End Interface

Public Interface IByKeyAndNumber
    Inherits IByKey
    Default Shadows ReadOnly Property Item(d As Double) As Integer
End Interface

Public Class Grid
    <IndexerName(""Cell"")>
    Default Public Overridable ReadOnly Property Cell(key As String) As Integer
        Get
            Return 1
        End Get
    End Property
End Class

Public Class GridWithItemMethod
    Inherits Grid
    Public Function Item() As Integer
        Return 2
    End Function
End Class

Public Class NumberedAfterItemMethod
    Inherits GridWithItemMethod
    Default Public ReadOnly Property Item(d As Double) As Integer
        Get
            Return 3
        End Get
    End Property
End Class

Public Class OverridingAndNumbered
    Inherits Grid
    Default Public Overrides ReadOnly Property Cell(key As String) As Integer
        Get
            Return 4
        End Get
    End Property

    Default Public Overloads ReadOnly Property Cell(d As Double) As Integer
        Get
            Return 5
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestAccessToPrivateIndexerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

public class Grid
{
    [IndexerName(""Cell"")]
    public int this[string key] { get { return 0; } }
}

public class Leaf : Grid
{
    private int this[double d] { get { return 1; } }

    public int M() { return this[1.5]; }
}

public class Lone
{
    private int this[int i] { get { return i; } }

    public int M() { return this[1]; }
}", @"Imports System.Runtime.CompilerServices

Public Class Grid
    <IndexerName(""Cell"")>
    Default Public ReadOnly Property Cell(key As String) As Integer
        Get
            Return 0
        End Get
    End Property
End Class

Public Class Leaf
    Inherits Grid
    Private ReadOnly Property Item(d As Double) As Integer
        Get
            Return 1
        End Get
    End Property

    Public Function M() As Integer
        Return Item(1.5)
    End Function
End Class

Public Class Lone
    Private ReadOnly Property Item(i As Integer) As Integer
        Get
            Return i
        End Get
    End Property

    Public Function M() As Integer
        Return Item(1)
    End Function
End Class");
    }

    [Fact]
    public async Task TestNewIndexerWithAnotherNameThanInheritedOneAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

public class Table
{
    public int this[int i] { get { return 0; } }
}

public class RowTable : Table
{
    [IndexerName(""Row"")]
    public new int this[int i] { get { return 1; } }

    [IndexerName(""Row"")]
    public int this[string key] { get { return 2; } }
}", @"Imports System.Runtime.CompilerServices

Public Class Table
    Default Public ReadOnly Property Item(i As Integer) As Integer
        Get
            Return 0
        End Get
    End Property
End Class

Public Class RowTable
    Inherits Table
    <IndexerName(""Row"")>
    Default Public Shadows ReadOnly Property Row(i As Integer) As Integer
        Get
            Return 1
        End Get
    End Property

    <IndexerName(""Row"")>
    Default Public Shadows ReadOnly Property Row(key As String) As Integer
        Get
            Return 2
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestPrivateIndexerBesideDefaultPropertyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Mixed
{
    public int this[int i] { get { return 0; } }
    private int this[string s] { get { return 1; } }

    public int M() { return this[1] + this[""a""]; }
}

public class MixedWithItem1
{
    public int this[int i] { get { return 0; } }
    private protected int this[string s] { get { return 1; } }

    public int Item1() { return this[""a""]; }
}

public class OnlyPrivate
{
    private int this[int i] { get { return 0; } }
    private int this[string s] { get { return 1; } }
}", @"Public Class Mixed
    Default Public ReadOnly Property Item(i As Integer) As Integer
        Get
            Return 0
        End Get
    End Property
    Private ReadOnly Property Item1(s As String) As Integer
        Get
            Return 1
        End Get
    End Property

    Public Function M() As Integer
        Return Me(1) + Item1(""a"")
    End Function
End Class

Public Class MixedWithItem1
    Default Public ReadOnly Property Item(i As Integer) As Integer
        Get
            Return 0
        End Get
    End Property
    Private Protected ReadOnly Property Item2(s As String) As Integer
        Get
            Return 1
        End Get
    End Property

    Public Function Item1() As Integer
        Return Item2(""a"")
    End Function
End Class

Public Class OnlyPrivate
    Private ReadOnly Property Item(i As Integer) As Integer
        Get
            Return 0
        End Get
    End Property
    Private ReadOnly Property Item(s As String) As Integer
        Get
            Return 1
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestPrivateIndexerBesideDefaultPropertyAndExplicitImplementationAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public interface IFoo
{
    int Item1();
}

public class C : IFoo
{
    public int this[int i] { get { return 0; } }
    private int this[string s] { get { return 1; } }

    int IFoo.Item1() { return this[""a""]; }
}", @"Public Interface IFoo
    Function Item1() As Integer
End Interface

Public Class C
    Implements IFoo
    Default Public ReadOnly Property Item(i As Integer) As Integer
        Get
            Return 0
        End Get
    End Property
    Private ReadOnly Property Item2(s As String) As Integer
        Get
            Return 1
        End Get
    End Property

    Private Function Item1() As Integer Implements IFoo.Item1
        Return Item2(""a"")
    End Function
End Class");
    }

    [Fact]
    public async Task TestExplicitIndexerImplementationsBesideDefaultPropertyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public interface IByIndex
{
    int this[int i] { get; }
}

public interface IByKey
{
    int this[string s] { get; }
}

public class C : IByIndex, IByKey
{
    int IByIndex.this[int i] { get { return 0; } }
    int IByKey.this[string s] { get { return 1; } }
    public int this[double d] { get { return 2; } }
}", @"Public Interface IByIndex
    Default ReadOnly Property Item(i As Integer) As Integer
End Interface

Public Interface IByKey
    Default ReadOnly Property Item(s As String) As Integer
End Interface

Public Class C
    Implements IByIndex, IByKey
    Private ReadOnly Property Item1(i As Integer) As Integer Implements IByIndex.Item
        Get
            Return 0
        End Get
    End Property
    Private ReadOnly Property Item2(s As String) As Integer Implements IByKey.Item
        Get
            Return 1
        End Get
    End Property
    Default Public ReadOnly Property Item(d As Double) As Integer
        Get
            Return 2
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestAccessToIndexerOfInterfacesWithDifferentNamesAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

public interface IByIndex
{
    [IndexerName(""Cell"")]
    int this[int i] { get; }
}

public interface IByKey
{
    [IndexerName(""Row"")]
    int this[string key] { get; }
}

public interface IByBoth : IByIndex, IByKey { }

public static class User
{
    public static int M(IByBoth both, IByIndex index) { return both[1] + both[""a""] + index[2]; }

    public static int G<T>(T both) where T : IByBoth { return both[1]; }
}", @"Imports System.Runtime.CompilerServices

Public Interface IByIndex
    <IndexerName(""Cell"")>
    Default ReadOnly Property Cell(i As Integer) As Integer
End Interface

Public Interface IByKey
    <IndexerName(""Row"")>
    Default ReadOnly Property Row(key As String) As Integer
End Interface

Public Interface IByBoth
    Inherits IByIndex, IByKey
End Interface

Public Module User
    Public Function M(both As IByBoth, index As IByIndex) As Integer
        Return both.Cell(1) + both.Row(""a"") + index(2)
    End Function

    Public Function G(Of T As IByBoth)(both As T) As Integer
        Return both.Cell(1)
    End Function
End Module");
    }

    [Fact]
    public async Task TestAccessToIndexerByDefaultNameAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Collections.Generic;

public class Table
{
    public int this[int i] { get { return i; } }

    public char M(List<int> list, string text, int[] array, Dictionary<string, int> map, Table other)
    {
        var sum = this[0] + list[0] + array[0] + map[""a""] + other[1];
        return text[sum];
    }
}", @"Imports System.Collections.Generic

Public Class Table
    Default Public ReadOnly Property Item(i As Integer) As Integer
        Get
            Return i
        End Get
    End Property

    Public Function M(list As List(Of Integer), text As String, array As Integer(), map As Dictionary(Of String, Integer), other As Table) As Char
        Dim sum = Me(0) + list(0) + array(0) + map(""a"") + other(1)
        Return text(sum)
    End Function
End Class");
    }

    [Fact]
    public async Task TestMethodNotOverloadingInheritedMethodHasNoOverloadsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class BaseClass
{
    public virtual void Run()
    {
    }

    private void Hidden()
    {
    }

    public int Count { get; set; }
}

class DerivedClass : BaseClass
{
    public override void Run()
    {
    }

    public int Count(int i)
    {
        return i;
    }

    public void Hidden(int i)
    {
    }
}

static class Helpers
{
    public static bool Equals(int a, int b)
    {
        return a == b;
    }

    public static string ToString(int[] values, string separator)
    {
        return string.Join(separator, values);
    }
}", @"Friend Class BaseClass
    Public Overridable Sub Run()
    End Sub

    Private Sub Hidden()
    End Sub

    Public Property Count As Integer
End Class

Friend Class DerivedClass
    Inherits BaseClass
    Public Overrides Sub Run()
    End Sub

    Public Function Count(i As Integer) As Integer
        Return i
    End Function

    Public Sub Hidden(i As Integer)
    End Sub
End Class

Friend Module Helpers
    Public Function Equals(a As Integer, b As Integer) As Boolean
        Return a = b
    End Function

    Public Function ToString(values As Integer(), separator As String) As String
        Return String.Join(separator, values)
    End Function
End Module");
    }


    [Fact]
    public async Task OperatorOverloadsAsync()
    {
        // Note a couple map to the same thing in C# so occasionally the result won't compile. The user can manually decide what to do in such scenarios.
        await TestConversionCSharpToVisualBasicAsync(@"public class AcmeClass
{
    public static AcmeClass operator +(int i, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator +(string s, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator -(int i, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator !(AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator *(int i, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator /(int i, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator %(string s, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator <<(AcmeClass ac, int i)
    {
        return ac;
    }
    public static AcmeClass operator >>(AcmeClass ac, int i)
    {
        return ac;
    }
    public static AcmeClass operator ==(string s, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator !=(string s, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator <(string s, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator >(string s, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator <=(string s, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator >=(string s, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator &(string s, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator |(string s, AcmeClass ac)
    {
        return ac;
    }
}", @"Public Class AcmeClass
    Public Shared Operator +(i As Integer, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator &(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator -(i As Integer, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator Not(ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator *(i As Integer, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator /(i As Integer, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator Mod(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator <<(ac As AcmeClass, i As Integer) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator >>(ac As AcmeClass, i As Integer) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator =(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator <>(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator <(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator >(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator <=(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator >=(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator And(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
    Public Shared Operator Or(s As String, ac As AcmeClass) As AcmeClass
        Return ac
    End Operator
End Class");
    }
 
    [Fact]
    public async Task TestNarrowingWideningConversionOperatorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"
public partial class MyInt
{
    public static explicit operator MyInt(int i)
    {
        return new MyInt();
    }

    public static implicit operator int(MyInt myInt)
    {
        return 1;
    }
}", @"
Public Partial Class MyInt
    Public Shared Narrowing Operator CType(i As Integer) As MyInt
        Return New MyInt()
    End Operator

    Public Shared Widening Operator CType(myInt As MyInt) As Integer
        Return 1
    End Operator
End Class"
        );
    }

    [Fact]
    public async Task TestSealedMethodAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    public sealed void TestMethod<T, T2, T3>(out T argument, ref T2 argument2, T3 argument3) where T : class, new where T2 : struct
    {
        argument = null;
        argument2 = default(T2);
        argument3 = default(T3);
    }
}", @"Imports System.Runtime.InteropServices

Friend Class TestClass
    Public NotOverridable Sub TestMethod(Of T As {Class, New}, T2 As Structure, T3)(<Out> ByRef argument As T, ByRef argument2 As T2, argument3 As T3)
        argument = Nothing
        argument2 = Nothing
        argument3 = Nothing
    End Sub
End Class

3 source compilation errors:
CS0238: 'TestClass.TestMethod<T, T2, T3>(out T, ref T2, T3)' cannot be sealed because it is not an override
CS1003: Syntax error, '(' expected
CS1026: ) expected
1 target compilation errors:
BC31088: 'NotOverridable' cannot be specified for methods that do not override another method.");
    }

    [Fact]
    public async Task TestExtensionMethodAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
static class TestClass
{
    public static void TestMethod(this String str)
    {
    }

    public static void TestMethod2Parameters(this String str, Action<string> _)
    {
    }
}", @"Imports System
Imports System.Runtime.CompilerServices

Friend Module TestClass
    <Extension()>
    Public Sub TestMethod(str As String)
    End Sub

    <Extension()>
    Public Sub TestMethod2Parameters(str As String, __ As Action(Of String))
    End Sub
End Module", conversionOptions: EmptyNamespaceOptionStrictOff);
    }

    [Fact]
    public async Task TestExtensionMethodWithExistingImportAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System; //Gets simplified away
using System.Runtime.CompilerServices;

static class TestClass
{
    public static void TestMethod(this String str)
    {
    }
}", @"Imports System.Runtime.CompilerServices

Friend Module TestClass
    <Extension()>
    Public Sub TestMethod(str As String)
    End Sub
End Module");
    }

    [Fact]
    public async Task TestExtensionMethodParameterModifiersAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Collections.Generic;

static class TestClass
{
    public static void Increment(this ref int value)
    {
        value++;
    }

    public static void Decrement(ref this int value)
    {
        value--;
    }

    public static T Identity<T>(this T value) where T : struct
    {
        return value;
    }

    public static int First(this int[] values, ref int index, out bool found, int fallback = 0)
    {
        found = values.Length > index;
        return found ? values[index] : fallback;
    }

    public static IEnumerable<T> Skip<T>(this IEnumerable<T> source)
    {
        return source;
    }
}", @"Imports System.Collections.Generic
Imports System.Runtime.CompilerServices
Imports System.Runtime.InteropServices

Friend Module TestClass
    <Extension()>
    Public Sub Increment(ByRef value As Integer)
        value += 1
    End Sub

    <Extension()>
    Public Sub Decrement(ByRef value As Integer)
        value -= 1
    End Sub

    <Extension()>
    Public Function Identity(Of T As Structure)(value As T) As T
        Return value
    End Function

    <Extension()>
    Public Function First(values As Integer(), ByRef index As Integer, <Out> ByRef found As Boolean, Optional fallback As Integer = 0) As Integer
        found = values.Length > index
        Return If(found, values(index), fallback)
    End Function

    <Extension()>
    Public Function Skip(Of T)(source As IEnumerable(Of T)) As IEnumerable(Of T)
        Return source
    End Function
End Module");
    }

    [Fact]
    public async Task TestPropertyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    public int Test { get; set; }
    public int Test2 {
        get { return 0; }
    }
    int m_test3;
    public int Test3 {
        get { return this.m_test3; }
        set { this.m_test3 = value; }
    }
}", @"Friend Class TestClass
    Public Property Test As Integer
    Public ReadOnly Property Test2 As Integer
        Get
            Return 0
        End Get
    End Property
    Private m_test3 As Integer
    Public Property Test3 As Integer
        Get
            Return m_test3
        End Get
        Set(value As Integer)
            m_test3 = value
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task CaseConflict_PropertyAndField_EnsureOtherClassNotAffectedAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class HasConflictingPropertyAndField {
    int test;
    public int Test {
        get { return test; }
        set { test = value; }
    }
}
public class ShouldNotChange {
    int test;
    public int Test1 {
        get { return test; }
        set { test = value; }
    }
}
",
            @"Public Class HasConflictingPropertyAndField
    Private testField As Integer
    Public Property Test As Integer
        Get
            Return testField
        End Get
        Set(value As Integer)
            testField = value
        End Set
    End Property
End Class

Public Class ShouldNotChange
    Private test As Integer
    Public Property Test1 As Integer
        Get
            Return test
        End Get
        Set(value As Integer)
            test = value
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task CaseConflict_ArgumentFieldAndMethodWithOverloadsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class HasConflictingMethodAndField {

    public int HasConflictingParam(int test) {
        this.teSt = test;
        return test;
    }

    int teSt;

    private int test() {
        return 1;
    }

    public int Test() {
        return test();
    }

    private int test(int arg) {
        return arg;
    }

    public int Test(int arg) {
        return test(arg);
    }
}",
            @"Public Class HasConflictingMethodAndField

    Public Function HasConflictingParam(test As Integer) As Integer
        teStField = test
        Return test
    End Function

    Private teStField As Integer

    Private Function testMethod() As Integer
        Return 1
    End Function

    Public Function Test() As Integer
        Return testMethod()
    End Function

    Private Function testMethod(arg As Integer) As Integer
        Return arg
    End Function

    Public Function Test(arg As Integer) As Integer
        Return testMethod(arg)
    End Function
End Class");
    }

    [Fact]
    public async Task CaseConflict_ArgumentFieldAndPropertyAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class HasConflictingPropertyAndField {

    public int HasConflictingParam(int test) {
        this.test = test;
        return test;
    }

    int test;

    public int Test {
        get { return test; }
        set { test = value; }
    }
}",
            @"Public Class HasConflictingPropertyAndField

    Public Function HasConflictingParam(test As Integer) As Integer
        testField = test
        Return test
    End Function

    Private testField As Integer

    Public Property Test As Integer
        Get
            Return testField
        End Get
        Set(value As Integer)
            testField = value
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task CaseConflict_ArgumentPropertyAndFieldAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class HasConflictingPropertyAndField {
    int test;
    public int Test {
        get { return test; }
        set { test = value; }
    }
    public int HasConflictingParam(int test) {
        Test = test;
        return test;
    }
}",
            @"Public Class HasConflictingPropertyAndField
    Private testField As Integer
    Public Property Test As Integer
        Get
            Return testField
        End Get
        Set(value As Integer)
            testField = value
        End Set
    End Property
    Public Function HasConflictingParam(test As Integer) As Integer
        Me.Test = test
        Return test
    End Function
End Class");
    }

    [Fact]
    public async Task CaseConflict_PartialClass_ArgumentFieldPropertyAndLocalInBothPartsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public partial class HasConflictingPropertyAndField {
    public int HasConflictingParam(int test) {
        int TEST = 0;
        this.test = test + TEST;
        return test;
    }
}

public partial class HasConflictingPropertyAndField {
    int test;
    public int Test {
        get 
        {
            int TEST = 0;
            return test + TEST;
        }
        set { test = value; }
    }
}",
            @"Public Partial Class HasConflictingPropertyAndField
    Public Function HasConflictingParam(test As Integer) As Integer
        Dim lTEST = 0
        testField = test + lTEST
        Return test
    End Function
End Class

Public Partial Class HasConflictingPropertyAndField
    Private testField As Integer
    Public Property Test As Integer
        Get
            Dim lTEST = 0
            Return testField + lTEST
        End Get
        Set(value As Integer)
            testField = value
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task TestPropertyWithExpressionBodyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class ConversionResult
{
    private string _sourcePathOrNull;

    public string SourcePathOrNull {
        get => _sourcePathOrNull;
        set => _sourcePathOrNull = string.IsNullOrWhiteSpace(value) ? null : value;
    }
}", @"Public Class ConversionResult
    Private _sourcePathOrNull As String

    Public Property SourcePathOrNull As String
        Get
            Return _sourcePathOrNull
        End Get
        Set(value As String)
            _sourcePathOrNull = If(String.IsNullOrWhiteSpace(value), Nothing, value)
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task TestOmmittedAccessorsReplacedWithExpressionBodyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class MyFavColor
{
    private string[] favColor => new string[] {""Red"", ""Green""};
    public string this[int index] => favColor[index];
}
", @"Friend Class MyFavColor
    Private ReadOnly Property favColor As String()
        Get
            Return New String() {""Red"", ""Green""}
        End Get
    End Property
    Default Public ReadOnly Property Item(index As Integer) As String
        Get
            Return favColor(index)
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestPropertyWithExpressionBodyThatCanBeStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

public class ConversionResult
{
    private int _num;

    public string Num {
        set => _num++;
    }

    public string Blanket {
        set => throw new Exception();
    }
}", @"Imports System

Public Class ConversionResult
    Private _num As Integer

    Public WriteOnly Property Num As String
        Set(value As String)
            _num += 1
        End Set
    End Property

    Public WriteOnly Property Blanket As String
        Set(value As String)
            Throw New Exception()
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task TestPropertyWithAttributeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    int value { get; set; }
}", @"Friend Class TestClass
    <DatabaseGenerated(DatabaseGeneratedOption.None)>
    Private Property value As Integer
End Class

3 source compilation errors:
CS0246: The type or namespace name 'DatabaseGeneratedAttribute' could not be found (are you missing a using directive or an assembly reference?)
CS0246: The type or namespace name 'DatabaseGenerated' could not be found (are you missing a using directive or an assembly reference?)
CS0103: The name 'DatabaseGeneratedOption' does not exist in the current context
2 target compilation errors:
BC30002: Type 'DatabaseGenerated' is not defined.
BC30451: 'DatabaseGeneratedOption' is not declared. It may be inaccessible due to its protection level.
");
    }

    [Fact]
    public async Task TestClassWithGlobalAttributeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"[global::System.Runtime.CompilerServices.CompilerGeneratedAttribute()]
internal class Resources
{
}", @"
<Global.System.Runtime.CompilerServices.CompilerGeneratedAttribute()>
Friend Class Resources
End Class
");
    }

    [Fact]
    public async Task TestConstructorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass<T, T2, T3> where T : class, new where T2 : struct
{
    public TestClass(out T argument, ref T2 argument2, T3 argument3)
    {
    }
}", @"Imports System.Runtime.InteropServices

Friend Class TestClass(Of T As {Class, New}, T2 As Structure, T3)
    Public Sub New(<Out> ByRef argument As T, ByRef argument2 As T2, argument3 As T3)
    End Sub
End Class

3 source compilation errors:
CS1003: Syntax error, '(' expected
CS1026: ) expected
CS0177: The out parameter 'argument' must be assigned to before control leaves the current method");
    }


    [Fact]
    public async Task TestStaticConstructorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"static SurroundingClass()
{
}", @"Shared Sub New()
End Sub");
    }

    [Fact]
    public async Task TestConstructorCallingBaseAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class MyBaseClass
{
    public MyBaseClass(object o)
    {
    }
}

public sealed class MyClass
 : MyBaseClass
{
	 public MyClass(object o)
	  : base(o)
	{
	}
}", @"Public Class MyBaseClass
    Public Sub New(o As Object)
    End Sub
End Class

Public NotInheritable Class [MyClass]
    Inherits MyBaseClass
    Public Sub New(o As Object)
        MyBase.New(o)
    End Sub
End Class");
    }

    [Fact]
    public async Task TestDestructorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    ~TestClass()
    {
    }
}", @"Friend Class TestClass
    Protected Overrides Sub Finalize()
    End Sub
End Class");
    }

    [Fact]
    public async Task TestExternDllImportAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"[DllImport(""kernel32.dll"", SetLastError = true)]
static extern IntPtr OpenProcess(AccessMask dwDesiredAccess, bool bInheritHandle, uint dwProcessId);",

            @"<DllImport(""kernel32.dll"", SetLastError:=True)>
Private Shared Function OpenProcess(dwDesiredAccess As AccessMask, bInheritHandle As Boolean, dwProcessId As UInteger) As IntPtr
End Function

3 source compilation errors:
CS0246: The type or namespace name 'DllImportAttribute' could not be found (are you missing a using directive or an assembly reference?)
CS0246: The type or namespace name 'DllImport' could not be found (are you missing a using directive or an assembly reference?)
CS0246: The type or namespace name 'AccessMask' could not be found (are you missing a using directive or an assembly reference?)
1 target compilation errors:
BC30002: Type 'AccessMask' is not defined.");
    }

    [Fact]
    public async Task TestEventAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    public event EventHandler MyEvent;
}", @"Friend Class TestClass
    Public Event MyEvent As EventHandler
End Class

1 source compilation errors:
CS0246: The type or namespace name 'EventHandler' could not be found (are you missing a using directive or an assembly reference?)");
    }

    [Fact]
    public async Task TestCustomEventAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass {
    EventHandler backingField;

    public event EventHandler MyEvent {
        add {
            this.backingField += value;
        }
        remove {
            this.backingField -= value;
        }
    }
    public void Reset() {
        backingField = null;
    }
}",
            @"Imports System

Friend Class TestClass
    Private backingField As EventHandler

    Public Custom Event MyEvent As EventHandler
        AddHandler(value As EventHandler)
            backingField = [Delegate].Combine(backingField, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
            backingField = [Delegate].Remove(backingField, value)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
            backingField?(sender, e)
        End RaiseEvent
    End Event
    Public Sub Reset()
        backingField = Nothing
    End Sub
End Class");
    }
    [Fact]
    public async Task TestCustomEvent_VB11_Async() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass {
    EventHandler backingField;

    public event EventHandler MyEvent {
        add { this.backingField += value; }
        remove { this.backingField -= value; }
    }
}",
            @"Imports System

Friend Class TestClass
    Private backingField As EventHandler

    Public Custom Event MyEvent As EventHandler
        AddHandler(value As EventHandler)
            backingField = [Delegate].Combine(backingField, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
            backingField = [Delegate].Remove(backingField, value)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)

            If backingField IsNot Nothing Then
                backingField(sender, e)
            End If
        End RaiseEvent
    End Event
End Class", conversionOptions: VisualBasic11);
    }
    [Fact]
    public async Task MultilineStringLiteral_VB11_Async() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass {
    string someMultiLineString = @""first line
second line"";
}",
            @"Public Class TestClass
    Private someMultiLineString As String = ""first line"" & Microsoft.VisualBasic.vbCrLf & ""second line""
End Class", conversionOptions: VisualBasic11, hasLineCommentConversionIssue: true);
    }
    [Fact]
    public async Task TestCustomEvent_TrivialExpressionAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
class TestClass {
    EventHandler _backingField;

    public event EventHandler MyEvent {
        add { _backingField += value; }
        remove { _backingField -= value; }
    }
}",
            @"Imports System

Friend Class TestClass
    Private _backingField As EventHandler

    Public Custom Event MyEvent As EventHandler
        AddHandler(value As EventHandler)
            _backingField = [Delegate].Combine(_backingField, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
            _backingField = [Delegate].Remove(_backingField, value)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
            _backingField?(sender, e)
        End RaiseEvent
    End Event
End Class");
    }
    [Fact]
    public async Task TestCustomEventUsingFieldEventAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

class TestClass {
    event EventHandler backingField;

    public event EventHandler MyEvent {
        add { backingField += value; }
        remove { backingField -= value; }
    }
}",
            @"Imports System

Friend Class TestClass
    Private Event backingField As EventHandler

    Public Custom Event MyEvent As EventHandler
        AddHandler(value As EventHandler)
            AddHandler backingField, value
        End AddHandler
        RemoveHandler(value As EventHandler)
            RemoveHandler backingField, value
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
            RaiseEvent backingField(sender, e)
        End RaiseEvent
    End Event
End Class");
    }
    [Fact]
    public async Task TestOverrideOfOneAccessorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class A {
    public virtual int P { get; set; }
    public virtual string Q { get; set; }
    protected virtual int R { get; set; }
}
public class B : A {
    public override int P { get { return 1; } }
    public override string Q { set { } }
    protected override int R => 2;
}", @"Public Class A
    Public Overridable Property P As Integer
    Public Overridable Property Q As String
    Protected Overridable Property R As Integer
End Class

Public Class B
    Inherits A
    Public Overrides Property P As Integer
        Get
            Return 1
        End Get
        Set(value As Integer)
            MyBase.P = value
        End Set
    End Property
    Public Overrides Property Q As String
        Get
            Return MyBase.Q
        End Get
        Set(value As String)
        End Set
    End Property
    Protected Overrides Property R As Integer
        Get
            Return 2
        End Get
        Set(value As Integer)
            MyBase.R = value
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task TestOverrideOfReadOnlyMetadataPropertyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Net;

public class Response : HttpWebResponse {
    [Obsolete]
    public Response() : base() { }
    public override string ContentType { get { return ""text/plain""; } }
}", @"Imports System
Imports System.Net

Public Class Response
    Inherits HttpWebResponse
    <Obsolete>
    Public Sub New()
        MyBase.New()
    End Sub
    Public Overrides ReadOnly Property ContentType As String
        Get
            Return ""text/plain""
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestOverrideOfRestrictedAccessorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class A {
    public virtual int Protected { get { return 0; } protected set { } }
    public virtual int ProtectedInternal { get { return 0; } protected internal set { } }
    public virtual int this[int index] { get { return index; } internal set { } }
}
public class B : A {
    public override int Protected { get { return 1; } }
    public override int ProtectedInternal { get { return 2; } }
    public override int this[int index] { get { return 3; } }
}", @"Public Class A
    Public Overridable Property [Protected] As Integer
        Get
            Return 0
        End Get
        Protected Set(value As Integer)
        End Set
    End Property
    Public Overridable Property ProtectedInternal As Integer
        Get
            Return 0
        End Get
        Protected Friend Set(value As Integer)
        End Set
    End Property
    Default Public Overridable Property Item(index As Integer) As Integer
        Get
            Return index
        End Get
        Friend Set(value As Integer)
        End Set
    End Property
End Class

Public Class B
    Inherits A
    Public Overrides Property [Protected] As Integer
        Get
            Return 1
        End Get
        Protected Set(value As Integer)
            MyBase.Protected = value
        End Set
    End Property
    Public Overrides Property ProtectedInternal As Integer
        Get
            Return 2
        End Get
        Protected Friend Set(value As Integer)
            MyBase.ProtectedInternal = value
        End Set
    End Property
    Default Public Overrides Property Item(index As Integer) As Integer
        Get
            Return 3
        End Get
        Friend Set(value As Integer)
            MyBase.Item(index) = value
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task TestOverrideOfOverrideWithOneAccessorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class A {
    public virtual int P { get; set; }
}
public class B : A {
    public override int P { get { return 1; } }
}
public class C : B {
    public override int P { set { } }
}", @"Public Class A
    Public Overridable Property P As Integer
End Class

Public Class B
    Inherits A
    Public Overrides Property P As Integer
        Get
            Return 1
        End Get
        Set(value As Integer)
            MyBase.P = value
        End Set
    End Property
End Class

Public Class C
    Inherits B
    Public Overrides Property P As Integer
        Get
            Return MyBase.P
        End Get
        Set(value As Integer)
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task TestOverrideOfPrivateAccessorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class A {
    public virtual int P { get { return 0; } private set { } }
}
public class B : A {
    public override int P { get { return 1; } }
}", @"Public Class A
    Public Overridable Property P As Integer
        Get
            Return 0
        End Get
        Private Set(value As Integer)
        End Set
    End Property
End Class

Public Class B
    Inherits A
    Public Overrides Property P As Integer
        Get
            Return 1
        End Get
    End Property
End Class

2 target compilation errors:
BC31108: Property cannot be declared 'Overridable' because it contains a 'Private' accessor.
BC30124: Property without a 'ReadOnly' or 'WriteOnly' specifier must provide both a 'Get' and a 'Set'.", expectCompilationErrors: true);
    }

    [Fact]
    public async Task TestOverrideOfMustOverrideAccessorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public abstract class A {
    public abstract int P { get; set; }
}
public abstract class B : A {
    public override int P { get { return 1; } }
}
public class D {
    public virtual int Q { get; set; }
}
public abstract class E : D {
    public abstract override int Q { get; }
}
public class F : E {
    public override int Q { get { return 1; } }
}", @"Public MustInherit Class A
    Public MustOverride Property P As Integer
End Class

Public MustInherit Class B
    Inherits A
    Public Overrides Property P As Integer
        Get
            Return 1
        End Get
    End Property
End Class

Public Class D
    Public Overridable Property Q As Integer
End Class

Public MustInherit Class E
    Inherits D
    Public MustOverride Overrides Property Q As Integer
End Class

Public Class F
    Inherits E
    Public Overrides Property Q As Integer
        Get
            Return 1
        End Get
    End Property
End Class

1 target compilation errors:
BC30124: Property without a 'ReadOnly' or 'WriteOnly' specifier must provide both a 'Get' and a 'Set'.", expectCompilationErrors: true);
    }

    [Fact]
    public async Task TestAbstractOverrideOfReadOnlyMetadataPropertyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Net;

public abstract class Response : HttpWebResponse {
    [Obsolete]
    protected Response() : base() { }
    public abstract override string ContentType { get; }
}

public class TextResponse : Response {
    [Obsolete]
    public TextResponse() : base() { }
    public override string ContentType => ""text/plain"";
}", @"Imports System
Imports System.Net

Public MustInherit Class Response
    Inherits HttpWebResponse
    <Obsolete>
    Protected Sub New()
        MyBase.New()
    End Sub
    Public MustOverride Overrides ReadOnly Property ContentType As String
End Class

Public Class TextResponse
    Inherits Response
    <Obsolete>
    Public Sub New()
        MyBase.New()
    End Sub
    Public Overrides ReadOnly Property ContentType As String
        Get
            Return ""text/plain""
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestOverrideOfOneAccessorKeepsCommentAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class A {
    public virtual int P { get; set; }
}
public class B : A {
    public override int P // note
    {
        get { return 1; }
    }
}", @"Public Class A
    Public Overridable Property P As Integer
End Class

Public Class B
    Inherits A
    Public Overrides Property P As Integer ' note
        Get
            Return 1
        End Get
        Set(value As Integer)
            MyBase.P = value
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task TestOverrideOfInitAccessorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class A {
    public virtual int P { get; init; }
}
public class B : A {
    public override int P { get { return 1; } }
}", @"Public Class A
    Public Overridable Property P As Integer
End Class

Public Class B
    Inherits A
    Public Overrides Property P As Integer
        Get
            Return 1
        End Get
        Set(value As Integer)
            MyBase.P = value
        End Set
    End Property
End Class");
    }

    [Fact]
    public async Task TestOverrideInNestedTypeOfPrivateAccessorAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Outer {
    public virtual int P { get; private set; }
    public class Inner : Outer {
        public override int P { get { return 1; } }
    }
}", @"Public Class Outer
    Private _P As Integer
    Public Overridable Property P As Integer
        Get
            Return _P
        End Get
        Private Set(value As Integer)
            _P = value
        End Set
    End Property
    Public Class Inner
        Inherits Outer
        Public Overrides Property P As Integer
            Get
                Return 1
            End Get
        End Property
    End Class
End Class

2 target compilation errors:
BC31108: Property cannot be declared 'Overridable' because it contains a 'Private' accessor.
BC30124: Property without a 'ReadOnly' or 'WriteOnly' specifier must provide both a 'Get' and a 'Set'.", expectCompilationErrors: true);
    }

    [Fact]
    public async Task SubscribeEventInPropertySetterAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.ComponentModel;

class TestClass {
    OwnerClass owner;

    public OwnerClass Owner {
        get { return owner; }
        set {
            owner = value;
            ((INotifyPropertyChanged)owner).PropertyChanged += OnOwnerChanged;
        }
    }
    void OnOwnerChanged(object sender, PropertyChangedEventArgs args) { }
}
class OwnerClass : INotifyPropertyChanged {
}",
            @"Imports System.ComponentModel

Friend Class TestClass
    Private ownerField As OwnerClass

    Public Property Owner As OwnerClass
        Get
            Return ownerField
        End Get
        Set(value As OwnerClass)
            ownerField = value
            AddHandler CType(ownerField, INotifyPropertyChanged).PropertyChanged, AddressOf OnOwnerChanged
        End Set
    End Property
    Private Sub OnOwnerChanged(sender As Object, args As PropertyChangedEventArgs)
    End Sub
End Class

Friend Class OwnerClass
    Implements INotifyPropertyChanged
End Class

1 source compilation errors:
CS0535: 'OwnerClass' does not implement interface member 'INotifyPropertyChanged.PropertyChanged'
1 target compilation errors:
BC30149: Class 'OwnerClass' must implement 'Event PropertyChanged As PropertyChangedEventHandler' for interface 'INotifyPropertyChanged'.");
    }
    [Fact]
    public async Task TestBaseIndexerAccessAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Collections;
using System.Runtime.CompilerServices;

class TestList : ArrayList
{
    public override object this[int index]
    {
        get { return base[index]; }
        set { base[index] = value; }
    }

    void TestMethod(ArrayList other)
    {
        base[0] = this[1];
        var item = base[2] ?? other[3];
    }
}

class TestGrid
{
    [IndexerName(""Cell"")]
    public virtual int this[int row, int column] { get { return 0; } set { } }
    [IndexerName(""Cell"")]
    public virtual int this[string name] => 0;
}

class DerivedGrid : TestGrid
{
    public override int this[int row, int column]
    {
        get { return base[row, column] + 1; }
        set { base[row, column] += value; }
    }
    public override int this[string name] => base[name];
}

enum Status { New }

class NewList
{
    // Status.New needs no brackets, so its type is still inferred
    public void Reset() { var next = Status.New; }
    [IndexerName(""New"")]
    public virtual int this[int index] => index;
}

class DerivedNewList : NewList
{
    public override int this[int index] => base[index] + 1;
}", @"Imports System.Collections
Imports System.Runtime.CompilerServices

Friend Class TestList
    Inherits ArrayList
    Default Public Overrides Property Item(index As Integer) As Object
        Get
            Return MyBase.Item(index)
        End Get
        Set(value As Object)
            MyBase.Item(index) = value
        End Set
    End Property

    Private Sub TestMethod(other As ArrayList)
        MyBase.Item(0) = Me(1)
        Dim item = If(MyBase.Item(2), other(3))
    End Sub
End Class

Friend Class TestGrid
    <IndexerName(""Cell"")>
    Default Public Overridable Property Cell(row As Integer, column As Integer) As Integer
        Get
            Return 0
        End Get
        Set(value As Integer)
        End Set
    End Property
    <IndexerName(""Cell"")>
    Default Public Overridable ReadOnly Property Cell(name As String) As Integer
        Get
            Return 0
        End Get
    End Property
End Class

Friend Class DerivedGrid
    Inherits TestGrid
    Default Public Overrides Overloads Property Cell(row As Integer, column As Integer) As Integer
        Get
            Return MyBase.Cell(row, column) + 1
        End Get
        Set(value As Integer)
            MyBase.Cell(row, column) += value
        End Set
    End Property
    Default Public Overrides Overloads ReadOnly Property Cell(name As String) As Integer
        Get
            Return MyBase.Cell(name)
        End Get
    End Property
End Class

Friend Enum Status
    [New]
End Enum

Friend Class NewList
    ' Status.New needs no brackets, so its type is still inferred
    Public Sub Reset()
        Dim [next] = Status.New
    End Sub
    <IndexerName(""New"")>
    Default Public Overridable ReadOnly Property [New](index As Integer) As Integer
        Get
            Return index
        End Get
    End Property
End Class

Friend Class DerivedNewList
    Inherits NewList
    Default Public Overrides ReadOnly Property [New](index As Integer) As Integer
        Get
            Return MyBase.[New](index) + 1
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestBaseIndexerNamedNewInLowerCaseAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Runtime.CompilerServices;

class NewList
{
    [IndexerName(""new"")]
    public virtual int this[int index] => index;
}

class DerivedNewList : NewList
{
    public override int this[int index] => base[index] + 1;
}", @"Imports System.Runtime.CompilerServices

Friend Class NewList
    <IndexerName(""new"")>
    Default Public Overridable ReadOnly Property [new](index As Integer) As Integer
        Get
            Return index
        End Get
    End Property
End Class

Friend Class DerivedNewList
    Inherits NewList
    Default Public Overrides ReadOnly Property [new](index As Integer) As Integer
        Get
            Return MyBase.[new](index) + 1
        End Get
    End Property
End Class");
    }

    [Fact]
    public async Task TestIndexerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass
{
    private int[] _Items;

    public int this[int index]
    {
        get
        {
            return _Items[index];
        }
        set
        {
            _Items[index] = value;
        }
    }

    public int this[string index]
    {
        get
        {
            return 0;
        }
    }

    private int m_test3;

    public int this[double index]
    {
        get
        {
            return this.m_test3;
        }
        set
        {
            this.m_test3 = value;
        }
    }
}", @"Friend Class TestClass
    Private _Items As Integer()

    Default Public Property Item(index As Integer) As Integer
        Get
            Return _Items(index)
        End Get
        Set(value As Integer)
            _Items(index) = value
        End Set
    End Property

    Default Public ReadOnly Property Item(index As String) As Integer
        Get
            Return 0
        End Get
    End Property

    Private m_test3 As Integer

    Default Public Property Item(index As Double) As Integer
        Get
            Return m_test3
        End Get
        Set(value As Integer)
            m_test3 = value
        End Set
    End Property
End Class");
    }
    [Fact]
    public async Task Interface_IndexerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public interface iDisplay {
    object this[int i] { get; set; }
}",
            @"Public Interface iDisplay
    Default Property Item(i As Integer) As Object
End Interface");
    }
    [Fact]
    public async Task Indexer_EmptySetterAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Collections

class TestClass : IList {

    public object this[int index] {
        get { return index; }
        set { }
    }
}",
            @"Imports System.Collections

Friend Class TestClass
    Implements IList

    Default Public Property Item(index As Integer) As Object Implements IList.Item
        Get
            Return index
        End Get
        Set(value As Object)
        End Set
    End Property
End Class

15 source compilation errors:
CS1002: ; expected
CS0535: 'TestClass' does not implement interface member 'IList.Add(object?)'
CS0535: 'TestClass' does not implement interface member 'IList.Clear()'
CS0535: 'TestClass' does not implement interface member 'IList.Contains(object?)'
CS0535: 'TestClass' does not implement interface member 'IList.IndexOf(object?)'
CS0535: 'TestClass' does not implement interface member 'IList.Insert(int, object?)'
CS0535: 'TestClass' does not implement interface member 'IList.Remove(object?)'
CS0535: 'TestClass' does not implement interface member 'IList.RemoveAt(int)'
CS0535: 'TestClass' does not implement interface member 'IList.IsFixedSize'
CS0535: 'TestClass' does not implement interface member 'IList.IsReadOnly'
CS0535: 'TestClass' does not implement interface member 'ICollection.CopyTo(Array, int)'
CS0535: 'TestClass' does not implement interface member 'ICollection.Count'
CS0535: 'TestClass' does not implement interface member 'ICollection.IsSynchronized'
CS0535: 'TestClass' does not implement interface member 'ICollection.SyncRoot'
CS0535: 'TestClass' does not implement interface member 'IEnumerable.GetEnumerator()'
14 target compilation errors:
BC30149: Class 'TestClass' must implement 'Function Add(value As Object) As Integer' for interface 'IList'.
BC30149: Class 'TestClass' must implement 'Sub Clear()' for interface 'IList'.
BC30149: Class 'TestClass' must implement 'Function Contains(value As Object) As Boolean' for interface 'IList'.
BC30149: Class 'TestClass' must implement 'Function IndexOf(value As Object) As Integer' for interface 'IList'.
BC30149: Class 'TestClass' must implement 'Sub Insert(index As Integer, value As Object)' for interface 'IList'.
BC30149: Class 'TestClass' must implement 'Sub Remove(value As Object)' for interface 'IList'.
BC30149: Class 'TestClass' must implement 'Sub RemoveAt(index As Integer)' for interface 'IList'.
BC30149: Class 'TestClass' must implement 'ReadOnly Property IsFixedSize As Boolean' for interface 'IList'.
BC30149: Class 'TestClass' must implement 'ReadOnly Property IsReadOnly As Boolean' for interface 'IList'.
BC30149: Class 'TestClass' must implement 'Sub CopyTo(array As Array, index As Integer)' for interface 'ICollection'.
BC30149: Class 'TestClass' must implement 'ReadOnly Property Count As Integer' for interface 'ICollection'.
BC30149: Class 'TestClass' must implement 'ReadOnly Property IsSynchronized As Boolean' for interface 'ICollection'.
BC30149: Class 'TestClass' must implement 'ReadOnly Property SyncRoot As Object' for interface 'ICollection'.
BC30149: Class 'TestClass' must implement 'Function GetEnumerator() As IEnumerator' for interface 'IEnumerable'.");
    }
    [Fact]
    public async Task Indexer_BadCaseAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"class TestClass {
    public object this[int index] {
        get { }
        set { }
    }
}",
            @"Friend Class TestClass
    Default Public Property Item(index As Integer) As Object
        Get
        End Get
        Set(value As Object)
        End Set
    End Property
End Class

1 source compilation errors:
CS0161: 'TestClass.this[int].get': not all code paths return a value");
    }

    [Fact]
    public async Task GenericMethodWithConstraintsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System; //Gets simplified away

public class BaseClass {
    public virtual void TestMethod<T>(T parameter)
        where T : class {
    }
}
public class TestClass : BaseClass {
    public override void TestMethod<T>(T parameter)
        where T : class {
    }
}",
            @"
Public Class BaseClass
    Public Overridable Sub TestMethod(Of T As Class)(parameter As T)
    End Sub
End Class

Public Class TestClass
    Inherits BaseClass
    Public Overrides Sub TestMethod(Of T As Class)(parameter As T)
    End Sub
End Class");
    }
    [Fact]
    public async Task NameMatchesWithTypeDateAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System; //Gets simplified away

class TestClass {
    private DateTime date;
}",
            @"
Friend Class TestClass
    Private [date] As Date
End Class");
    }
    [Fact]
    public async Task ParameterWithNamespaceTestAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass {
    public object TestMethod(System.Type param1, System.Globalization.CultureInfo param2) {
        return null;
    }
}",
            @"Public Class TestClass
    Public Function TestMethod(param1 As System.Type, param2 As System.Globalization.CultureInfo) As Object
        Return Nothing
    End Function
End Class", conversionOptions: EmptyNamespaceOptionStrictOff);
    }

    [Fact]// The stack trace displayed will change from time to time. Feel free to update this characterization test appropriately.
    public async Task InvalidOperatorOverloadsShowErrorInlineCharacterizationAsync()
    {
        // No valid conversion to C# - to implement this you'd need to create a new method, and convert all callers to use it.
        var convertedCode = await ConvertAsync<CSToVBConversion>(@"public class AcmeClass
{
    public static AcmeClass operator ++(int i, AcmeClass ac)
    {
        return ac;
    }
    public static AcmeClass operator --(string s, AcmeClass ac)
    {
        return ac;
    }
}");

        Assert.Contains("Cannot convert", convertedCode);
        Assert.Contains("public static AcmeClass operator ++(int i, AcmeClass ac)", convertedCode);
        Assert.Contains("public static AcmeClass operator --(string s, AcmeClass ac)", convertedCode);
    }
    [Fact]
    public async Task MethodOverloadsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class MailEmployee {
    public string Email { get; set; }
    protected bool Equals(MailEmployee other) {
        return Email == other.Email;
    }
    public override bool Equals(object obj) {
        return Equals((MailEmployee)obj);
    }
}",
            @"Public Class MailEmployee
    Public Property Email As String
    Protected Overloads Function Equals(other As MailEmployee) As Boolean
        Return Equals(Email, other.Email)
    End Function
    Public Overrides Function Equals(obj As Object) As Boolean
        Return Equals(CType(obj, MailEmployee))
    End Function
End Class");
    }
    [Fact]
    public async Task Interface_GetAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public interface IParametersProvider {
    IEnumerable<object> Parameters { get; }
}",
            @"Public Interface IParametersProvider
    ReadOnly Property Parameters As IEnumerable(Of Object)
End Interface

1 source compilation errors:
CS0246: The type or namespace name 'IEnumerable<>' could not be found (are you missing a using directive or an assembly reference?)");
    }
    [Fact]
    public async Task Interface_SetAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public interface IParametersProvider {
    IEnumerable<object> Parameters { set; }
}",
            @"Public Interface IParametersProvider
    WriteOnly Property Parameters As IEnumerable(Of Object)
End Interface

1 source compilation errors:
CS0246: The type or namespace name 'IEnumerable<>' could not be found (are you missing a using directive or an assembly reference?)");
    }
    [Fact]
    public async Task PartialMethodAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public partial class Entities {
    partial void OnContextCreated();
}",
            @"Public Partial Class Entities
    Partial Private Sub OnContextCreated()
    End Sub
End Class");
    }

    [Fact]
    public async Task TestNullableReferenceTypeAnnotationAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
using System.Linq.Expressions;

public class Category { }

public class Product {
    public string? Name { get; set; }
    public Category? Category { get; set; }
    public int? Count { get; set; }
    public T? Find<T>(T? value) where T : class => value;
    public U? First<U>(U? value) where U : struct => value;
    public static void HasOne<TRelated>(Expression<Func<Product, TRelated?>> navigation) where TRelated : class { }
    public static void Configure() {
        HasOne(p => p.Category);
    }
}", @"Imports System
Imports System.Linq.Expressions

Public Class Category
End Class

Public Class Product
    Public Property Name As String
    Public Property Category As Category
    Public Property Count As Integer?
    Public Function Find(Of T As Class)(value As T) As T
        Return value
    End Function
    Public Function First(Of U As Structure)(value As U?) As U?
        Return value
    End Function
    Public Shared Sub HasOne(Of TRelated As Class)(navigation As Expression(Of Func(Of Product, TRelated)))
    End Sub
    Public Shared Sub Configure()
        HasOne(Function(p) p.Category)
    End Sub
End Class");
    }

    [Fact]
    public async Task TestNullableAnnotationOfUnconstrainedTypeParameterAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Box {
    public T? Get<T>(T? value) => value;
}", @"Public Class Box
    Public Function [Get](Of T)(value As T) As T
        Return value
    End Function
End Class");
    }

    [Fact]
    public async Task TestNullableAnnotationBetweenArrayRanksAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Box {
    public string[]?[] Jagged;
    public int[]?[,]? Grid() { return null; }
    public void Fill(params byte[]?[]? chunks) { }
}", @"Public Class Box
    Public Jagged As String()()
    Public Function Grid() As Integer(,)()
        Return Nothing
    End Function
    Public Sub Fill(ParamArray chunks As Byte()())
    End Sub
End Class");
    }

    [Fact]
    public async Task TestNullableAnnotationOfUnresolvedTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class Box {
    public Missing? Value { get; set; }
}", @"Public Class Box
    Public Property Value As Missing?
End Class

1 source compilation errors:
CS0246: The type or namespace name 'Missing' could not be found (are you missing a using directive or an assembly reference?)
1 target compilation errors:
BC33101: Type 'Missing' must be a value type or a type argument constrained to 'Structure' in order to be used with 'Nullable' or nullable modifier '?'.", expectCompilationErrors: true);
    }

    [Fact]
    public async Task OverridesAndExplicitImplementationsRepeatTypeParameterConstraintsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"using System;
public interface IFactory {
    T Create<T>() where T : struct;
}
public abstract class Factory {
    public abstract TItem Make<TItem, TKey>() where TItem : class, IComparable<TKey>, new() where TKey : TItem;
    public virtual void Use<T>(T? value) where T : struct { }
}
public class Derived : Factory, IFactory {
    public override TValue Make<TValue, TOther>() { return new TValue(); }
    public override void Use<T>(T? value) where T : struct { }
    T IFactory.Create<T>() { return default; }
}", @"Imports System

Public Interface IFactory
    Function Create(Of T As Structure)() As T
End Interface

Public MustInherit Class Factory
    Public MustOverride Function Make(Of TItem As {Class, IComparable(Of TKey), New}, TKey As TItem)() As TItem
    Public Overridable Sub Use(Of T As Structure)(value As T?)
    End Sub
End Class

Public Class Derived
    Inherits Factory
    Implements IFactory
    Public Overrides Function Make(Of TValue As {Class, IComparable(Of TOther), New}, TOther As TValue)() As TValue
        Return New TValue()
    End Function
    Public Overrides Sub Use(Of T As Structure)(value As T?)
    End Sub
    Private Function Create(Of T As Structure)() As T Implements IFactory.Create
        Return Nothing
    End Function
End Class");
    }

    [Fact]
    public async Task TestNullableOnlyGenericConstraintsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;

public abstract class Repository {
    public abstract TItem? Find<TItem>(TItem? fallback);
}

public class EmptyRepository : Repository {
    public override TItem? Find<TItem>(TItem? fallback) where TItem : default => fallback;
}

public class Cache<TKey, TValue, TOwner>
    where TKey : notnull
    where TValue : notnull, IComparable?, new()
    where TOwner : class?, IDisposable {
    public delegate TResult Loader<TResult>(TKey key) where TResult : notnull;
    public static TResult Load<TResult>(TKey key, TResult value) where TResult : notnull => value;
}", @"Imports System

Public MustInherit Class Repository
    Public MustOverride Function Find(Of TItem)(fallback As TItem) As TItem
End Class

Public Class EmptyRepository
    Inherits Repository
    Public Overrides Function Find(Of TItem)(fallback As TItem) As TItem
        Return fallback
    End Function
End Class

Public Class Cache(Of TKey, TValue As {IComparable, New}, TOwner As {Class, IDisposable})
    Public Delegate Function Loader(Of TResult)(key As TKey) As TResult
    Public Shared Function Load(Of TResult)(key As TKey, value As TResult) As TResult
        Return value
    End Function
End Class");
    }

    [Fact]
    public async Task TestGenericConstraintToTypeNamedNotNullAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class notnull { }

public class Holder<T> where T : notnull { }", @"Public Class notnull
End Class

Public Class Holder(Of T As notnull)
End Class");
    }

    [Fact]
    public async Task DelegateCompoundAssignmentWithSideEffectsInTargetIsNotDuplicatedAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class C {
    private Action callback;
    private C Create() { return new C(); }
    public void Run(Action action) {
        callback += action;
        Create().callback += action;
    }
}",
            @"Imports System

Public Class C
    Private callback As Action
    Private Function Create() As C
        Return New C()
    End Function
    Public Sub Run(action As Action)
        callback = [Delegate].Combine(callback, action)
        Create().callback += action
    End Sub
End Class

1 target compilation errors:
BC30452: Operator '+' is not defined for types 'Action' and 'Action'.");
    }

    [Fact]
    public async Task CustomEventWithExpressionBodiedAccessorsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class C {
    private EventHandler handler;
    public event EventHandler Changed {
        add => handler = (EventHandler)Delegate.Combine(handler, value);
        remove => handler = (EventHandler)Delegate.Remove(handler, value);
    }
}",
            @"Imports System

Public Class C
    Private handler As EventHandler
    Public Custom Event Changed As EventHandler
        AddHandler(value As EventHandler)
            handler = CType([Delegate].Combine(handler, value), EventHandler)
        End AddHandler
        RemoveHandler(value As EventHandler)
            handler = CType([Delegate].Remove(handler, value), EventHandler)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
            handler?(sender, e)
        End RaiseEvent
    End Event
End Class");
    }

    [Fact]
    public async Task CustomEventRaisesOnlyAMemberHoldingItsDelegateAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class Other {
    public static EventHandler Handler;
}
public class C {
    private int count;
    private EventHandler handler;
    public event EventHandler Counted { add { count += 1; handler += value; } remove { count -= 1; handler -= value; } }
    public event EventHandler Elsewhere { add { Other.Handler += value; } remove { Other.Handler -= value; } }
}",
            @"Imports System

Public Class Other
    Public Shared Handler As EventHandler
End Class

Public Class C
    Private count As Integer
    Private handler As EventHandler
    Public Custom Event Counted As EventHandler
        AddHandler(value As EventHandler)
            count += 1
            handler = [Delegate].Combine(handler, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
            count -= 1
            handler = [Delegate].Remove(handler, value)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
            handler?(sender, e)
        End RaiseEvent
    End Event
    Public Custom Event Elsewhere As EventHandler
        AddHandler(value As EventHandler)
            Other.Handler = [Delegate].Combine(Other.Handler, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
            Other.Handler = [Delegate].Remove(Other.Handler, value)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
End Class");
    }

    [Fact]
    public async Task CustomEventWithUnboundAccessorTargetAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class C {
    public event EventHandler Changed { add { Missing += value; } remove { } }
}",
            @"Imports System

Public Class C
    Public Custom Event Changed As EventHandler
        AddHandler(value As EventHandler)
            Missing = [Delegate].Combine(Missing, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
End Class

1 source compilation errors:
CS0103: The name 'Missing' does not exist in the current context
1 target compilation errors:
BC30109: 'Missing' is a class type and cannot be used as an expression.");
    }

    [Fact]
    public async Task CustomEventForwardingToAnInheritedEventHasNoRaiseEventBodyAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class Base {
    public event EventHandler Changed;
    public static event EventHandler Shared;
}
public class D : Base {
    public event EventHandler Updated { add { Changed += value; } remove { Changed -= value; } }
    public event EventHandler Qualified { add { Base.Shared += value; } remove { Base.Shared -= value; } }
    public event EventHandler Unqualified { add { Shared += value; } remove { Shared -= value; } }
}",
            @"Imports System

Public Class Base
    Public Event Changed As EventHandler
    Public Shared Event [Shared] As EventHandler
End Class

Public Class D
    Inherits Base
    Public Custom Event Updated As EventHandler
        AddHandler(value As EventHandler)
            AddHandler Changed, value
        End AddHandler
        RemoveHandler(value As EventHandler)
            RemoveHandler Changed, value
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
    Public Custom Event Qualified As EventHandler
        AddHandler(value As EventHandler)
            AddHandler [Shared], value
        End AddHandler
        RemoveHandler(value As EventHandler)
            RemoveHandler [Shared], value
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
    Public Custom Event Unqualified As EventHandler
        AddHandler(value As EventHandler)
            AddHandler [Shared], value
        End AddHandler
        RemoveHandler(value As EventHandler)
            RemoveHandler [Shared], value
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
End Class");
    }

    [Fact]
    public async Task CustomEventForwardingToAnotherObjectHasNoRaiseEventBodyAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public class Wrapper {
    private Wrapper inner;
    private EventHandler handler;
    public event EventHandler Changed { add { inner.Changed += value; } remove { inner.Changed -= value; } }
    public event EventHandler Handled { add { inner.handler += value; } remove { inner.handler -= value; } }
}",
            @"Imports System

Public Class Wrapper
    Private inner As Wrapper
    Private handler As EventHandler
    Public Custom Event Changed As EventHandler
        AddHandler(value As EventHandler)
            AddHandler inner.Changed, value
        End AddHandler
        RemoveHandler(value As EventHandler)
            RemoveHandler inner.Changed, value
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
    Public Custom Event Handled As EventHandler
        AddHandler(value As EventHandler)
            inner.handler = [Delegate].Combine(inner.handler, value)
        End AddHandler
        RemoveHandler(value As EventHandler)
            inner.handler = [Delegate].Remove(inner.handler, value)
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
End Class");
    }

    [Fact]
    public async Task InheritedVirtualMemberHiddenInVisualBasicIsCalledThroughItsDeclaringTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class B {
    public virtual int Value { get; set; }
    protected virtual int Size { get { return 1; } }
    public virtual int _Count { get { return 1; } }
    public virtual System.EventHandler ChangedEvent { get { return null; } }
}
public class C : B {
    private int value;
    private int size;
    public int Count { get; set; }
    public event System.EventHandler Changed;
    public int Run() { return Value + value + Size + size + _Count; }
    public object Handler() { return ChangedEvent; }
}", @"Public Class B
    Public Overridable Property Value As Integer
    Protected Overridable ReadOnly Property Size As Integer
        Get
            Return 1
        End Get
    End Property
    Public Overridable ReadOnly Property _Count As Integer
        Get
            Return 1
        End Get
    End Property
    Public Overridable ReadOnly Property ChangedEvent As EventHandler
        Get
            Return Nothing
        End Get
    End Property
End Class

Public Class C
    Inherits B
    Private value As Integer
    Private size As Integer
    Public Property Count As Integer
    Public Event Changed As EventHandler
    Public Function Run() As Integer
        Return CType(Me, B).Value + value + MyBase.Size + size + CType(Me, B)._Count
    End Function
    Public Function Handler() As Object
        Return CType(Me, B).ChangedEvent
    End Function
End Class");
    }
}
using System.Threading.Tasks;
using ICSharpCode.CodeConverter.Tests.TestRunners;
using Xunit;

namespace ICSharpCode.CodeConverter.Tests.VB;

public class NamespaceLevelTests : ConverterTestBase
{
    [Fact]
    public async Task TestNamespaceAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"namespace Test
{

}", @"Namespace Test

End Namespace");
    }

    [Fact]
    public async Task TestTopLevelAttributeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"[assembly: CLSCompliant(true)]",
            @"
<Assembly: CLSCompliant(True)>

2 source compilation errors:
CS0246: The type or namespace name 'CLSCompliantAttribute' could not be found (are you missing a using directive or an assembly reference?)
CS0246: The type or namespace name 'CLSCompliant' could not be found (are you missing a using directive or an assembly reference?)");
    }

    [Fact]
    public async Task NamedImportAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using s = System.String;

public class X
{
    s GetStr()
    {
        return s.Empty;
    }
}",
            @"Imports s = System.String

Public Class X
    Private Function GetStr() As s
        Return s.Empty
    End Function
End Class");
    }

    [Fact]
    public async Task TestClassAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"namespace Test.@class
{
    class TestClass<T>
    {
    }
}", @"Namespace Test.class
    Friend Class TestClass(Of T)
    End Class
End Namespace");
    }

    [Fact]
    public async Task TestClassWithNamespaceStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"namespace Test.@class;

class TestClass<T>
{
}
", @"Namespace Test.class

    Friend Class TestClass(Of T)
    End Class
End Namespace");
    }

    [Fact]
    public async Task TestInternalStaticClassAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"namespace Test.@class
{
    internal static class TestClass
    {
        public static void Test() {}
        static void Test2() {}
    }
}", @"Namespace Test.class
    Friend Module TestClass
        Public Sub Test()
        End Sub
        Private Sub Test2()
        End Sub
    End Module
End Namespace");
    }

    [Fact]
    public async Task TestAbstractClassAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"namespace Test.@class
{
    public abstract class TestClass
    {
    }
}
namespace Test
{
    public class Test1 : @class.TestClass
    {
    }
}
",
            @"Namespace Test.class
    Public MustInherit Class TestClass
    End Class
End Namespace

Namespace Test
    Public Class Test1
        Inherits [class].TestClass
    End Class
End Namespace");
    }

    [Fact]
    public async Task TestSealedClassAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"namespace Test.@class
{
    sealed class TestClass
    {
    }
}", @"Namespace Test.class
    Friend NotInheritable Class TestClass
    End Class
End Namespace");
    }

    [Fact]
    public async Task TestInterfaceAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"interface ITest : System.IDisposable
{
    void Test ();
}", @"Friend Interface ITest
    Inherits IDisposable
    Sub Test()
End Interface");
    }

    [Fact]
    public async Task TestInterfaceWithTwoMembersAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"interface ITest : System.IDisposable
{
    void Test ();
    void Test2 ();
}", @"Friend Interface ITest
    Inherits IDisposable
    Sub Test()
    Sub Test2()
End Interface");
    }

    [Fact]
    public async Task TestEnumAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"internal enum ExceptionResource
{
    Argument_ImplementIComparable,
    ArgumentOutOfRange_NeedNonNegNum,
    ArgumentOutOfRange_NeedNonNegNumRequired,
    Arg_ArrayPlusOffTooSmall
}", @"Friend Enum ExceptionResource
    Argument_ImplementIComparable
    ArgumentOutOfRange_NeedNonNegNum
    ArgumentOutOfRange_NeedNonNegNumRequired
    Arg_ArrayPlusOffTooSmall
End Enum");
    }

    [Fact]
    public async Task TestEnumWithExplicitBaseTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public enum ExceptionResource : byte
{
    Argument_ImplementIComparable
}", @"Public Enum ExceptionResource As Byte
    Argument_ImplementIComparable
End Enum");
    }

    [Fact]
    public async Task TestClassInheritanceList1Async()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"abstract class ClassA : System.IDisposable
{
    protected abstract void Test();
}", @"Friend MustInherit Class ClassA
    Implements IDisposable
    Protected MustOverride Sub Test()
End Class

1 source compilation errors:
CS0535: 'ClassA' does not implement interface member 'IDisposable.Dispose()'
1 target compilation errors:
BC30149: Class 'ClassA' must implement 'Sub Dispose()' for interface 'IDisposable'.");
    }

    [Fact]
    public async Task TestClassInheritanceList2Async()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"abstract class ClassA : System.EventArgs, System.IDisposable
{
    protected abstract void Test();
}", @"Friend MustInherit Class ClassA
    Inherits EventArgs
    Implements IDisposable
    Protected MustOverride Sub Test()
End Class

1 source compilation errors:
CS0535: 'ClassA' does not implement interface member 'IDisposable.Dispose()'
1 target compilation errors:
BC30149: Class 'ClassA' must implement 'Sub Dispose()' for interface 'IDisposable'.");
    }

    [Fact]
    public async Task TestStructAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"struct MyType : System.IComparable<MyType>
{
    void Test() {}
}", @"Friend Structure MyType
    Implements IComparable(Of MyType)
    Private Sub Test()
    End Sub
End Structure

1 source compilation errors:
CS0535: 'MyType' does not implement interface member 'IComparable<MyType>.CompareTo(MyType)'
1 target compilation errors:
BC30149: Structure 'MyType' must implement 'Function CompareTo(other As MyType) As Integer' for interface 'IComparable(Of MyType)'.");
    }

    [Fact]
    public async Task TestDelegateAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public delegate void Test();",
            @"Public Delegate Sub Test()");
        await TestConversionCSharpToVisualBasicAsync(
            @"public delegate int Test();",
            @"Public Delegate Function Test() As Integer");
        await TestConversionCSharpToVisualBasicAsync(
            @"public delegate void Test(int x);",
            @"Public Delegate Sub Test(x As Integer)");
        await TestConversionCSharpToVisualBasicAsync(
            @"public delegate void Test(ref int x);",
            @"Public Delegate Sub Test(ByRef x As Integer)");
    }

    [Fact]
    public async Task DelegateParamsParameterIsPassedAsAnArrayAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public delegate int Sum(string name, params int[] values);
public delegate void Log(string name, params object[] values);
public class C {
    public event Log Logged;
    public int Run(Sum sum, int[] arr) {
        Logged?.Invoke(""g"", 4, ""five"");
        Logged(""h"");
        return sum(""a"", 1, 2) + sum(""b"", arr) + sum(""c"") + sum.Invoke(""d"", 3) + sum(""e"", null) + sum(name: ""f"", values: arr) + sum?.Invoke(""i"", 6, 7) ?? 0;
    }
}",
            @"Public Delegate Function Sum(name As String, values As Integer()) As Integer
Public Delegate Sub Log(name As String, values As Object())

Public Class C
    Public Event Logged As Log
    Public Function Run(sum As Sum, arr As Integer()) As Integer
        RaiseEvent Logged(""g"", New Object() {4, ""five""})
        RaiseEvent Logged(""h"", New Object() {})
        Return If(sum(""a"", New Integer() {1, 2}) + sum(""b"", arr) + sum(""c"", New Integer() {}) + sum.Invoke(""d"", New Integer() {3}) + sum(""e"", Nothing) + sum(name:=""f"", values:=arr) + sum?.Invoke(""i"", New Integer() {6, 7}), 0)
    End Function
End Class");
    }

    [Fact]
    public async Task DelegateParamsArgumentsInEdgeFormsAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public delegate int Sum(string name, params int[] values);
public delegate void Named(int a, string b, params int[] c);
public class C {
    public int Run(Sum sum, Named named) {
        named(b: ""x"", a: 1);
        return sum(""a"", new[] { 1, 2 }) + sum(""b"", new int[] { }) + sum(""c"", (1), 2) + sum(""d"", (3));
    }
}",
            @"Public Delegate Function Sum(name As String, values As Integer()) As Integer
Public Delegate Sub Named(a As Integer, b As String, c As Integer())

Public Class C
    Public Function Run(sum As Sum, named As Named) As Integer
        named(b:=""x"", a:=1, c:=New Integer() {})
        Return sum(""a"", {1, 2}) + sum(""b"", New Integer() {}) + sum(""c"", New Integer() {1, 2}) + sum(""d"", New Integer() {3})
    End Function
End Class");
    }

    [Fact]
    public async Task GlobalImportsStatementAsync()
    {
        await AssertConvertedCodeResultEqualsAsync<CSToVBWithoutSimplifierConversion>(@"using MyAlias = global::System.Data.SqlClient;
using SO = global::System.Data.SqlClient.SqlCommandBuilder;

class ThisUri
{
    private MyAlias.SqlCommand s;
    private SO so;
}",
            @"Imports MyAlias = System.Data.SqlClient
Imports SO = System.Data.SqlClient.SqlCommandBuilder

Friend Class ThisUri
    Private s As System.Data.SqlClient.SqlCommand
    Private so As System.Data.SqlClient.SqlCommandBuilder
End Class");
    }

    [Fact]
    public async Task MoveImportsStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync("namespace test { using SomeNamespace; }",
            @"Imports SomeNamespace

Namespace test
End Namespace

1 source compilation errors:
CS0246: The type or namespace name 'SomeNamespace' could not be found (are you missing a using directive or an assembly reference?)");
    }

    [Fact]
    public async Task InnerNamespace_MoveImportsStatementAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"namespace System {
    using Collections; // Moves outside namespace
    public class TestClass {
        public Hashtable Property { get; set; }
    }
}",
            @"Imports System.Collections ' Moves outside namespace

Namespace System
    Public Class TestClass
        Public Property [Property] As Hashtable
    End Class
End Namespace", conversionOptions: EmptyNamespaceOptionStrictOff);
    }
    [Fact]
    public async Task Namespace_DuplicatesAsync() {
        await AssertConvertedCodeResultEqualsAsync<CSToVBWithoutSimplifierConversion>(
            @"using System.Linq;
namespace System {
    using Linq;
}",
            @"Imports System.Linq

Namespace System
End Namespace");
    }

    [Fact]
    public async Task ClassImplementsInterfaceAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class ToBeDisplayed : iDisplay
{
    public string Name { get; set; }

    public void DisplayName()
    {
    }
}

public interface iDisplay
{
    string Name { get; set; }
    void DisplayName();
}",
            @"Public Class ToBeDisplayed
    Implements iDisplay
    Public Property Name As String Implements iDisplay.Name

    Public Sub DisplayName() Implements iDisplay.DisplayName
    End Sub
End Class

Public Interface iDisplay
    Property Name As String
    Sub DisplayName()
End Interface");
    }

    [Fact]
    public async Task ClassExplicitlyImplementsInterfaceAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class ToBeDisplayed : iDisplay
{
    string iDisplay.Name { get; set; }

    private void iDisplay.DisplayName()
    {
    }
}
public interface iDisplay
{
    string Name { get; set; }
    void DisplayName();
}",
            @"Public Class ToBeDisplayed
    Implements iDisplay
    Private Property Name As String Implements iDisplay.Name

    Private Sub DisplayName() Implements iDisplay.DisplayName
    End Sub
End Class

Public Interface iDisplay
    Property Name As String
    Sub DisplayName()
End Interface

1 source compilation errors:
CS0106: The modifier 'private' is not valid for this item");
    }

    [Fact]
    public async Task ClassExplicitlyImplementsInterface_IndexerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class ToBeDisplayed : iDisplay {
    object iDisplay.this[int i] {
        get { throw new System.NotImplementedException(); }
        set { throw new System.NotImplementedException(); }
    }
}
public interface iDisplay {
    object this[int i] { get; set; }
}",
            @"Public Class ToBeDisplayed
    Implements iDisplay
    Private Property Item(i As Integer) As Object Implements iDisplay.Item
        Get
            Throw New NotImplementedException()
        End Get
        Set(value As Object)
            Throw New NotImplementedException()
        End Set
    End Property
End Class

Public Interface iDisplay
    Default Property Item(i As Integer) As Object
End Interface");
    }

    [Fact]
    public async Task ExplicitImplementationNamedLikeDestructorOrAccessorIsRenamedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public interface IF { void Finalize(); int get_Value(); }
public class C : IF {
    ~C() { }
    public int Value { get { return 0; } }
    void IF.Finalize() { }
    int IF.get_Value() { return 1; }
}", @"Public Interface [IF]
    Sub Finalize()
    Function get_Value() As Integer
End Interface

Public Class C
    Implements [IF]
    Protected Overrides Sub Finalize()
    End Sub
    Public ReadOnly Property Value As Integer
        Get
            Return 0
        End Get
    End Property
    Private Sub Finalize1() Implements [IF].Finalize
    End Sub
    Private Function get_Value1() As Integer Implements [IF].get_Value
        Return 1
    End Function
End Class");
    }

    [Fact]
    public async Task ExplicitImplementationNamesAreNumberedPerTypeAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public class E : System.IEquatable<E> {
    bool System.IEquatable<E>.Equals(E other) { return false; }
}
public class F : System.IEquatable<F> {
    bool System.IEquatable<F>.Equals(F other) { return false; }
}
public interface I1 { void Foo(); }
public interface I2 { void FOO(); }
public class G : I1, I2 {
    void I1.Foo() { }
    void I2.FOO() { }
}", @"Public Class E
    Implements IEquatable(Of E)
    Private Function Equals1(other As E) As Boolean Implements IEquatable(Of E).Equals
        Return False
    End Function
End Class

Public Class F
    Implements IEquatable(Of F)
    Private Function Equals1(other As F) As Boolean Implements IEquatable(Of F).Equals
        Return False
    End Function
End Class

Public Interface I1
    Sub Foo()
End Interface

Public Interface I2
    Sub FOO()
End Interface

Public Class G
    Implements I1, I2
    Private Sub Foo1() Implements I1.Foo
    End Sub
    Private Sub FOO2() Implements I2.FOO
    End Sub
End Class");
    }

    [Fact]
    public async Task ExplicitImplementationNameAvoidsNamesInItsBodyAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public interface ICount { int Count(); }
public class CountBase { public int Count() { return 0; } }
public class C : CountBase, ICount {
    int ICount.Count() { int count1 = 2; return count1; }
}
public class E : System.IEquatable<E> {
    bool System.IEquatable<E>.Equals(E equals1) { return equals1 == null; }
}", @"Public Interface ICount
    Function Count() As Integer
End Interface

Public Class CountBase
    Public Function Count() As Integer
        Return 0
    End Function
End Class

Public Class C
    Inherits CountBase
    Implements ICount
    Private Function Count2() As Integer Implements ICount.Count
        Dim count1 = 2
        Return count1
    End Function
End Class

Public Class E
    Implements IEquatable(Of E)
    Private Function Equals2(equals1 As E) As Boolean Implements IEquatable(Of E).Equals
        Return equals1 Is Nothing
    End Function
End Class");
    }

    [Fact]
    public async Task ExplicitImplementationWithKeywordNameAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public interface IJob { void Error(); void Property(); }
public class JobBase { public void Error() { } }
public class Job : JobBase, IJob {
    void IJob.Error() { }
    void IJob.Property() { }
}", @"Public Interface IJob
    Sub [Error]()
    Sub [Property]()
End Interface

Public Class JobBase
    Public Sub [Error]()
    End Sub
End Class

Public Class Job
    Inherits JobBase
    Implements IJob
    Private Sub Error1() Implements IJob.Error
    End Sub
    Private Sub [Property]() Implements IJob.Property
    End Sub
End Class");
    }

    [Fact]
    public async Task ExplicitIndexerImplementationIsRenamedUnderAnInheritedIndexerAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public interface IFoo { int this[int i] { get; } }
public class B {
    public virtual int this[int i] { get { return i; } }
}
public class D : B, IFoo {
    int IFoo.this[int i] { get { return -i; } }
    public int Use() { return this[1]; }
}", @"Public Interface IFoo
    Default ReadOnly Property Item(i As Integer) As Integer
End Interface

Public Class B
    Default Public Overridable ReadOnly Property Item(i As Integer) As Integer
        Get
            Return i
        End Get
    End Property
End Class

Public Class D
    Inherits B
    Implements IFoo
    Private ReadOnly Property Item1(i As Integer) As Integer Implements IFoo.Item
        Get
            Return -i
        End Get
    End Property
    Public Function Use() As Integer
        Return Me(1)
    End Function
End Class");
    }

    [Fact]
    public async Task ExplicitImplementationNamedLikeInternalMemberOfAnotherAssemblyKeepsItsNameAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(@"public interface IState { object CaptureDispatchState(); }
public class StateException : System.Exception, IState {
    object IState.CaptureDispatchState() { return null; }
}", @"Public Interface IState
    Function CaptureDispatchState() As Object
End Interface

Public Class StateException
    Inherits Exception
    Implements IState
    Private Function CaptureDispatchState() As Object Implements IState.CaptureDispatchState
        Return Nothing
    End Function
End Class");
    }

    [Fact]
    public async Task ClassExplicitlyImplementsInterfaceMemberNamedLikeBaseMemberAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System;
public interface ICaption {
    string Title { get; }
    void Show();
    event EventHandler Changed;
    int Count();
    int Hidden { get; }
}
public class Grand {
    protected int count;
}
public class Base : Grand {
    public string Title { get; set; }
    protected virtual void Show() { }
    public event EventHandler Changed;
    private int Hidden;
}
public class Derived : Base, ICaption {
    string ICaption.Title { get { return Title; } }
    void ICaption.Show() { Show(); }
    event EventHandler ICaption.Changed { add { Changed += value; } remove { Changed -= value; } }
    int ICaption.Count() { return count; }
    int ICaption.Hidden { get { return 1; } }
    public void Run() { this.Title = ""a""; Title = ""b""; this.Show(); }
}",
            @"Imports System

Public Interface ICaption
    ReadOnly Property Title As String
    Sub Show()
    Event Changed As EventHandler
    Function Count() As Integer
    ReadOnly Property Hidden As Integer
End Interface

Public Class Grand
    Protected count As Integer
End Class

Public Class Base
    Inherits Grand
    Public Property Title As String
    Protected Overridable Sub Show()
    End Sub
    Public Event Changed As EventHandler
    Private Hidden As Integer
End Class

Public Class Derived
    Inherits Base
    Implements ICaption
    Private ReadOnly Property Title1 As String Implements ICaption.Title
        Get
            Return Title
        End Get
    End Property
    Private Sub Show1() Implements ICaption.Show
        Show()
    End Sub
    Private Custom Event Changed1 As EventHandler Implements ICaption.Changed
        AddHandler(value As EventHandler)
            AddHandler Changed, value
        End AddHandler
        RemoveHandler(value As EventHandler)
            RemoveHandler Changed, value
        End RemoveHandler
        RaiseEvent(sender As Object, e As EventArgs)
        End RaiseEvent
    End Event
    Private Function Count1() As Integer Implements ICaption.Count
        Return count
    End Function
    Private ReadOnly Property Hidden As Integer Implements ICaption.Hidden
        Get
            Return 1
        End Get
    End Property
    Public Sub Run()
        Title = ""a""
        Title = ""b""
        Show()
    End Sub
End Class");
    }

    [Fact]
    public async Task ExplicitImplementationOfEqualsAndDisposeIsRenamedAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class E : System.IEquatable<E> {
    bool System.IEquatable<E>.Equals(E other) { return Equals((object)other); }
}
public class F : System.ComponentModel.Component, System.IDisposable {
    void System.IDisposable.Dispose() { Dispose(); }
}",
            @"Public Class E
    Implements IEquatable(Of E)
    Private Function Equals1(other As E) As Boolean Implements IEquatable(Of E).Equals
        Return Equals(other)
    End Function
End Class

Public Class F
    Inherits ComponentModel.Component
    Implements IDisposable
    Private Sub Dispose1() Implements IDisposable.Dispose
        Dispose()
    End Sub
End Class");
    }

    [Fact]
    public async Task ClassImplementsInterface2Async()
    {
        await TestConversionCSharpToVisualBasicAsync("class test : System.IComparable { }",
            @"Friend Class test
    Implements IComparable
End Class

1 source compilation errors:
CS0535: 'test' does not implement interface member 'IComparable.CompareTo(object?)'
1 target compilation errors:
BC30149: Class 'test' must implement 'Function CompareTo(obj As Object) As Integer' for interface 'IComparable'.");
    }

    [Fact]
    public async Task ClassInheritsClassAsync()
    {
        await TestConversionCSharpToVisualBasicAsync("using System.IO; class ClassInheritsClass : InvalidDataException { }",
            @"Imports System.IO

Friend Class ClassInheritsClass
    Inherits InvalidDataException
End Class

1 source compilation errors:
CS0509: 'ClassInheritsClass': cannot derive from sealed type 'InvalidDataException'
1 target compilation errors:
BC30299: 'ClassInheritsClass' cannot inherit from class 'InvalidDataException' because 'InvalidDataException' is declared 'NotInheritable'.");
    }

    [Fact]
    public async Task ClassInheritsClass2Async()
    {
        await TestConversionCSharpToVisualBasicAsync("class ClassInheritsClass2 : System.IO.InvalidDataException { }",
            @"Friend Class ClassInheritsClass2
    Inherits InvalidDataException
End Class

1 source compilation errors:
CS0509: 'ClassInheritsClass2': cannot derive from sealed type 'InvalidDataException'
1 target compilation errors:
BC30299: 'ClassInheritsClass2' cannot inherit from class 'InvalidDataException' because 'InvalidDataException' is declared 'NotInheritable'.");
    }

    [Fact]
    public async Task StaticGenericClassAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.Threading.Tasks;

public abstract class Class1 {
}

public static class TestClass<T> where T : Class1, new() {
        static Task task;
        static TestClass() {
        }
        public static Task Method() {
            return task;
        }
    }",
            @"Imports System.Threading.Tasks

Public MustInherit Class Class1
End Class

Public NotInheritable Class TestClass(Of T As {Class1, New})
    Private Shared task As Task
    Shared Sub New()
    End Sub
    Public Shared Function Method() As Task
        Return task
    End Function
End Class");
    }

    [Fact]
    public async Task NestedStaticClassAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public static class Factory {
    static class Generator {
        public static void Initialize() { }
    }
}",
            @"Public Module Factory
    Private NotInheritable Class Generator
        Public Shared Sub Initialize()
        End Sub
    End Class
End Module");
    }
    [Fact]
    public async Task NestedTypesWithoutModifierKeepCSharpDefaultAccessAsync() {
        await TestConversionCSharpToVisualBasicAsync(@"public class Outer {
    protected class Document { }
    class DialogDocument : Document { }
    struct Point { }
    interface IShape { }
    enum Kind { A }
    delegate void Changed();
}
public struct Holder {
    class Nested { }
    partial class Split : Outer { }
    partial class Split { }
    partial class Exposed { }
    public partial class Exposed { }
}
public interface IContainer {
    class Nested { }
}", @"Public Class Outer
    Protected Class Document
    End Class
    Private Class DialogDocument
        Inherits Document
    End Class
    Private Structure Point
    End Structure
    Private Interface IShape
    End Interface
    Private Enum Kind
        A
    End Enum
    Private Delegate Sub Changed()
End Class

Public Structure Holder
    Private Class Nested
    End Class
    Private Partial Class Split
        Inherits Outer
    End Class
    Private Partial Class Split
    End Class
    Partial Class Exposed
    End Class
    Public Partial Class Exposed
    End Class
End Structure

Public Interface IContainer
    Class Nested
    End Class
End Interface");
    }

    [Fact]
    public async Task VisibilityStaticClassAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public static class Factory {
    private const string Name = ""a"";
    internal const string Name1 = ""b"";
    public const string Name2 = ""c"";
    public static void Initialize() { }
    internal static void Initialize1() { }
    private static void Initialize2() { }
}",
            @"Public Module Factory
    Private Const Name As String = ""a""
    Friend Const Name1 As String = ""b""
    Public Const Name2 As String = ""c""
    Public Sub Initialize()
    End Sub
    Friend Sub Initialize1()
    End Sub
    Private Sub Initialize2()
    End Sub
End Module");
    }
    [Fact]
    public async Task ImplementsGenericInterfaceAsync()
    {
        await TestConversionCSharpToVisualBasicAsync(
            @"public interface ITestInterface<T> {
    void Method(List<T> list);
}
public class TestClass : ITestInterface<string> {
    public void Method(List<string> list) {
    }
}",
            @"Public Interface ITestInterface(Of T)
    Sub Method(list As List(Of T))
End Interface

Public Class TestClass
    Implements ITestInterface(Of String)
    Public Sub Method(list As List(Of String)) Implements ITestInterface(Of String).Method
    End Sub
End Class

1 source compilation errors:
CS0246: The type or namespace name 'List<>' could not be found (are you missing a using directive or an assembly reference?)");
    }
    [Fact]
    public async Task ImplementsEventAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"using System.ComponentModel;
public class TestClass : INotifyPropertyChanged {
    public event PropertyChangedEventHandler PropertyChanged;
}",
            @"Imports System.ComponentModel

Public Class TestClass
    Implements INotifyPropertyChanged
    Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged
End Class");
    }
    [Fact]
    public async Task FullQualificationInImplementsAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public class TestClass : System.ComponentModel.INotifyPropertyChanged {
    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
}",
            @"Public Class TestClass
    Implements System.ComponentModel.INotifyPropertyChanged
    Public Event PropertyChanged As System.ComponentModel.PropertyChangedEventHandler Implements System.ComponentModel.INotifyPropertyChanged.PropertyChanged
End Class", conversionOptions: EmptyNamespaceOptionStrictOff);
    }
    [Fact]
    public async Task PartialClass_OmitedModifierAsync() {
        await TestConversionCSharpToVisualBasicAsync(
            @"public partial class Entities {
}
partial class Entities {
}",
            @"Public Partial Class Entities
End Class

Partial Class Entities
End Class");
    }
}
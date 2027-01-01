Imports System
Imports System.Collections.Generic
Imports Xunit

Public Class InitializerOrderTests
    <Fact>
    Public Sub InitializersRunInOrderAcrossParts()
        Assert.Equal("field, property, As New, ByRef, Sub New(5)", String.Join(", ", New Parts().Log))
    End Sub

    <Fact>
    Public Sub InitializersRunForConstructorInTheirOwnPart()
        Assert.Equal("field, property, As New, ByRef, Sub New(String)(5)", String.Join(", ", New Parts("").Log))
    End Sub

    <Fact>
    Public Sub LaterConstantsAreNotSetYet()
        Assert.Equal("00", New Parts().Early)
        Assert.Equal("00", New Parts("").Early)
    End Sub

    <Fact>
    Public Sub WithEventsIsSetByConstructorInOtherPart()
        Assert.NotNull(New Parts().Timer)
    End Sub

    <Fact>
    Public Sub OverridingPropertyIsSetAfterBaseConstructor()
        Dim d As New Derived()
        Assert.Equal("derived1", d.Name)
        Assert.Equal(2, d.Later)
        Assert.Equal(1, d.BaseCount())
    End Sub

    <Fact>
    Public Sub OwnEventsRaisedByInitializeComponentAreHandled()
        Assert.Equal("first, second", String.Join(", ", New Designed().Handled))
    End Sub

    <Microsoft.VisualBasic.CompilerServices.DesignerGenerated>
    Public Class Designed
        Public Event TextChanged(text As String)
        Public Handled As New List(Of String)
        Public Property Caption As String

        Private Sub InitializeComponent()
            Caption = "a" ' Must not be treated as a WithEvents property, which has a field to assign
            RaiseEvent TextChanged("first") ' The handler must already be attached
            RaiseEvent TextChanged("second")
        End Sub

        Private Sub Designed_TextChanged(text As String) Handles Me.TextChanged
            Handled.Add(text)
        End Sub
    End Class

    Public Class Base
        Private one As Integer = 1
        Public Overridable Property Name As String = "base" & one ' Calls the overriding setter
        Public Overridable ReadOnly Property Count As Integer = one

        Public Function BaseCount() As Integer
            Return MyClass.Count
        End Function
    End Class

    Public Class Derived
        Inherits Base
        Public Overrides Property Name As String = "derived" & Tick()
        Public Later As Integer = Tick() ' Must be set after Name
        Public Overrides ReadOnly Property Count As Integer = 2

        Private Shared ticks As Integer
        Private Shared Function Tick() As Integer
            ticks += 1
            Return ticks
        End Function
    End Class

    Partial Public Class Parts
        Public WithEvents Timer As New Timers.Timer()
        Public Early As String = Later.ToString() & OtherPart
        Public Property Later As Integer = 5 ' Must not be set before Early
        Public Log As New List(Of String)
        Private first As Integer = Add("field", 1)
        Public Property Second As Integer = Add("property", first)
        Private third As New Exception(Add("As New", Second).ToString()) ' Must be set by the other part's constructor too

        Public Sub New(s As String)
            Log.Add("Sub New(String)(" & Fourth & ")")
        End Sub

        Private Function Add(name As String, ByRef value As Integer) As Integer
            Log.Add(name)
            value += 1
            Return value
        End Function
    End Class

    Partial Public Class Parts
        Public Property OtherPart As Integer = 6 ' Must not be set before Early
        Public Property Fourth As Integer = Add("ByRef", Second) + Integer.Parse(third.Message) - 4

        Public Sub New()
            Log.Add("Sub New(" & Fourth & ")")
        End Sub
    End Class
End Class

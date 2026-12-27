Imports System
Imports System.Linq
Imports Xunit

Public Class StaticLocalTests
    Private Function FirstValue(value As Integer) As Integer
        Static first As Integer = value
        Return first
    End Function

    <Fact>
    Public Sub InitializedOnFirstUsePerInstance()
        Assert.Equal(1, FirstValue(1))
        Assert.Equal(1, FirstValue(2))
        Assert.Equal(3, New StaticLocalTests().FirstValue(3))
    End Sub

    Private Function Quotient(divisor As Integer) As Integer
        On Error Resume Next
        Static result As Integer = 10 \ divisor, other As Integer = divisor + 1 ' other is still initialized if result fails
        Return result * 10 + other
    End Function

    <Fact>
    Public Sub NotRetriedAfterAnException()
        Assert.Equal(1, Quotient(0))
        Assert.Equal(1, Quotient(5))
    End Sub

    Private Shared Function Increment(ByRef value As Integer) As Integer
        value += 1
        Return value
    End Function

    Private Property Count As Integer

    Private Function CountTwice() As Integer
        Static a, b As New Tuple(Of Integer)(Increment(Count)) ' Each is initialized separately
        Return a.Item1 * 10 + b.Item1
    End Function

    <Fact>
    Public Sub WritesBackByRefArgumentsOnce()
        Assert.Equal(12, CountTwice())
        Assert.Equal(12, CountTwice())
        Assert.Equal(2, Count)
    End Sub

    Private Custom Event Changed As Action
        AddHandler(value As Action)
            Static handler As Action = value
            handler()
        End AddHandler
        RemoveHandler(value As Action)
            Static handler As Action = value
            handler()
        End RemoveHandler
        RaiseEvent()
        End RaiseEvent
    End Event

    <Fact>
    Public Sub EachAccessorHasItsOwn()
        AddHandler Changed, Sub() Count += 1
        RemoveHandler Changed, Sub() Count += 10
        Assert.Equal(11, Count)
    End Sub

    Private Shared ReadOnly BeforeItsMethod As Integer = SharedValue(1) ' Runs before SharedValue's Static could be initialized in C#

    Private Shared Function SharedValue(value As Integer) As Integer
        Static first As Integer = value
        Return first
    End Function

    <Fact>
    Public Sub UsableFromSharedInitializer()
        Assert.Equal(1, BeforeItsMethod)
        Assert.Equal(1, SharedValue(2))
    End Sub

    <Fact>
    Public Sub OnlyReferencesToTheLocalAreRenamed()
        Static Count As Integer = {1, 2}.ToList().Count
        Me.Count = 5
        Assert.Equal(2, Count)
        Assert.Equal(2, (New With {Count}).Count)
        Assert.Equal("Count", NameOf(Count))
    End Sub

    <Fact>
    Public Sub NestedInAModuleIsPerInstance()
        Assert.Equal(1, New StaticLocalModule.Nested().FirstValue(1))
        Assert.Equal(2, New StaticLocalModule.Nested().FirstValue(2))
    End Sub
End Class

Friend Module StaticLocalModule
    Public Class Nested
        Public Function FirstValue(value As Integer) As Integer
            Static first As Integer = value
            Return first
        End Function
    End Class
End Module
